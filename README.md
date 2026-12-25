# CodeIndexer

`CodeIndexer` indexes a code repository and exposes the result as a domain model plus semantic vectors, so other projects can consume repository data without owning the extraction logic. The solution is organized by module: `Core`, `Repository`, `Indexing`, `Graph`, `Vectorize` and `Host`. Each module owns its domain, its contracts and its own persistence database, and the core domain knows nothing about graphs or vectors.

For an end-to-end walkthrough of the pipeline, see [docs/OVERVIEW.md](docs/OVERVIEW.md) (English) or
[docs/OVERVIEW.fa.md](docs/OVERVIEW.fa.md) (Persian).

## Solution layout

**Core**

- `CodeIndexer.Syntax.Domain` describes indexed code facts; its class diagram lives in its [README](Core/CodeIndexer.Syntax.Domain/README.md). `CodeIndexer.Semantic.Domain` separately describes inferred meanings and relationships, and both share `CodeIndexer.Domain.Abstractions`.
- `CodeIndexer.Persistence.Abstractions` defines `ICodeIndexStore`, the stored shapes and `CodeIndexKeys`.
- `CodeIndexer.Persistence.Mongo` is the core module's store: one MongoDB document per index, with each entity `Tag` stored as a nested BSON document so any data shape round-trips.
- `CodeIndexer.Persistence.Sqlite` is an alternate core store that keeps entity tags as JSON text.

**Repository**

- `CodeRepository.Domain` owns the repository domain: `RepositoryIdentity`, `RepositoryProviderKind`, `RepositoryRevision`/`RepositoryRevisionKind`, `RepositoryFileEntry`, `RepositorySnapshot` and `CodeLanguages`.
- `CodeRepository.Abstractions` defines the repository contract: `IRepositoryProvider` opens a `RepositoryLocation` into an `IRepository` session that exposes a `RepositorySnapshot` and reads the content of listed files. `RepositoryOptions` and `RepositoryProviders` live here.
- `CodeRepository.FileSystem` implements the contract over a working directory.
- `CodeRepository.Git` implements the contract over git. It accepts a local path or a remote URL, clones remotes into `Repository:CloneDirectory`, lists tracked files (optionally untracked when `IncludeUntrackedFiles` is set), resolves the revision kind and sizes through `git`, reads content through `git show` when a revision is pinned, and uses the working tree otherwise. It shells out to the `git` executable, so git must be on `PATH`.
- `CodeRepository.Persistence.Abstractions` and `CodeRepository.Persistence.Sqlite` store repository snapshots in the repository module's own database (`Persistence:Repository`).

**Indexing**

- `CodeAnalysis` implements `ICodeAnalyzer` with Roslyn and produces domain `CodeFile` values. Analysis is syntactic: base types and invocations are recorded as named relationships without semantic resolution, and an interface declared in the same file is used to distinguish `Inherits` from `Implements`.
- `CodeIndexing.Abstractions` defines `ICodeIndexer`, the entry point other projects use to obtain a `CodeIndex`.
- `CodeIndexing.Roslyn` composes a repository provider with the Roslyn analyzer and builds the `CodeIndex` returned by `ICodeIndexer`.

**Graph**

- `CodeGraph.Domain` owns the graph model (`CodeGraph`, `CodeGraphNode`, `CodeGraphEdge`) and `CodeGraphProjector`, which projects a code index into it.
- `CodeGraph.Persistence.Abstractions` defines `IGraphStore` and the graph store options (`Persistence:Graph`).
- `CodeGraph.Persistence.Sqlite` stores projected graphs in a SQLite file.
- `CodeGraph.Persistence.Neo4j` stores projected graphs as native Neo4j nodes and typed relationships, scoped by graph id.

**Vectorize**

- `CodeVectorize.Domain` owns `CodeVector` and `VectorizeResult`.
- `CodeVectorize.Abstractions` defines `ICodeVectorizer`, `CodeVectorizeOptions` and the shared entity selection used by implementations.
- `CodeVectorize.Semantic` implements vectorization with Semantic Kernel `ITextEmbeddingGenerationService`, embedding each selected entity from its kind, qualified name, file, modifiers, signature and line range.
- `CodeVectorize.Persistence.Abstractions` defines the vector store contract (`Persistence:Vectorize`).
- `CodeVectorize.Persistence.Sqlite` stores vector sets in a SQLite file.
- `CodeVectorize.Persistence.Qdrant` stores vector sets as Qdrant points with payload metadata and versioned replacement.

**Host**

- `CodeIndexer.Worker` is the background worker host: dependency injection, logging, the options pattern, the indexing pipeline, graph projection, optional vectorization, and each module's optional persistence.

**Blocks**

- `CodeIndexer.Blocks.Abstractions` defines the block layer: `IWorkBlock`/`IWorkBlock<TInput, TOutput>`, the shared `BlockContext` and the per-module facade interfaces (`IRepositoryBlock`, `IIndexingBlock`, `ISyntaxGraphBlock`, `IGraphBlock`, `ISemanticNodeBlock`, `ISemanticEdgeBlock`, `IVectorizeBlock`).
- `CodeRepository.Blocks`, `CodeIndexing.Blocks`, `CodeIndexing.Roslyn.Blocks`, `CodeGraph.Blocks` and `CodeVectorize.Blocks` implement those facades over the existing modules. They are an optional layer above the modules: the dependency points one way, from blocks to modules, and no existing module references a block project. The worker host is the composition root that arranges them.
- The deterministic syntax-graph block lives in `CodeIndexing.Roslyn.Blocks`; the agentic semantic blocks are `CodeVectorize.Blocks` (`SemanticNodeBlock`) and `CodeGraph.Blocks` (`SemanticEdgeBlock`), whose cores live in `CodeVectorize.Semantic` and `CodeGraph.Semantic` and share `CodeIndexer.Agent.Abstractions`.
- Registration stays fluent: `services.AddBlocks(configuration).AddRepository().AddIndexing().AddSyntaxGraph().AddGraph().AddSemanticNodes().AddSemanticEdges().AddVectorize()`, with each module's own services registered separately.
- `BlockPipeline` chains the facades over one `BlockContext`. The worker host composes them in `Host/CodeIndexer.Worker/BlockIndexWorker.cs` when `Worker:Mode` is `blocks`.

## Usage

Each project documents its own responsibility, configuration and extension points:

- [`CodeIndexer.Syntax.Domain`](Core/CodeIndexer.Syntax.Domain/README.md) - syntax domain model and class diagram.
- [`CodeIndexer.Semantic.Domain`](Core/CodeIndexer.Semantic.Domain/README.md) - inferred semantic concepts and relationships.
- [`CodeIndexer.Persistence.Abstractions`](Core/CodeIndexer.Persistence.Abstractions/README.md) - core persistence contract.
- [`CodeIndexer.Persistence.Mongo`](Core/CodeIndexer.Persistence.Mongo/README.md) - MongoDB core store.
- [`CodeIndexer.Persistence.Sqlite`](Core/CodeIndexer.Persistence.Sqlite/README.md) - alternate SQLite core store.
- [`CodeRepository.Domain`](Repository/CodeRepository.Domain/README.md) - repository domain model.
- [`CodeRepository.Abstractions`](Repository/CodeRepository.Abstractions/README.md) - repository access contract.
- [`CodeRepository.FileSystem`](Repository/CodeRepository.FileSystem/README.md) - directory tree provider.
- [`CodeRepository.Git`](Repository/CodeRepository.Git/README.md) - git provider.
- [`CodeRepository.Persistence.Abstractions`](Repository/CodeRepository.Persistence.Abstractions/README.md) - repository persistence contract.
- [`CodeRepository.Persistence.Sqlite`](Repository/CodeRepository.Persistence.Sqlite/README.md) - repository SQLite store.
- [`CodeAnalysis`](Indexing/CodeAnalysis/README.md) - analyzer contract and Roslyn implementation.
- [`CodeIndexing.Abstractions`](Indexing/CodeIndexing.Abstractions/README.md) - indexing contract for consumers.
- [`CodeIndexing.Roslyn`](Indexing/CodeIndexing.Roslyn/README.md) - provider and analyzer composition.
- [`CodeGraph.Domain`](Graph/CodeGraph.Domain/README.md) - graph domain model and projector.
- [`CodeGraph.Persistence.Abstractions`](Graph/CodeGraph.Persistence.Abstractions/README.md) - graph persistence contract.
- [`CodeGraph.Persistence.Sqlite`](Graph/CodeGraph.Persistence.Sqlite/README.md) - graph SQLite store.
- [`CodeGraph.Persistence.Neo4j`](Graph/CodeGraph.Persistence.Neo4j/README.md) - Neo4j graph store.
- [`CodeVectorize.Domain`](Vectorize/CodeVectorize.Domain/README.md) - vector domain model.
- [`CodeVectorize.Abstractions`](Vectorize/CodeVectorize.Abstractions/README.md) - vectorization contract.
- [`CodeVectorize.Semantic`](Vectorize/CodeVectorize.Semantic/README.md) - Semantic Kernel implementation.
- [`CodeGraph.Semantic`](Graph/CodeGraph.Semantic/README.md) - agentic semantic-edge indexer.
- [`CodeIndexer.Agent.Abstractions`](Core/CodeIndexer.Agent.Abstractions/README.md) - shared agent contracts and tools.
- [`CodeVectorize.Persistence.Abstractions`](Vectorize/CodeVectorize.Persistence.Abstractions/README.md) - vector persistence contract.
- [`CodeVectorize.Persistence.Sqlite`](Vectorize/CodeVectorize.Persistence.Sqlite/README.md) - vector SQLite store.
- [`CodeVectorize.Persistence.Qdrant`](Vectorize/CodeVectorize.Persistence.Qdrant/README.md) - Qdrant vector store.
- [`CodeIndexer.Worker`](Host/CodeIndexer.Worker/README.md) - background worker host.
- [`CodeIndexer.Blocks.Abstractions`](Core/CodeIndexer.Blocks.Abstractions/README.md) - block layer contracts and facades.
- [`CodeRepository.Blocks`](Repository/CodeRepository.Blocks/README.md) - repository module block.
- [`CodeIndexing.Blocks`](Indexing/CodeIndexing.Blocks/README.md) - indexing module block.
- [`CodeIndexing.Roslyn.Blocks`](Indexing/CodeIndexing.Roslyn.Blocks/README.md) - deterministic syntax-graph block.
- [`CodeGraph.Blocks`](Graph/CodeGraph.Blocks/README.md) - graph module block.
- [`CodeVectorize.Blocks`](Vectorize/CodeVectorize.Blocks/README.md) - vectorization module block.

Register the pieces a host needs:

```csharp
using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeGraph.Persistence.Sqlite;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Persistence.Mongo;
using CodeIndexing.Abstractions;
using CodeIndexing.Roslyn;
using CodeRepository.Abstractions;
using CodeRepository.Git;
using CodeRepository.Persistence.Abstractions;
using CodeRepository.Persistence.Sqlite;
using CodeVectorize.Abstractions;
using CodeVectorize.Persistence.Abstractions;
using CodeVectorize.Persistence.Sqlite;
using CodeVectorize.Semantic;

// Add the abstraction first, then select the concrete type fluently.
services.AddRepository(configuration).AddGit(configuration);
services.AddIndexing(configuration).AddRoslyn(configuration);
services.AddCodeVectorizer(configuration).AddSemantic(configuration); // requires an ITextEmbeddingGenerationService registration
services.AddCodeIndexStore(configuration).AddMongo(configuration);    // optional: core module database
services.AddRepositoryStore(configuration).AddSqlite(configuration);  // optional: repository module database
services.AddGraph(configuration).AddSqlite(configuration);            // optional: graph module database
services.AddVectorize(configuration).AddSqlite(configuration);        // optional: SQLite vector store
// or
services.AddVectorize(configuration).AddQdrant(configuration);        // optional: Qdrant vector store

var index = await indexer.IndexAsync(new RepositoryLocation("/path/to/repo"), cancellationToken);
var graph = CodeGraphProjector.ToGraph(index);

var store = provider.GetRequiredService<ICodeIndexStore>();
var indexId = await store.SaveIndexAsync(index, cancellationToken);
var vectors = await vectorizer.VectorizeAsync(index, cancellationToken);
await provider.GetRequiredService<IGraphStore>().SaveGraphAsync(indexId, graph, cancellationToken);
await provider.GetRequiredService<IVectorStore>().SaveVectorsAsync(indexId, vectors, cancellationToken);
```

Choose `Repository:Provider` between `filesystem` and `git`. When `CodeVectorize:Enabled` is `true`, the worker resolves `ICodeVectorizer`, so the host must register an `ITextEmbeddingGenerationService` (for example from a Semantic Kernel connector) before calling `AddCodeVectorizer(configuration).AddSemantic(configuration)`.

Each module has its own persistence section: `Persistence:CodeIndex` (MongoDB by default), `Persistence:Repository`, `Persistence:Graph` and `Persistence:Vectorize` (SQLite or Qdrant). A store is registered and resolved only when its own section sets `Enabled` to `true`, so a run that only needs in-memory results never creates a database file or opens a connection.

## Worker

The worker indexes once, logs a summary, projects the graph, optionally vectorizes, and stops.

```sh
dotnet run --project Host/CodeIndexer.Worker -- --Repository:Provider=filesystem --Repository:Location=/path/to/repo
dotnet run --project Host/CodeIndexer.Worker -- --Repository:Provider=git --Repository:Location=https://github.com/owner/repo.git --Repository:Revision=main
dotnet run --project Host/CodeIndexer.Worker -- --Repository:Provider=git --Repository:Location=/path/to/local/repo --CodeVectorize:Enabled=true
dotnet run --project Host/CodeIndexer.Worker -- --Repository:Provider=filesystem --Repository:Location=/path/to/repo --Persistence:CodeIndex:Enabled=true --Persistence:Graph:Enabled=true
```

Settings come from `CodeIndexer.Worker/appsettings.json`, environment variables such as `Repository__Provider=git`, or command-line arguments. Relative paths resolve against the process working directory. `Repository:ExcludedDirectories` applies to the filesystem provider by directory name at every depth; directory symbolic links are skipped. Untracked files are included only when `Repository:IncludeUntrackedFiles` is `true`, which applies to the working tree and not to a pinned revision.

`CodeVectorize.Semantic` references `Microsoft.SemanticKernel.Abstractions` 1.16.0, the version available on this machine. Its embedding interfaces are marked experimental (`SKEXP0001`, suppressed in the project) and the matching `Microsoft.SemanticKernel.Core` 1.16.0 has a published advisory, so the project intentionally references only the abstractions package.
