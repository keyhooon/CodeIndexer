# Find-OptimalOllamaContext-DedicatedVRAM.ps1
# Binary search that relies strictly on Dedicated VRAM via nvidia-smi (ignores Windows Shared GPU Memory).

[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$ollamaHost    = "http://127.0.0.1:11434"
$minContext    = 8096    # 8K lower bound
$maxContext    = 102400   # 100K upper bound
$stepPrecision = 2048     # Stop search when range shrinks below ~2K tokens

# Safety headroom: Leave ~8% of Dedicated VRAM for display/OS overhead
$vramSafetyFactor = 0.92

$results = [System.Collections.Generic.List[object]]::new()

# Verify nvidia-smi availability and detect total dedicated VRAM
function Get-GpuHardwareInfo {
    try {
        $rawTotal = nvidia-smi --query-gpu=memory.total --format=csv,noheader,nounits 2>$null
        if ($rawTotal) {
            $totalMb = [double]($rawTotal.Trim() -split "`n")[0]
            return $totalMb
        }
    } catch {}
    return $null
}

function Get-DedicatedVramUsageMB {
    try {
        $rawUsed = nvidia-smi --query-gpu=memory.used --format=csv,noheader,nounits 2>$null
        if ($rawUsed) {
            return [double]($rawUsed.Trim() -split "`n")[0]
        }
    } catch {}
    return $null
}

$totalVramMB = Get-GpuHardwareInfo

if (-not $totalVramMB) {
    Write-Host "Error: 'nvidia-smi' not found or NVIDIA GPU is not detected." -ForegroundColor Red
    Write-Host "This script requires an NVIDIA GPU to enforce strict Dedicated VRAM limits." -ForegroundColor Yellow
    exit 1
}

$usableVramMB = [math]::Round($totalVramMB * $vramSafetyFactor)
Write-Host "`nHardware Detected:" -ForegroundColor Cyan
Write-Host "  -> Total Dedicated VRAM : $([math]::Round($totalVramMB / 1024, 2)) GB ($totalVramMB MB)" -ForegroundColor Gray
Write-Host "  -> Usable Budget (Safe) : $([math]::Round($usableVramMB / 1024, 2)) GB ($usableVramMB MB)" -ForegroundColor Gray
Write-Host "  -> Policy               : Strict Dedicated VRAM (Windows Shared Memory Forbidden)`n" -ForegroundColor Gray

function Stop-AllRunningModels {
    param([string]$BaseUrl)

    try {
        $running = Invoke-RestMethod -Uri "$BaseUrl/api/ps" -Method Get -TimeoutSec 10
        if ($running.models) {
            foreach ($m in $running.models) {
                $body = @{
                    model      = $m.name
                    keep_alive = 0
                } | ConvertTo-Json -Compress

                Invoke-RestMethod `
                    -Uri "$BaseUrl/api/generate" `
                    -Method Post `
                    -Body $body `
                    -ContentType "application/json" `
                    -TimeoutSec 20 | Out-Null
            }
        }
        Start-Sleep -Seconds 2
    } catch {}
}

function Test-ModelContextDedicatedVram {
    param(
        [string]$BaseUrl,
        [string]$ModelName,
        [int]$NumCtx,
        [double]$VramBudgetMB
    )

    Stop-AllRunningModels -BaseUrl $BaseUrl

    $requestBody = @{
        model      = $ModelName
        prompt     = "OK"
        stream     = $false
        keep_alive = "5m"
        options    = @{
            num_ctx = $NumCtx
            num_gpu = 999
        }
    } | ConvertTo-Json -Depth 5 -Compress

    $requestFailed = $false
    try {
        Invoke-RestMethod `
            -Uri "$BaseUrl/api/generate" `
            -Method Post `
            -Body $requestBody `
            -ContentType "application/json" `
            -TimeoutSec 300 | Out-Null
    }
    catch {
        $requestFailed = $true
    }

    Start-Sleep -Seconds 2

    $isDedicatedGpu = $false
    $statusReason   = "Failed/OOM"
    $vramUsedMB     = Get-DedicatedVramUsageMB

    if (-not $requestFailed) {
        $cliOutput = ollama ps 2>$null
        $escaped = [regex]::Escape($ModelName)
        $line = $cliOutput | Where-Object { $_ -match "^\s*$escaped\s+" } | Select-Object -First 1

        if ($line) {
            $isOllamaGpu = ($line -match "100%\s+GPU")

            if (-not $isOllamaGpu) {
                $statusReason = "Ollama CPU Offload"
            }
            elseif ($vramUsedMB -gt $VramBudgetMB) {
                # Memory spilled into shared system RAM or breached physical ceiling
                $statusReason = "Spilled to Shared RAM ($([math]::Round($vramUsedMB / 1024, 2)) GB used)"
            }
            else {
                $isDedicatedGpu = $true
                $statusReason = "Pure Dedicated VRAM"
            }
        } else {
            $statusReason = "Model did not stay loaded"
        }
    }

    return [PSCustomObject]@{
        IsFitDedicated = $isDedicatedGpu
        Reason         = $statusReason
        UsedVramMB     = $vramUsedMB
        UsedVramGB     = if ($vramUsedMB) { [math]::Round($vramUsedMB / 1024, 2) } else { 0 }
    }
}

# 1. Fetch models from Ollama (excluding embedding models)
try {
    $tags = Invoke-RestMethod -Uri "$ollamaHost/api/tags" -Method Get -TimeoutSec 10
} catch {
    Write-Host "Error: Cannot connect to Ollama at $ollamaHost. Ensure Ollama service is active." -ForegroundColor Red
    exit 1
}

$models = @(
    $tags.models |
        ForEach-Object { $_.name } |
        Where-Object { $_ -and $_ -notmatch "bge|embed" } |
        Sort-Object -Unique
)

if ($models.Count -eq 0) {
    Write-Host "No usable generation models found in Ollama." -ForegroundColor Yellow
    exit 0
}

Write-Host "Target Context Range : $([math]::Round($minContext/1024))K to $([math]::Round($maxContext/1024))K" -ForegroundColor Cyan
Write-Host "Search Strategy      : Binary Search on Physical Dedicated VRAM`n" -ForegroundColor Cyan

# 2. Binary search per model
foreach ($model in $models) {
    Write-Host "==================================================================" -ForegroundColor Yellow
    Write-Host "  Benchmarking Model: $model" -ForegroundColor Yellow
    Write-Host "==================================================================" -ForegroundColor Yellow

    # Baseline check: 24K lower bound
    Write-Host "  Checking minimum boundary: $([math]::Round($minContext/1024))K ... " -NoNewline
    $minCheck = Test-ModelContextDedicatedVram -BaseUrl $ollamaHost -ModelName $model -NumCtx $minContext -VramBudgetMB $usableVramMB

    if (-not $minCheck.IsFitDedicated) {
        Write-Host "FAILED ($($minCheck.Reason))" -ForegroundColor Red
        Write-Host "  -> Skipping: Model exceeds dedicated VRAM even at $([math]::Round($minContext/1024))K.`n" -ForegroundColor DarkGray
        
        $results.Add([PSCustomObject]@{
            Model             = $model
            MaxDedicatedCtx   = "< $([math]::Round($minContext/1024))K"
            TotalTokens       = 0
            DedicatedVramUsed = "$($minCheck.UsedVramGB) GB"
            Status            = "Exceeds Dedicated VRAM"
        })
        continue
    }

    Write-Host "PASSED (Dedicated VRAM: $($minCheck.UsedVramGB) GB)" -ForegroundColor Green

    $low  = $minContext
    $high = $maxContext
    $bestSuccessfulCtx = $minContext
    $bestVramGb = $minCheck.UsedVramGB

    while (($high - $low) -ge $stepPrecision) {
        $mid = [int]([math]::Round((($low + $high) / 2) / 1024) * 1024)
        $midLabel = "$([math]::Round($mid/1024))K ($mid tokens)"

        Write-Host "  Testing midpoint: $midLabel ... " -NoNewline
        $testResult = Test-ModelContextDedicatedVram -BaseUrl $ollamaHost -ModelName $model -NumCtx $mid -VramBudgetMB $usableVramMB

        if ($testResult.IsFitDedicated) {
            Write-Host "SUCCESS [VRAM: $($testResult.UsedVramGB) GB]" -ForegroundColor Green
            $bestSuccessfulCtx = $mid
            $bestVramGb = $testResult.UsedVramGB
            $low = $mid + $stepPrecision
        } else {
            Write-Host "REJECTED [$($testResult.Reason)]" -ForegroundColor Red
            $high = $mid - $stepPrecision
        }
    }

    Write-Host "  -> Optimal Dedicated Context: $([math]::Round($bestSuccessfulCtx/1024))K ($bestSuccessfulCtx tokens) | VRAM: $bestVramGb GB`n" -ForegroundColor Cyan

    $results.Add([PSCustomObject]@{
        Model             = $model
        MaxDedicatedCtx   = "$([math]::Round($bestSuccessfulCtx/1024))K"
        TotalTokens       = $bestSuccessfulCtx
        DedicatedVramUsed = "$bestVramGb GB"
        Status            = "Optimized (Pure VRAM)"
    })
}

Stop-AllRunningModels -BaseUrl $ollamaHost

# 3. Output Table
Write-Host "`n==================================================================" -ForegroundColor Cyan
Write-Host "             FINAL DEDICATED VRAM BENCHMARK RESULTS               " -ForegroundColor Cyan
Write-Host "==================================================================`n" -ForegroundColor Cyan

$results | Format-Table -AutoSize -Property Model, MaxDedicatedCtx, TotalTokens, DedicatedVramUsed, Status

$csvPath = Join-Path (Get-Location) "ollama-dedicated-vram-results.csv"
$results | Export-Csv -Path $csvPath -NoTypeInformation -Encoding UTF8
Write-Host "`nReport saved to: $csvPath`n" -ForegroundColor Green
