# CodeIndexer.Worker

Background worker host. It is the composition root of the solution: it binds each module's configuration, selects a repository provider, runs the indexing pipeline, projects the graph and optionally vectorizes the result. Every module's store is optional and writes to its own database.

## Worker modes

`Worker:Mode` selects how the host composes the work:

- `pipeline` (default): runs the existing `IndexWorker` pipeline, including semantic refinement and search.
- `blocks`: runs `BlockIndexWorker`, which arranges the block facades in order through a `BlockPipeline`: repository capture, syntax index, deterministic syntax graph, then the agentic semantic blocks (semantic nodes followed by semantic edges) for `SemanticIndexing:Iterations` passes. When the agentic blocks are not registered it falls back to the indexing block's semantic pass, the combined graph and optional vectorization. The blocks are registered with `AddBlocks(configuration).AddRepository().AddIndexing().AddSyntaxGraph().AddGraph()`, plus `AddSemanticNodes().AddSemanticEdges()` when `SemanticIndexing:Enabled` is `true` and `AddVectorize()` when `CodeVectorize:Enabled` is `true`.

Run the block composition with:

```sh
dotnet run --project Host/CodeIndexer.Worker -- --Worker:Mode=blocks --Repository:Provider=filesystem --Repository:Location=/path/to/repo
```

## Pipeline

1. Read `RepositoryOptions`, `CodeVectorizeOptions` and the four persistence sections (`Persistence:CodeIndex`, `Persistence:Repository`, `Persistence:Graph`, `Persistence:Vectorize`) from configuration.
2. Register the repository provider that `Repository:Provider` selects, then register Roslyn indexing.
3. Register the Semantic vectorizer when `CodeVectorize:Enabled` is `true`.
4. Register each module's store only when that module's section sets `Enabled` to `true`.
5. Capture the repository snapshot and persist it through `IRepositoryStore` when the repository store is enabled.
6. Index the configured repository through `ICodeIndexer`.
7. Persist the syntax index, then project and persist the syntax graph.
8. Run the semantic agent, or load an existing semantic index when the agent is disabled. Project and persist the combined graph, including `DESCRIBES_CODE` links, then embed and persist semantic entities and groups.
9. For each configured refinement iteration, query the vector store for each semantic entity's nearest neighbors. Send candidate sets above the threshold to a Microsoft Agent Framework agent, which may describe a group, refine entity descriptions and add relationships within the group.
10. Persist the revised semantic index and combined graph, then regenerate and persist embeddings before the next iteration. Optionally search Qdrant and traverse the final graph.
11. Stop the host. The worker is a one shot job, not a long running service.

The reusable `CodeIndexer.Pipeline` layer composes named asynchronous stages using .NET Dataflow. Stages run in order; an exception or cancellation stops later stages. Candidate groups are bounded and deduplicated by their members, can overlap, and are proposals rather than guaranteed exhaustive clusters. The agent may reject a candidate. A later pass uses the newly embedded descriptions; it is not guaranteed to discover a new group on every pass. Group nodes are embedded, but only entity nodes currently seed candidate searches.

## Configuration

`Seq`

- `Enabled`: enables the Serilog Seq sink and OpenTelemetry trace export; defaults to `true`.
- `ServerUrl`: Seq base URL; defaults to `http://127.0.0.1:5341`.
- `ApiKey`: optional Seq API key. Supply it through the `Seq__ApiKey` environment variable or local configuration rather than committing it.

Start the local service with `docker compose -f docker-compose.seq.yml up -d`. The service keeps its data in a Docker volume and binds only to loopback. This local configuration opts out of Seq authentication; configure authentication before exposing it to other hosts. Set `Seq:Enabled=false` to run without Seq. The worker emits a repository-indexing trace with a child span and structured start, finish, duration, and failure logs for each pipeline step. Semantic analysis and group refinement also emit child spans. Seq correlates logs and traces using their trace and span IDs. Telemetry is sent asynchronously, and a stopped or unreachable Seq instance cannot receive it.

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

`SemanticIndexing`

- `Enabled`: runs the Microsoft Agent Framework semantic indexer. It uses Ollama at `Endpoint` with the tool-capable `Model`; the default is `qwen3.5:4b`.
- `MaxFiles`, `MaxToolCallsPerFile`, `MaxFileCharacters`, `TimeoutSecondsPerFile`: bounds for each run. See `Indexing/CodeIndexing.Agent/README.md` for coverage and failure behavior.
- `Iterations`: number of semantic node-to-edge passes the block pipeline runs; defaults to `1`. Each pass rebuilds the semantic nodes and then the semantic edges, reading the previous pass as context.

`IndexPipeline`

- `RefinementIterations`: number of grouping and refinement passes, from 0 to 20; defaults to 2.
- `SimilarityThreshold`: minimum vector similarity for a candidate neighbor, from -1 to 1; defaults to 0.75.
- `NeighborsPerEntity`: maximum search results per entity, including itself; defaults to 5.
- `MaxGroupsPerIteration`: cap on candidate sets sent to the agent per pass; defaults to 20.

Refinement requires semantic indexing, vectorization, an enabled graph store and a searchable vector store (currently Qdrant). It also requires embeddings for every semantic entity and group: a `MaxEntities` limit that truncates them fails the pass. Set `RefinementIterations` to 0 to run without semantic refinement. Each store is updated separately; a failure can leave different stages at different versions. Semantic vector search checks graph and vector versions and rejects mismatches. The agent's assertions are model-generated and are not proof of correctness.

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
- When semantic indexing is disabled and no semantic index is available, the worker skips semantic vectorization.
- When a module's persistence is enabled but its store is not registered, the worker logs a warning and continues the pass instead of failing.
- The graph uses the syntax index key; the semantic vector set uses `semantic:` plus that key. Vector IDs match semantic graph node IDs.
