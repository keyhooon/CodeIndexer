# نمای کلی CodeIndexer — روند کلی ایندکس‌کردن

این سند تصویر کلی پروژه را شرح می‌دهد: از خواندن مخزن کد تا ساخت ایندکس ساختاری (syntax)، افزودن معنای سمانتیک با Agent، ساخت گراف، تولید embedding و ذخیره‌سازی در هر ماژول. هدف این است که با خواندن این سند بتوانید بفهمید هر مرحله چه ورودی و خروجی دارد، کجا ذخیره می‌شود و خطاها از کدام مرحله می‌آیند.

---

## ۱. ایده کلی

CodeIndexer یک مخزن کد را به چند لایه تبدیل می‌کند:

| لایه | خروجی | تولیدکننده |
|---|---|---|
| Syntax | `CodeIndex` — فایل‌ها، entityهای ساختاری و relationshipها | Roslyn (`CodeAnalysis`) |
| Semantic | `SemanticIndex` — مسئولیت‌ها، کاربردها، روابط معنایی و گروه‌ها | Agent (`CodeIndexing.Agent`) |
| Graph | `CodeGraph` — نودها و لبه‌های قابل پیمایش | `CodeGraphProjector` |
| Vector | `VectorizeResult` — embedding هر semantic entity و group | `OllamaSemanticVectorizer` |

هر ماژول دامنه، قرارداد و ذخیره‌ساز مستقل خودش را دارد. `Host/CodeIndexer.Worker` نقطهٔ ترکیب (composition root) است و مراحل را به ترتیب اجرا می‌کند. `Host/CodeIndexer.Dashboard` فقط یک رابط محلی برای اجرا و مشاهدهٔ همان Worker است.

---

## ۲. ساختار سولوشن

| پوشه | پروژه‌ها | نقش |
|---|---|---|
| `Core` | `CodeIndexer.Domain.Abstractions`، `CodeIndexer.Syntax.Domain`، `CodeIndexer.Semantic.Domain`، `CodeIndexer.Persistence.*` | مدل دامنه و ذخیره‌سازی ایندکس‌ها (Mongo/SQLite) |
| `Repository` | `CodeRepository.Domain`، `.Abstractions`، `.FileSystem`، `.Git`، `.Persistence.Sqlite` | دسترسی به مخزن (پوشه یا Git) و ذخیرهٔ snapshot |
| `Indexing` | `CodeAnalysis`، `CodeIndexing.Abstractions`، `CodeIndexing.Roslyn`، `CodeIndexing.Agent` | تحلیل Roslyn و Agent سمانتیک |
| `Graph` | `CodeGraph.Domain`، `.Persistence.Abstractions`، `.Persistence.Sqlite`، `.Persistence.Neo4j` | مدل گراف، projection و ذخیره‌سازی |
| `Vectorize` | `CodeVectorize.Domain`، `.Abstractions`، `.Semantic`، `.Persistence.*` | ساخت embedding و ذخیرهٔ وکتور (SQLite/Qdrant) |
| `Pipeline` | `CodeIndexer.Pipeline` | موتور اجرای ترتیبی مراحل |
| `Host` | `CodeIndexer.Worker`، `CodeIndexer.Dashboard` | میزبان اجرا و داشبورد محلی |
| `Tests` | چهار پروژهٔ تست | تست‌های واحد و یکپارچگی |

قاعدهٔ مهم: دامنه‌ها به ذخیره‌سازی، مدل زبانی یا گراف وابسته نیستند؛ این وابستگی‌ها فقط در Host و پروژه‌های Persistence قرار دارند.

---

## ۳. جریان اجرا از بالا به پایین

### ۳.۱. راه‌اندازی Host

فایل `Host/CodeIndexer.Worker/Program.cs`:

1. `Host.CreateApplicationBuilder(args)` ساخته می‌شود.
2. منابع تنظیمات به ترتیب: `appsettings.json`، `appsettings.Local.json` (از کنار فایل اجرایی)، متغیرهای محیطی و آرگومان‌های خط فرمان.
3. بر اساس تنظیمات، providerها انتخاب و در DI ثبت می‌شوند:
   - `Repository:Provider` → `git` یا `filesystem`
   - `Persistence:CodeIndex:Provider` → `mongo` یا `sqlite`
   - `Persistence:Graph:Provider` → `neo4j` یا `sqlite`
   - `Persistence:Vectorize:Provider` → `qdrant` یا `sqlite`
   - `SemanticIndexing:Enabled` → ثبت `IChatClient` (Ollama)، `ISemanticCodeIndexer`، `ISemanticGroupRefiner`، `ISemanticContextSearch`
   - `CodeVectorize:Enabled` → ثبت `ISemanticVectorizer`، `SemanticGraphSearch` و `HttpClient`
4. `IndexWorker` به‌عنوان `BackgroundService` ثبت می‌شود.
5. `builder.Build().RunAsync()` اجرا می‌شود.

هر بخش Persistence فقط وقتی ثبت می‌شود که `Enabled=true` باشد؛ بنابراین یک اجرای بدون پایگاه‌داده هم ممکن است.

### ۳.۲. اجرای یک‌بارهٔ Worker

`Host/CodeIndexer.Worker/IndexWorker.cs`:

- Worker یک job یک‌باره است: یک pass کامل اجرا می‌کند و سپس `lifetime.StopApplication()` را صدا می‌زند.
- مراحل pipeline در `ExecuteAsync` ساخته می‌شوند و `PipelineEngine<IndexPipelineContext>.RunAsync` آن‌ها را به ترتیب اجرا می‌کند.
- هر مرحله یک `IPipelineStep<IndexPipelineContext>` است. `IndexPipelineContext` این‌ها را حمل می‌کند: `Location`، `Syntax`، `IndexId`، `Semantic`، `Vectors`.

### ۳.۳. نمودار مراحل

```mermaid
flowchart TD
    A[شروع Worker] --> B[syntax-index]
    B --> B1[Roslyn: CodeIndex]
    B1 --> B2[(Mongo/SQLite: CodeIndex)]
    B --> C[syntax-graph]
    C --> C1[CodeGraphProjector.ToGraph]
    C1 --> C2[(Neo4j/SQLite: Graph)]
    C --> D[semantic-index]
    D -->|Agent فعال| D1[AgentSemanticCodeIndexer]
    D -->|Agent غیرفعال| D2[بارگذاری SemanticIndex ذخیره‌شده]
    D1 --> E[semantic-graph-0]
    D2 --> E
    E --> E1[(Mongo/SQLite: SemanticIndex)]
    E --> E2[(Neo4j/SQLite: Graph ترکیبی)]
    E --> F[semantic-vectors-0]
    F --> F1[Ollama bge-m3]
    F1 --> F2[(Qdrant/SQLite: Vectors)]
    F2 --> G{RefinementIterations > 0?}
    G -->|بله| H[semantic-refinement-i]
    H --> H1[Vector search + SemanticGroupRefiner]
    H1 --> H2[semantic-graph-i]
    H2 --> H3[semantic-vectors-i]
    H3 --> G
    G -->|خیر| I{SearchQuery?}
    I -->|بله| J[semantic-search]
    I -->|خیر| K[پایان]
    J --> K
```

---

## ۴. مراحل Pipeline

### ۴.۱. `syntax-index`

فایل: `Host/CodeIndexer.Worker/Pipeline/SyntaxIndexStep.cs`

1. اگر `Persistence:Repository:Enabled` باشد، snapshot مخزن از طریق `IRepositoryStore` ذخیره می‌شود.
2. `ICodeIndexer.IndexAsync(location)` اجرا می‌شود:
   - `IRepositoryProvider` مخزن را باز می‌کند (Git یا FileSystem).
   - `RoslynCodeAnalyzer` فایل‌های C# را تحلیل می‌کند و `CodeIndex` می‌سازد.
3. اگر `Persistence:CodeIndex:Enabled` باشد، ایندکس در `ICodeIndexStore` ذخیره می‌شود.
4. `state.IndexId` برابر خروجی store یا (اگر store غیرفعال باشد) `CodeIndexKeys.ForIndex(repository)` قرار می‌گیرد.

خروجی syntax شامل entityهایی مثل `Namespace`، `Class`، `Interface`، `Struct`، `Record`، `Enum`، `Delegate`، `Method`، `Constructor`، `Property`، `Field`، `Event` و... است. relationshipها نحوی (syntactic) هستند: `Contains`، `Inherits`، `Implements`، `Overrides`، `Calls`، `Creates`، `References`. این روابط بر اساس نام و بدون resolve کامل semantic ساخته می‌شوند.

### ۴.۲. `syntax-graph`

فایل: `Host/CodeIndexer.Worker/Pipeline/SyntaxGraphStep.cs`

- `CodeGraphProjector.ToGraph(state.Syntax)` گراف خالص را می‌سازد.
- اگر `Persistence:Graph:Enabled` باشد، با `IGraphStore.SaveGraphAsync(indexId, graph)` ذخیره می‌شود (Neo4j یا SQLite).
- relationshipهایی که target آن‌ها با نام یکتا پیدا شود resolved می‌شوند؛ در غیر این صورت `IsResolved=false` می‌مانند.

### ۴.۳. `semantic-index`

فایل: `Host/CodeIndexer.Worker/Pipeline/SemanticIndexStep.cs`

- اگر `ISemanticCodeIndexer` ثبت شده باشد (یعنی `SemanticIndexing:Enabled=true`)، Agent اجرا می‌شود:
  - `AgentSemanticCodeIndexer` همان مخزن و revision ایندکس syntax را باز می‌کند.
  - فقط فایل‌هایی که در `syntaxIndex.Files` حداقل یک entity دارند پردازش می‌شوند.
  - برای هر فایل، Agent با ابزارهای read-only کد را می‌خواند و JSON برمی‌گرداند.
- اگر Agent غیرفعال باشد ولی `ISemanticIndexStore` در دسترس باشد، آخرین `SemanticIndex` ذخیره‌شده بارگذاری می‌شود.
- اگر هیچ‌کدام نباشد، `state.Semantic` برابر `null` می‌ماند و مراحل بعدی semantic عملاً رد می‌شوند.

#### Agent چه چیزی تولید می‌کند؟

خروجی JSON شامل سه آرایه است:

```json
{
  "entities": [
    {
      "id": "local-id",
      "name": "نام",
      "sourceEntityId": "exact-syntax-entity-id",
      "responsibility": "چه کاری انجام می‌دهد",
      "usage": "چطور استفاده می‌شود"
    }
  ],
  "relationships": [
    { "sourceId": "local-id", "targetId": "local-id-2", "kind": "uses" }
  ],
  "groups": [
    { "id": "local-group-id", "name": "مفهوم", "description": "معنا", "entityIds": ["local-id"] }
  ]
}
```

قواعد اعتبارسنجی (`AgentSemanticCodeIndexer.AddFile`):

- `sourceEntityId` هر entity باید دقیقاً یکی از syntax entityهای همان فایل باشد.
- `id`ها در یک فایل تکراری نباشند.
- relationshipها باید به semantic IDهای همان فایل یا semantic IDهای قبلی (خروجی `list_prior_semantics`) ارجاع دهند؛ نه نام متد یا source ID.
- اعضای group هم باید به همین شکل معتبر باشند.
- در صورت تخلف، `InvalidDataException` پرتاب می‌شود و کل pass شکست می‌خورد (سیاست پروژه: fail explicitly).

#### ابزارهای Agent

`SemanticAgentTools` این ابزارها را در اختیار مدل می‌گذارد:

| ابزار | کار |
|---|---|
| `read_source(startLine, lineCount)` | خواندن حداکثر ۱۰۰ خط از فایل جاری |
| `list_entities(offset)` | فهرست syntax entityهای همان فایل (حداکثر ۳۰ تا) |
| `graph_neighbors(nodeId)` | یک گراف ترکیبی: همسایه‌های syntax به‌همراه نودها، رابطه‌ها و گروه‌های semantic قبلیِ متصل به entity |
| `list_prior_semantics(offset)` | فهرست semantic entityهای فایل‌های قبلی |
| `search_semantics(query)` | جست‌وجو در semantic index قبلی سازگار (گراف از semantic index ذخیره‌شده بازسازی می‌شود) |

محدودیت‌ها در `SemanticIndexing`:

- `MaxFiles` (پیش‌فرض ۱۰۰)
- `MaxToolCallsPerFile` (پیش‌فرض ۱۲)
- `MaxFileCharacters` (پیش‌فرض ۲۰۰۰۰۰)
- `TimeoutSecondsPerFile` (پیش‌فرض ۳۰۰)

اگر تعداد فایل‌های دارای entity از `MaxFiles` بیشتر باشد، Agent صریحاً خطا می‌دهد. اگر مدل از سقف tool call رد شود، `Semantic agent tool call limit exceeded` رخ می‌دهد.

#### استخراج JSON

مدل‌های محلی گاهی JSON را داخل جمله یا بلوک ```json برمی‌گردانند. `ExtractJsonObject` در `AgentSemanticCodeIndexer` اولین آبجکت JSON متوازن را پیدا می‌کند و بعد `JsonSerializer` شکل آن را اعتبارسنجی می‌کند. این کار فقط پوشش پاسخ را تحمل‌پذیرتر می‌کند و قواعد اعتبارسنجی را تغییر نمی‌دهد.

#### Provenance و Evidence

هر `SemanticEntity`، `SemanticProperty`، `SemanticRelationship` و `SemanticGroup` یک `SemanticAssertionContext` دارد:

- `Provenance`: نوع تولیدکننده (مدل) و نام مدل
- `Evidence`: توضیح، `SourceEntityId` و `Span` (خطوط کد)
- `Confidence`: اختیاری

این اطلاعات نشان می‌دهند assertionها استنتاج مدل هستند، نه حقیقت قطعی.

### ۴.۴. `semantic-graph-0`

فایل: `Host/CodeIndexer.Worker/Pipeline/SemanticGraphStep.cs`

- بررسی می‌شود که `SemanticIndex` با `CodeIndex` جاری سازگار است: `SourceIndexId`، repository و `SourceIndexFingerprint`.
- اگر `Persistence:CodeIndex:Enabled` باشد، `SemanticIndex` در `ISemanticIndexStore` ذخیره می‌شود.
- گراف ترکیبی با `CodeGraphProjector.ToGraph(syntax, semantic, indexId)` ساخته می‌شود:
  - نودهای syntax با پیشوند `syntax:`
  - نودهای semantic با پیشوند `semantic:`
  - نودهای group با پیشوند `semantic-group:`
  - لبه‌های `DESCRIBES_CODE` از semantic entity به syntax entity
  - لبه‌های `HAS_MEMBER` از group به اعضا
  - relationshipهای semantic
- گراف ترکیبی در `IGraphStore` ذخیره می‌شود.

### ۴.۵. `semantic-vectors-0`

فایل: `Host/CodeIndexer.Worker/Pipeline/SemanticVectorStep.cs`

- اگر `state.Semantic` خالی یا `CodeVectorize:Enabled=false` باشد، رد می‌شود.
- `OllamaSemanticVectorizer.VectorizeAsync(state.Semantic)`:
  - برای هر `SemanticEntity` یک سند متنی می‌سازد: `kind`، `name` و همهٔ propertyها (مثل `responsibility` و `usage`). تابع `SemanticDocumentBuilder.ForEntity` این کار را می‌کند.
  - برای هر `SemanticGroup` سند `kind: semantic group` + `name` + `description`.
  - سندها به `/api/embed` مدل Ollama (پیش‌فرض `bge-m3:latest`) فرستاده می‌شوند.
  - ID وکتورها: `semantic:<entity.Id>` و `semantic-group:<group.Id>`.
- اگر `Persistence:Vectorize:Enabled` باشد، نتیجه با کلید `"semantic:" + indexId` در `IVectorStore` ذخیره می‌شود (Qdrant یا SQLite).
- اگر `RefinementIterations > 0` و Agent سمانتیک فعال باشد، بررسی می‌شود که embedding همهٔ entityها و groupها موجود باشد؛ در غیر این صورت خطا می‌دهد.

نکته: در مسیر فعلی Worker، وکتورایز روی خود syntax entity انجام نمی‌شود؛ روی خروجی semantic انجام می‌شود. `ICodeVectorizer`/`SemanticCodeVectorizer` قدیمی در Worker ثبت نشده است.

### ۴.۶. تکرارهای Refinement

فایل‌ها: `SemanticRefinementStep.cs`، `SemanticGroupRefiner.cs`

این مراحل فقط وقتی به pipeline اضافه می‌شوند که Agent سمانتیک فعال باشد (`ISemanticCodeIndexer` ثبت شده باشد). برای `i = 1 .. RefinementIterations` (پیش‌فرض ۲):

1. `semantic-refinement-i`:
   - برای هر وکتور semantic، `ISemanticVectorSearch.SearchAsync` نزدیک‌ترین همسایه‌ها را برمی‌گرداند (`NeighborsPerEntity`، پیش‌فرض ۵).
   - همسایه‌هایی که امتیازشان از `SimilarityThreshold` (پیش‌فرض ۰٫۷۵) بیشتر است جمع می‌شوند.
   - مجموعه‌های یکتا با حداقل دو عضو به‌عنوان کاندید گروه انتخاب می‌شوند (حداکثر `MaxGroupsPerIteration`، پیش‌فرض ۲۰).
   - `SemanticGroupRefiner` (Agent) برای هر کاندید تصمیم می‌گیرد:
     - گروه معنادار بسازد یا نه
     - توضیح entityها را تکمیل کند (`refinement` property)
     - relationshipهای جدید بین اعضای گروه اضافه کند
   - خروجی نامعتبر تا ۳ بار retry می‌شود؛ بعد از آن خطا.
   - ID گروه ساخته‌شده `similarity:` + SHA-256 اعضای مرتب‌شده است.
2. `semantic-graph-i`: ذخیرهٔ `SemanticIndex` به‌روزشده و projection/ذخیرهٔ گراف جدید.
3. `semantic-vectors-i`: دوباره embedding همهٔ entityها/گروه‌ها و ذخیرهٔ نسخهٔ جدید.

شباهت embedding دلیل رابطه نیست؛ Agent باید شواهد کافی داشته باشد و می‌تواند کاندید را رد کند.

### ۴.۷. `semantic-search` (اختیاری)

اگر `CodeVectorize:SearchQuery` مقدار داشته باشد، `SemanticGraphSearch`:

1. گراف ذخیره‌شده را بارگذاری می‌کند.
2. query را embed می‌کند.
3. نزدیک‌ترین نودها را از vector store می‌گیرد (با بررسی تطابق `SemanticCreatedAtUtc`).
4. لبه‌های resolved را تا عمق مشخص (حداکثر ۳) پیمایش می‌کند.
5. نتایج را لاگ می‌کند.

---

## ۵. مدل داده و شناسه‌ها

### ۵.۱. Syntax

- `CodeIndex`: repository، فایل‌ها، relationshipها، زمان ساخت
- `CodeFile`: مسیر، زبان، entityها، relationshipها، diagnosticها
- `CodeEntity`: `Id`، `Kind`، `Name`، `QualifiedName`، `ParentId`، `Signature`، `FilePath`، `Span`، `Modifiers`، `Tag`
- `CodeRelationship`: `SourceId`، `Kind`، `TargetName`، `TargetId` (اختیاری)
- `CodeDiagnostic`: هشدار/خطای تحلیل

### ۵.۲. Semantic

- `SemanticIndex`: repository، `SourceIndexId`، فایل‌ها، relationshipها، گروه‌ها، `GroupMembers`، fingerprintها، زمان ساخت
- `SemanticFile`: مسیر، entityها، relationshipها، diagnosticها
- `SemanticEntity`: `Id`، `Kind` (`CodeElement`/`Concept`/`Responsibility`/`BusinessRule`/`Workflow`/`Other`)، `Name`، `SourceEntityId`، `Properties`، `Context`
- `SemanticProperty`: نام + مقدار JSON + context
- `SemanticRelationship`: `SourceId`، `Kind`، `TargetName`، `TargetId`، context
- `SemanticGroup`: `Id`، `Name`، `Description`، context
- `SemanticGroupMember`: `GroupId`، `MemberId`، `MemberDomain` (`Semantic`/`Syntax`)، context

### ۵.۳. شناسه‌ها

- کلید ایندکس: `CodeIndexKeys.ForIndex(repository)` = ۱۶ بایت اول SHA-256 از `provider|location|revision` به‌صورت hex.
- کلید repository: `CodeIndexKeys.ForRepository(repository)` = `provider|location`.
- در گراف: `syntax:<id>`، `semantic:<id>`، `semantic-group:<id>`.
- در vector store: مجموعهٔ وکتور با کلید `semantic:<indexId>` و ID هر وکتور `semantic:<entityId>` یا `semantic-group:<groupId>`.

---

## ۶. ذخیره‌سازی و تنظیمات

| بخش تنظیمات | گزینه‌ها | پیش‌فرض | چه چیزی ذخیره می‌شود |
|---|---|---|---|
| `Repository` | `Provider` (`git`/`filesystem`)، `Location`، `Revision`، `CloneDirectory`، `ExcludedDirectories`، `IncludeUntrackedFiles` | `git` | منبع ورودی |
| `IndexPipeline` | `RefinementIterations`، `SimilarityThreshold`، `NeighborsPerEntity`، `MaxGroupsPerIteration` | ۲، ۰٫۷۵، ۵، ۲۰ | تنظیمات refinement |
| `SemanticIndexing` | `Enabled`، `Endpoint`، `Model`، `MaxFiles`، `MaxToolCallsPerFile`، `MaxFileCharacters`، `TimeoutSecondsPerFile` | `qwen3.5:4b`، ۱۰۰، ۱۲، ۲۰۰۰۰۰، ۳۰۰ | Agent سمانتیک |
| `CodeVectorize` | `Enabled`، `Model`، `OllamaEndpoint`، `BatchSize`، `MaxInputCharacters`، `MaxEntities`، `SearchQuery` | `bge-m3:latest`، ۱۶، ۴۰۰۰ | embedding |
| `Persistence:CodeIndex` | `Enabled`، `Provider` (`mongo`/`sqlite`)، `ConnectionString`، `DatabaseName` | `mongo`، `codeindexer_core` | `CodeIndex` و `SemanticIndex` |
| `Persistence:Repository` | `Enabled`، `Provider` (`sqlite`)، `ConnectionString` | `sqlite` | snapshot مخزن |
| `Persistence:Graph` | `Enabled`، `Provider` (`neo4j`/`sqlite`)، `ConnectionString`، `Username`، `Password`، `Database` | `neo4j` | `CodeGraph` |
| `Persistence:Vectorize` | `Enabled`، `Provider` (`qdrant`/`sqlite`)، `ConnectionString`، `ApiKey`، `CollectionPrefix`، `Distance` | `qdrant` | `VectorizeResult` |
| `Seq` | `Enabled`، `ServerUrl`، `ApiKey` | `true`، `http://127.0.0.1:5341` | لاگ و trace |
| `Dashboard` | `ControlEnabled` | `false` | کنترل Worker توسط داشبورد |

مقادیر «پیش‌فرض» این جدول بر اساس `Host/CodeIndexer.Worker/appsettings.json` است. پیش‌فرض کلاس‌های Options در کد ممکن است متفاوت باشد؛ مثلاً `GraphStoreOptions` و `VectorStoreOptions` در خود کد به‌صورت پیش‌فرض SQLite هستند.

نکات:

- هر ماژول پایگاه‌دادهٔ خودش را دارد؛ `CodeIndex` و `SemanticIndex` در Core، گراف در Graph، وکتور در Vectorize.
- `appsettings.Local.json` در `.gitignore` است و می‌تواند connection string و credentialهای محلی را نگه دارد.
- ترتیب اولویت تنظیمات: `appsettings.json` < `appsettings.Local.json` < متغیرهای محیطی < آرگومان‌های خط فرمان.
- برای متغیر محیطی، `:` را با `__` جایگزین کنید؛ مثلاً `Persistence__CodeIndex__Enabled=true`.

---

## ۷. خطاها، خروج و تلمتری

- `PipelineEngine` مراحل را ترتیبی اجرا می‌کند (`MaxDegreeOfParallelism=1`). خطای یک مرحله مراحل بعدی را متوقف می‌کند.
- `IndexWorker` خطا را لاگ می‌کند، `Environment.ExitCode = 1` می‌گذارد و در `finally` هاست را متوقف می‌کند.
- موفقیت: `exit code 0`. لغو عمدی (`OperationCanceledException` هنگام shutdown) خطا محسوب نمی‌شود.
- Serilog به Console و (در صورت فعال بودن) Seq می‌نویسد.
- OpenTelemetry برای `PipelineTelemetry.SourceName` و `SemanticAgentTelemetry.SourceName` trace می‌فرستد.
- هر مرحله رویدادهای `stage_started` / `stage_finished` / `stage_failed` را برای داشبورد چاپ می‌کند.
- چون هر store جداگانه ذخیره می‌شود، خطا در میانهٔ کار می‌تواند نسخه‌های مختلفی در Mongo، Neo4j و Qdrant باقی بگذارد. `SemanticGraphSearch` با بررسی `SemanticCreatedAtUtc` نسخه‌های ناهماهنگ را رد می‌کند.

### خطاهای رایج

| پیام | علت | راه‌حل |
|---|---|---|
| `TimeoutException ... localhost:19436` / `SocketException 10061` | MongoDB در دسترس نیست یا پورت publish نشده | کانتینر Mongo را با port mapping و credential مطابق `appsettings.Local.json` اجرا کنید |
| `Agent ... returned invalid JSON` | مدل JSON را داخل متن/کد برمی‌گرداند یا JSON ناقص است | `ExtractJsonObject` اضافه شده؛ مدل قوی‌تر یا retry لازم است |
| `Agent relationship ... has invalid references` | مدل به ID نامعتبر (نام متد یا ID فایل دیگر) ارجاع داده | مدلی استفاده کنید که schema را دقیق رعایت کند؛ خروجی مدل را بررسی کنید |
| `Semantic agent tool call limit exceeded` | مدل بیش از `MaxToolCallsPerFile` ابزار صدا زده | مقدار `MaxToolCallsPerFile` را افزایش دهید |
| `Semantic indexing requires N files but MaxFiles is M` | تعداد فایل‌های دارای entity از سقف بیشتر است | `MaxFiles` را افزایش دهید یا مخزن کوچک‌تری انتخاب کنید |
| `Semantic refinement requires enabled graph and searchable vector stores and vectorization` | refinement فعال است ولی یکی از پیش‌نیازها خاموش است | Graph، Vectorize و Qdrant را فعال کنید یا `RefinementIterations=0` بگذارید |

---

## ۸. داشبورد محلی

`Host/CodeIndexer.Dashboard` روی `http://127.0.0.1:5088` اجرا می‌شود:

- یک پروسهٔ Worker فرزند را با `dotnet CodeIndexer.Worker.dll` اجرا می‌کند.
- تنظیمات انتخاب‌شده (مخزن، providerها، مدل‌ها، iterationها و...) را به‌صورت متغیر محیطی به Worker می‌دهد.
- خطوط `CODEINDEXER_PROGRESS:` را از stdout می‌خواند و وضعیت/مرحله/رویدادها را نشان می‌دهد.
- توقف همکاری‌جویانه با نوشتن `stop` در stdin پروسهٔ Worker.
- تنظیمات داشبورد در `Host/CodeIndexer.Dashboard/dashboard.local.json` (gitignored) ذخیره می‌شود.
- connection stringها و credentialها همچنان از `appsettings.Local.json` یا محیط Worker خوانده می‌شوند.

---

## ۹. اجرا و پیش‌نیازها

```sh
dotnet run --project Host/CodeIndexer.Worker
```

پیش‌نیازهای معمول:

- .NET 9 SDK
- `git` روی PATH (برای provider از نوع git)
- Ollama با مدل‌های chat (پیش‌فرض `qwen3.5:4b`) و embedding (`bge-m3:latest`)
- MongoDB، Neo4j و Qdrant (یا استفاده از providerهای SQLite)
- Seq اختیاری است: `docker compose -f docker-compose.seq.yml up -d`

نمونهٔ کانتینرهای محلی این محیط (فقط loopback):

| سرویس | پورت میزبان | پورت کانتینر |
|---|---|---|
| MongoDB | 19436 | 27017 |
| Neo4j Bolt | 7687 | 7687 |
| Neo4j Browser | 7474 | 7474 |
| Qdrant gRPC | 19439 | 6334 |
| Qdrant REST | 6333 | 6333 |
| Seq | 5341 | 80 |

نکتهٔ وضعیت فعلی محیط محلی: در `appsettings.Local.json` مقدار `SemanticIndexing:Enabled=false` است تا Worker بدون خطای Agent کامل شود. برای فعال‌کردن semantic indexing باید `Enabled=true` شود و مدلی استفاده شود که JSON معتبر با IDهای صحیح تولید کند. `MaxToolCallsPerFile` هم در این محیط به ۳۲ افزایش داده شده است.

---

## ۱۰. تست‌ها

| پروژه | تمرکز |
|---|---|
| `Tests/CodeIndexing.Tests` | تحلیل Roslyn، ایندکس‌سازی، Agent سمانتیک |
| `Tests/CodeRepository.Tests` | FileSystem، Git، store مخزن |
| `Tests/CodeGraph.Tests` | projection، persistence گراف، pipeline و Worker، جست‌وجوی سمانتیک |
| `Tests/CodeSemantic.Domain.Tests` | مدل Semantic و persistence آن |

اجرای همه:

```sh
dotnet test CodeIndexer.sln
```

تست Agent با Ollama واقعی فقط وقتی اجرا می‌شود که `CODEINDEXER_TEST_OLLAMA_AGENT=1` تنظیم شده باشد.

---

## ۱۱. لایهٔ Block و تقسیم کار Agent

لایهٔ Block یک لایهٔ اختیاری بالاتر از ماژول‌هاست. هر بلوک یک facade روی قراردادهای ماژول است، به‌صورت fluent با
`services.AddBlocks(configuration).Add…()` ثبت می‌شود و در یک `BlockPipeline` روی `BlockContext` مشترک
(`Location`، `Snapshot`، `Syntax`، `IndexId`، `Semantic`، `Vectors`، `Graph`) زنجیره می‌شود. هیچ پروژهٔ ماژول
به پروژهٔ بلوک وابسته نیست؛ جهت وابستگی فقط از بلوک به ماژول است.

ترکیب بلوک‌ها، مرحلهٔ Agent سمانتیک را به سه بلوک تقسیم می‌کند:

| بلوک | Facade | هسته | ورودی | خروجی |
|---|---|---|---|---|
| گراف سینتکس قطعی | `ISyntaxGraphBlock` (`CodeIndexing.Roslyn.Blocks`) | `CodeGraphProjector.ToGraph(CodeIndex)` | `CodeIndex` | `CodeGraph` فقط سینتکس |
| نودهای سمانتیک | `ISemanticNodeBlock` (`CodeVectorize.Blocks`) | `AgentSemanticNodeIndexer` (`CodeVectorize.Semantic`) | `RepositoryLocation` + `CodeIndex` | `SemanticIndex` شامل entityها (توضیح‌ها) + `VectorizeResult` |
| یال‌های سمانتیک | `ISemanticEdgeBlock` (`CodeGraph.Blocks`) | `AgentSemanticGraphIndexer` (`CodeGraph.Semantic`) | `CodeIndex` + `SemanticIndex` | `SemanticIndex` با relationshipها، گروه‌ها و عضویت‌ها + `CodeGraph` ترکیبی + `VectorizeResult` |

### ۱۱.۱. بلوک گراف سینتکس قطعی

`SyntaxGraphBlock` خروجی Roslyn (`CodeIndex`) را به گراف فقط-سینتکس تبدیل می‌کند و اگر `IGraphStore` ثبت شده باشد
ذخیره می‌کند. این اولین پاس گراف است و فقط نودها و یال‌های سینتکس را دارد.

### ۱۱.۲. بلوک نودهای سمانتیک

`SemanticNodeBlock` هستهٔ `AgentSemanticNodeIndexer` را اجرا می‌کند، `SemanticIndex` را در `ISemanticIndexStore`
ذخیره می‌کند، entityهای تولیدشده را با `ISemanticVectorizer` embed می‌کند و وکتورها را زیر کلید
`semantic:<indexId>` در `IVectorStore` می‌نویسد. Agent ابزارهای مشترک فقط-خواندنی را دارد (`read_source`،
`list_entities`، `graph_neighbors`، `list_prior_semantics`، `search_semantics`): یک گراف ترکیبی از سینتکس و
نودهای سمانتیک قبلی را می‌خواند، پس در اجرای دوباره نودها، relationshipها و گروه‌های پاس قبلی را می‌بیند. خروجی
فقط `entities` است (توضیح‌هایی که با `SourceEntityId` به نود سینتکس وصل‌اند)؛ relationship یا گروه نمی‌سازد.

### ۱۱.۳. بلوک یال‌های سمانتیک

`SemanticEdgeBlock` هستهٔ `AgentSemanticGraphIndexer` را روی نودهای سمانتیکِ بلوک قبل اجرا می‌کند. Agent خروجی
`relationships` و `groups` (با عضویت‌ها) را با IDهای دقیق entity برمی‌گرداند. سپس بلوک `SemanticIndex` غنی‌شده را
ذخیره می‌کند، گراف ترکیبی را با `CodeGraphProjector.ToGraph(syntax, semantic, indexId)` دوباره می‌سازد و
`SemanticIndex` را دوباره embed می‌کند تا `SemanticCreatedAtUtc` گراف با `CreatedAtUtc` مجموعهٔ وکتور یکی باشد.

### ۱۱.۴. ترتیب و تکرار

Worker بلوکی ابتدا `repository → indexing → syntax graph` را اجرا می‌کند و سپس `semantic nodes → semantic edges` را
به تعداد `SemanticIndexing:Iterations` (پیش‌فرض ۱) تکرار می‌کند. هر پاس نودها و سپس یال‌ها را بازمی‌سازد و از
`SemanticIndex` قبلی به‌عنوان context استفاده می‌کند، پس تکرار می‌تواند نتیجه را بهتر کند. اگر بلوک‌های Agent ثبت
نشده باشند، Worker به مسیر جایگزین (پاس سمانتیک `IndexingBlock`، گراف ترکیبی و وکتورایز اختیاری) برمی‌گردد که
معادل حالت `pipeline` است.

### ۱۱.۵. قراردادهای مشترک Agent

`CodeIndexer.Agent.Abstractions` قراردادها و ابزارهای مشترک هر دو بلوک Agent را نگه می‌دارد: `ISemanticNodeIndexer`،
`ISemanticGraphIndexer`، `ISemanticContextSearch`، `SemanticAgentTools`، `SemanticAgentOptions`،
`SemanticAgentTelemetry` و `SemanticAgentJson`. نقاط ورود fluent یعنی `AddSemanticNodes(configuration)` و
`AddSemanticEdges(configuration)` یک builder برمی‌گردانند که `AddAgent` آن پیاده‌سازی مشخص را ثبت می‌کند
(`AgentSemanticNodeIndexer` در `CodeVectorize.Semantic` و `AgentSemanticGraphIndexer` در `CodeGraph.Semantic`).

---

## ۱۲. خلاصهٔ یک‌خطی

**مخزن → Roslyn → `CodeIndex` → Agent → `SemanticIndex` → گراف ترکیبی → embedding → Qdrant → refinement با Agent → جست‌وجوی گراف/وکتور**

هر مرحله خروجی خود را در store ماژول خودش ذخیره می‌کند و Host فقط هماهنگ‌کننده است؛ به همین دلیل خطاهای اتصال پایگاه‌داده، خروجی نامعتبر مدل و تنظیمات ناهماهنگ هر کدام در یک مرحلهٔ مشخص ظاهر می‌شوند.
