# CodeIndexer.Worker

Background worker host. It is the composition root of the solution: it binds each module's configuration, selects a repository provider, runs the indexing pipeline, projects the graph and optionally vectorizes the result. Every module's store is optional and writes to its own database.

## Pipeline

1. Read `RepositoryOptions`, `CodeVectorizeOptions` and the four persistence sections (`Persistence:CodeIndex`, `Persistence:Repository`, `Persistence:Graph`, `Persistence:Vectorize`) from configuration.
2. Register the repository provider that `Repository:Provider` selects, then register Roslyn indexing.
3. Register the Semantic vectorizer when `CodeVectorize:Enabled` is `true`.
4. Register each module's store only when that module's section sets `Enabled` to `true`.
5. Capture the repository snapshot and persist it through `IRepositoryStore` when the repository store is enabled.
6. Index the configured repository through `ICodeIndexer`.
7. Persist the syntax index and load an existing semantic index from the core store, if present.
8. Project the syntax or combined graph with `CodeGraphProjector` and log nodes, edges and unresolved edges.
9. Persist the graph through `IGraphStore` when the graph store is enabled.
10. Vectorize semantic entities and groups with Ollama when a semantic index exists, then persist the vectors through `IVectorStore` when enabled. Optionally search Qdrant and traverse the graph.
11. Stop the host. The worker is a one shot job, not a long running service.

## Configuration

`Repository`

- `Provider`: `filesystem` or `git`.
- `Location`: directory path for both providers, or a cloneable remote reference for git.
- `Revision`: optional git revision to pin.
- `CloneDirectory`: directory used for clones of remote repositories.
- `ExcludedDirectories`: directory names skipped by the filesystem provider at any depth.
- `IncludeUntrackedFiles`: also lists untracked files in the git working tree.

`CodeVectorize`

- `Enabled`: enables semantic vectorization with the registered Ollama vectorizer.
- `OllamaEndpoint`, `Model`, `BatchSize`, `MaxInputCharacters`, `MaxEntities`: control the Ollama endpoint and semantic vectorization.
- `SearchQuery`: optional query executed after indexing. Search requires Qdrant and graph persistence.

`Persistence`

- `CodeIndex`: core module store. `Provider` is `mongo` (default) or `sqlite`; MongoDB also takes `ConnectionString` and `DatabaseName` (`codeindexer_core` by default).
- `Repository`: repository module store. `Provider` is `sqlite`; `ConnectionString` defaults to `Data Source=repositories.db`.
- `Graph`: graph module store. `Provider` is `sqlite` (`ConnectionString` defaults to `Data Source=graphs.db`) or `neo4j` (`ConnectionString` is a Bolt URI, plus `Username`, `Password` and `Database`).
- `Vectorize`: vectorization module store. `Provider` is `sqlite` (`ConnectionString` defaults to `Data Source=vectors.db`) or `qdrant` (`ConnectionString` is a gRPC endpoint such as `http://localhost:6334`, with optional `ApiKey`, `CollectionPrefix` and `Distance`).

Each section has its own `Enabled` flag. A section that is disabled keeps its store out of the container, so a run that only needs in-memory results never creates a database file or opens a connection. An unsupported provider fails startup with an explicit message.

Settings come from `appsettings.json`, environment variables such as `Repository__Provider=git`, or command line arguments.

## Running

```sh
dotnet run --project Host/CodeIndexer.Worker -- --Repository:Provider=filesystem --Repository:Location=/path/to/repo
dotnet run --project Host/CodeIndexer.Worker -- --Repository:Provider=git --Repository:Location=https://github.com/owner/repo.git --Repository:Revision=main
dotnet run --project Host/CodeIndexer.Worker -- --Repository:Provider=git --Repository:Location=/path/to/local/repo --CodeVectorize:Enabled=true
dotnet run --project Host/CodeIndexer.Worker -- --Repository:Provider=filesystem --Repository:Location=/path/to/repo --Persistence:CodeIndex:Enabled=true --Persistence:Graph:Enabled=true --Persistence:Repository:Enabled=true --Persistence:Vectorize:Enabled=true
dotnet run --project Host/CodeIndexer.Worker -- --CodeVectorize:SearchQuery="order payment"
```

## Viewing the sample graph

The default repository is `davidfowl/TodoApi` pinned to a commit. With MongoDB and Neo4j running and their credentials configured in `appsettings.Local.json`, run `dotnet run --project Host/CodeIndexer.Worker`. The worker runs one indexing pass, saves its code index and graph, and exits.

Open Neo4j Browser at `http://localhost:7474`, sign in with the configured Neo4j credentials, and run:

```cypher
MATCH (graph:CodeGraph {repositoryName: 'TodoApi'})
MATCH (source:CodeEntity {graphId: graph.graphId})-[relationship]->(target)
RETURN source, relationship, target
LIMIT 150
```

When switching to another Git repository, set `Repository:Revision` to a revision in that repository or an empty value to use its working tree.

## Failure behaviour

- Successful passes shut down with exit code `0`.
- Failures are logged with the full exception and set exit code `1`. This matters because the worker stops the host itself, and without explicit reporting a background exception would end the process with exit code `0`.
- Cancellation is treated as an expected shutdown and does not change the exit code.
- When no semantic index is available, the worker skips semantic vectorization.
- When a module's persistence is enabled but its store is not registered, the worker logs a warning and continues the pass instead of failing.
- The graph uses the syntax index key; the semantic vector set uses `semantic:` plus that key. Vector IDs match semantic graph node IDs.
