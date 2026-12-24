using CodeAnalysis;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Tests.Support;
using Xunit;

namespace CodeIndexing.Tests.Analysis;

public sealed class RoslynCodeAnalyzerTests
{
    [Fact]
    public async Task ExtractsDeclarationsAndRelationships()
    {
        var file = await new RoslynCodeAnalyzer().AnalyzeAsync("Worker.cs", IndexingWorkspace.Source);

        Assert.Contains(file.Entities, entity => entity.Kind == CodeEntityKind.Namespace && entity.Name == "Sample");
        Assert.Contains(file.Entities, entity => entity.Kind == CodeEntityKind.Interface && entity.Name == "IWorker");
        Assert.Contains(file.Entities, entity => entity.Kind == CodeEntityKind.Class && entity.Name == "Worker");
        Assert.Contains(file.Entities, entity => entity.Kind == CodeEntityKind.Method && entity.Name == "Run");
        Assert.Contains(file.Relationships, relationship => relationship.Kind == CodeRelationshipKind.Implements && relationship.TargetName == "IWorker");
        Assert.Contains(file.Relationships, relationship => relationship.Kind == CodeRelationshipKind.Calls && relationship.TargetName == "Helper");
        Assert.Empty(file.Diagnostics);
    }

    [Fact]
    public async Task ReportsSyntaxErrorsWithSourceLocation()
    {
        var file = await new RoslynCodeAnalyzer().AnalyzeAsync("Broken.cs", "class Broken { void Method( }");
        Assert.Contains(file.Diagnostics, diagnostic => diagnostic.Severity == "Error" && diagnostic.Line > 0 && diagnostic.Column > 0);
    }

    [Fact]
    public async Task UnsupportedFilesHaveNoDeclarations()
    {
        var analyzer = new RoslynCodeAnalyzer();
        Assert.False(analyzer.CanAnalyze("notes.txt"));
        var file = await analyzer.AnalyzeAsync("notes.txt", "class NotParsed {}");
        Assert.Empty(file.Entities);
        Assert.Empty(file.Relationships);
        Assert.Empty(file.Diagnostics);
    }
}
