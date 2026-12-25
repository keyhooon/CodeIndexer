# CodeIndexer Overview — How the Indexing Pipeline Works

This document describes the end-to-end pipeline: from reading a code repository, through Roslyn syntax
indexing, to the semantic agent, graph projection, vectorization, group refinement and optional search.
It focuses on **what each stage takes as input, what it produces, and where that output is stored**.
It describes the code as it is; it does not propose changes.

The composition root is `Host/CodeIndexer.Worker` (`Program.cs` + `IndexWorker.cs`). The worker is a one-shot
job: it runs the pipeline once and stops the host.

---

## 1. The layers at a glance

| Layer | Output | Produced by | Stored in |
|---|---|---|---|
| Repository snapshot | `RepositorySnapshot` (file inventory, no content) | `IRepositoryProvider` (Git / FileSystem) | `Persistence:Repository` (SQLite) |
| Syntax | `CodeIndex` — files, entities, syntactic relationships | Roslyn (`CodeAnalysis`) | `Persistence:CodeIndex` (Mongo / SQLite) |
| Semantic | `SemanticIndex` — semantic entities, properties, relationships, groups | Semantic agent (`CodeIndexing.Agent`) | `Persistence:CodeIndex` (Mongo / SQLite) |
| Graph | `CodeGraph` — nodes and edges | `CodeGraphProjector` | `Persistence:Graph` (Neo4j / SQLite) |
| Vectors | `VectorizeResult` — embeddings of semantic entities and groups | `OllamaSemanticVectorizer` | `Persistence:Vectorize` (Qdrant / SQLite) |

Each module owns its own domain, its own contract and its own database. The core domain knows nothing about
graphs or vectors; the host is the only place that ties the modules together.

---

## 2. Pipeline at a glance

The stages are composed in `Host/CodeIndexer.Worker/IndexWorker.cs` and run in order by
`PipelineEngine<IndexPipelineContext>`. The shared state (`IndexPipelineContext`) carries `Location`, `Syntax`,
`IndexId`, `Semantic` and `Vectors` between stages.

```mermaid
flowchart TD
    A[Worker start] --> B[syntax-index]
    B --> B1[Read repository + Roslyn: CodeIndex]
    B1 --> B2[(Mongo/SQLite: CodeIndex)]
    B --> C[syntax-graph]
    C --> C1[CodeGraphProjector.ToGraph: syntax graph]
    C1 --> C2[(Neo4j/SQLite: Graph)]
    C --> D[semantic-index]
    D -->|agent enabled| D1[AgentSemanticCodeIndexer]
    D -->|agent disabled| D2[Load stored SemanticIndex]
    D1 --> E[semantic-graph-0]
    D2 --> E
    E --> E1[(Mongo/SQLite: SemanticIndex)]
    E --> E2[(Neo4j/SQLite: combined graph)]
    E --> F[semantic-vectors-0]
    F --> F1[Ollama embeddings]
    F1 --> F2[(Qdrant/SQLite: Vectors)]
    F2 --> G{RefinementIterations > 0?}
    G -->|yes| H[semantic-refinement-i]
    H --> H1[Vector search + SemanticGroupRefiner]
    H1 --> H2[semantic-graph-i]
    H2 --> H3[semantic-vectors-i]
    H3 --> G
    G -->|no| I{SearchQuery set?}
    I -->|yes| J[semantic-search]
    I -->|no| K[End]
    J --> K
```

| Stage | Input | Output |
|---|---|---|
| `syntax-index` | `RepositoryLocation` | `CodeIndex` (and `IndexId`) |
| `syntax-graph` | `CodeIndex` | syntax `CodeGraph` |
| `semantic-index` | `RepositoryLocation` + `CodeIndex` | `SemanticIndex` (or `null`) |
| `semantic-graph-N` | `CodeIndex` + `SemanticIndex` | combined `CodeGraph` |
| `semantic-vectors-N` | `SemanticIndex` | `VectorizeResult` |
| `semantic-refinement-N` | `SemanticIndex` + `VectorizeResult` | revised `SemanticIndex` |
| `semantic-search` | `IndexId` + query | logged matches (no new data) |

---

## 3. Stage by stage

### 3.1. `syntax-index` — repository read + Roslyn

File: `Host/CodeIndexer.Worker/Pipeline/SyntaxIndexStep.cs`

1. If `Persistence:Repository:Enabled`, the repository snapshot is saved through `IRepositoryStore`.
2. `ICodeIndexer.IndexAsync(location)` runs:
   - `IRepositoryProvider` (Git or FileSystem) opens the repository and lists files.
   - `RoslynCodeAnalyzer` parses each C# file with a syntax tree only (no compilation, no restore) and
     produces `CodeEntity` / `CodeRelationship` values.
3. If `Persistence:CodeIndex:Enabled`, the `CodeIndex` is saved through `ICodeIndexStore`.
4. `state.IndexId` becomes the store key, or `CodeIndexKeys.ForIndex(repository)` when no store is enabled.

**Input:** `RepositoryLocation` (location + optional revision).

**Output:** `CodeIndex` — repository descriptor, files, entities, syntactic relationships, diagnostics.

Syntax relationships are syntactic and name-based (no semantic resolution): `Contains`, `Inherits`,
`Implements`, `Overrides`, `Calls`, `Creates`, `References`. `Inherits` vs `Implements` is decided only by
whether the base name matches an interface declared in the same file.

### 3.2. `syntax-graph` — Roslyn data mapped to a graph

File: `Host/CodeIndexer.Worker/Pipeline/SyntaxGraphStep.cs`; mapper: `Graph/CodeGraph.Domain/CodeGraphProjector.cs`

`CodeGraphProjector.ToGraph(CodeIndex)` is pure domain logic (no storage):

- **Nodes:** one `CodeGraphNode` per `CodeEntity` — `Id` = entity id, `Kind` = `CodeEntityKind` name,
  `Label` = `DisplayName`, plus `FilePath` and start line.
- **Edges:** one `CodeGraphEdge` per `CodeRelationship` — `SourceId`, optional `TargetId`, `TargetName`,
  `Kind` = relationship kind name, and `IsResolved`.
- **Target resolution:** a relationship target is resolved by simple name **only when exactly one entity in
  the index carries that name**. Ambiguous or unknown targets stay unresolved (`IsResolved = false`) and keep
  the original `TargetName` so a consumer can resolve or display them later.

If `Persistence:Graph:Enabled`, the graph is saved under the syntax index key through `IGraphStore`
(Neo4j or SQLite).

**Input:** `CodeIndex`. **Output:** syntax-only `CodeGraph` (nodes + edges, including unresolved edges).

### 3.3. `semantic-index` — the semantic agent

File: `Host/CodeIndexer.Worker/Pipeline/SemanticIndexStep.cs`; agent: `Indexing/CodeIndexing.Agent/AgentSemanticCodeIndexer.cs`

If `ISemanticCodeIndexer` is registered (`SemanticIndexing:Enabled = true`), the agent runs:

- It opens the **same repository revision** as the syntax index and takes a source snapshot.
- It processes only files that have at least one syntax entity, in index order.
- It builds the **syntax graph** (`CodeGraphProjector.ToGraph(syntaxIndex)`) and exposes it to the model
  through read-only tools.
- For each file it asks the model for JSON assertions, validates them, and accumulates a `SemanticIndex`.

If the agent is disabled but `ISemanticIndexStore` is available, the latest stored `SemanticIndex` is loaded.
If neither is available, `state.Semantic` stays `null` and the later semantic stages are skipped.

**Input:** `RepositoryLocation` + `CodeIndex`. **Output:** `SemanticIndex`.

#### What the agent produces

The model returns JSON with three arrays:

```json
{
  "entities": [
    { "id": "local-id", "name": "name", "sourceEntityId": "exact-syntax-entity-id",
      "responsibility": "what it does", "usage": "how it is used" }
  ],
  "relationships": [ { "sourceId": "local-id", "targetId": "local-id-2", "kind": "uses" } ],
  "groups": [ { "id": "local-group-id", "name": "concept", "description": "meaning",
                "entityIds": ["local-id"] } ]
}
```

Validation (fail explicitly): `sourceEntityId` must be an exact syntax entity id from the same file; ids must
be unique within a file; relationships and group members must reference valid ids (local or prior semantic
ids), not names or source ids.

#### How the semantic result relates to syntax nodes

The agent does **not** mutate syntax nodes. It creates separate `SemanticEntity` values. When a semantic
entity has a `SourceEntityId`, the graph projector later adds a `DESCRIBES_CODE` edge from the semantic entity
to the syntax entity. A semantic entity can also be a concept with no `SourceEntityId` (no `DESCRIBES_CODE`
edge). So the "describe" information lives on new semantic nodes, linked back to the syntax nodes they
describe.

#### Tools available to the semantic agent

`Indexing/CodeIndexing.Agent/SemanticAgentTools.cs`:

| Tool | Purpose |
|---|---|
| `read_source(startLine, lineCount)` | Read up to 100 lines of the current file (lines > 4000 chars marked truncated) |
| `list_entities(offset)` | List up to 30 syntax entities of the current file |
| `graph_neighbors(nodeId)` | Inspect one combined graph: syntax neighbors plus any prior semantic nodes, relationships and groups linked to the entity |
| `list_prior_semantics(offset)` | List up to 30 semantic entities inferred from earlier files |
| `search_semantics(query)` | Search a compatible previously stored semantic index + graph (rebuilt from the stored semantic index; only when fingerprints match) |

Limits (`SemanticIndexing`): `MaxFiles` (100), `MaxToolCallsPerFile` (12), `MaxFileCharacters` (200000),
`TimeoutSecondsPerFile` (300). Exceeding a limit fails explicitly.

### 3.4. `semantic-graph-N` — combined graph

File: `Host/CodeIndexer.Worker/Pipeline/SemanticGraphStep.cs`

1. Checks that the `SemanticIndex` matches the current syntax index (`SourceIndexId`, repository and
   `SourceIndexFingerprint`), otherwise throws.
2. If `Persistence:CodeIndex:Enabled`, saves the `SemanticIndex` through `ISemanticIndexStore`.
3. Builds the combined graph with `CodeGraphProjector.ToGraph(syntax, semantic, indexId)`:
   - syntax nodes get the `syntax:` prefix; semantic entities get `semantic:`; groups get `semantic-group:`.
   - syntax edges keep the `syntax:` prefix and their resolved/unresolved state.
   - semantic relationships become edges between `semantic:` nodes.
   - `DESCRIBES_CODE` edges link a semantic entity to its syntax entity (resolved only when the source
     matches and the syntax entity exists).
   - `HAS_MEMBER` edges link a `semantic-group:` node to its members (syntax or semantic).
4. Saves the combined graph through `IGraphStore`.

**Input:** `CodeIndex` + `SemanticIndex`. **Output:** combined `CodeGraph`.

### 3.5. `semantic-vectors-N` — vectorization

File: `Host/CodeIndexer.Worker/Pipeline/SemanticVectorStep.cs`; vectorizer: `Vectorize/CodeVectorize.Semantic/OllamaSemanticVectorizer.cs`

If `state.Semantic` is present and `CodeVectorize:Enabled`, `ISemanticVectorizer.VectorizeAsync(state.Semantic)`
runs.

**Exactly what is vectorized:** semantic entities and semantic groups — **not** syntax entities and **not**
relationships.

Text is built by `SemanticDocumentBuilder`:

- **Entity:** `kind`, `name`, and every semantic property (e.g. `responsibility`, `usage`, `refinement`).
- **Group:** `kind: semantic group`, `name`, `description`.

The texts are sent to Ollama's `/api/embed` endpoint (configured via `CodeVectorize:OllamaEndpoint` and
`CodeVectorize:Model`; the worker default model is `bge-m3:latest`), in batches of `BatchSize` (16), each
document truncated to `MaxInputCharacters` (4000).

**Identifiers:** vector id = `semantic:<entityId>` or `semantic-group:<groupId>`. The vector set is stored
under key `semantic:<indexId>` in `IVectorStore` (Qdrant or SQLite).

If refinement is enabled (`RefinementIterations > 0` and the semantic agent is registered), the step also
verifies that every semantic entity and group has an embedding; otherwise it throws.

**Input:** `SemanticIndex`. **Output:** `VectorizeResult` (and persisted vector set).

### 3.6. `semantic-refinement-N` — grouping agent

Files: `Host/CodeIndexer.Worker/Pipeline/SemanticRefinementStep.cs`, `Indexing/CodeIndexing.Agent/SemanticGroupRefiner.cs`

This runs only when the semantic agent is registered. For `i = 1 .. RefinementIterations` (default 2):

1. **Candidate generation (`semantic-refinement-i`):**
   - For each vector whose id starts with `semantic:` (semantic entities only), query the vector store for
     its nearest neighbours (`NeighborsPerEntity`, default 5).
   - Keep neighbours whose score is `>= SimilarityThreshold` (default 0.75), append the source entity,
     deduplicate, and keep sets with at least 2 members.
   - Deduplicate candidate sets and cap them at `MaxGroupsPerIteration` (default 20).
2. **Group agent (`SemanticGroupRefiner`):**
   - One structured-JSON agent call per candidate set. **It does not use the read-only tools** used by the
     initial semantic indexer; it works only from the candidate JSON passed in the prompt (candidate entities
     with `Id`, `Name`, `SourceEntityId`, `Properties`, evidence, plus relationships among them).
   - It returns `{ "group": ..., "updates": [...], "relationships": [...] }`:
     - `group` — create a meaningful group (or `null` to reject the candidate);
     - `updates` — add a `refinement` property to an entity's description;
     - `relationships` — new relationships between two different members of the group.
   - Invalid output is retried up to 3 times, then fails.
   - A created group gets id `similarity:` + SHA-256 of its sorted member ids, and one
     `SemanticGroupMember` (domain `Semantic`) per member.
3. **`semantic-graph-i`:** persist the revised `SemanticIndex` and re-project/re-save the combined graph.
4. **`semantic-vectors-i`:** re-embed all entities and groups and save the new vector version.

**The group as a graph node:** each `SemanticGroup` is projected as a `CodeGraphNode` with id
`semantic-group:<groupId>` and kind `SemanticGroup`. Its members are attached with `HAS_MEMBER` edges from
the group node to the member nodes. So a group is a node wired to the several nodes it groups together.

Similarity is a hint, not proof: the agent can reject a candidate and is expected to require supporting
evidence.

### 3.7. `semantic-search` — optional

File: `Host/CodeIndexer.Worker/Pipeline/SemanticSearchStep.cs`; search: `Host/CodeIndexer.Worker/SemanticGraphSearch.cs`

If `CodeVectorize:SearchQuery` is set, the query is embedded and the nearest nodes are read from the vector
store (rejecting graph/vector version mismatches via `SemanticCreatedAtUtc`), then resolved graph edges are
traversed in either direction up to depth 1 (the search API supports depth 0–3). Matches are logged; this
stage writes no new data.

---

## 4. Answers to common questions

**Is there an indexing stage before each store?**
Yes. `syntax-index` produces the `CodeIndex` (Roslyn) and optionally writes it to the core store; `syntax-graph`
projects that same index into the syntax graph and optionally writes it to the graph store. Both derive from
the single Roslyn pass.

**How does Roslyn data become graph data?**
`CodeGraphProjector.ToGraph(CodeIndex)` maps every `CodeEntity` to a node and every `CodeRelationship` to an
edge, resolving an edge target by unique simple name when possible and otherwise leaving it unresolved.

**Does the semantic agent edit the syntax nodes?**
No. It produces separate `SemanticEntity` values; the combined graph links them to syntax entities with
`DESCRIBES_CODE` edges.

**What does vectorization embed, and with what?**
Semantic entities (kind, name, properties) and semantic groups (name, description) — not syntax entities and
not relationships — using Ollama `/api/embed` with the configured model (default `bge-m3:latest`).

**How does grouping work?**
Vector similarity proposes candidate sets; the `SemanticGroupRefiner` agent (no tools, single JSON call,
retries on invalid output) accepts or rejects each candidate, optionally refines descriptions and adds
relationships, and the accepted group is stored as a `SemanticGroup` node connected to its members with
`HAS_MEMBER` edges.

---

## 5. Identifiers and storage

- Index key: `CodeIndexKeys.ForIndex(repository)` = first 16 bytes of SHA-256 of `provider|location|revision`.
- Graph ids: `syntax:<id>`, `semantic:<id>`, `semantic-group:<id>`.
- Vector set key: `semantic:<indexId>`; vector ids: `semantic:<entityId>` and `semantic-group:<groupId>`.
- Each module writes only to its own database: core (`CodeIndex`, `SemanticIndex`), repository snapshots,
  graph, and vectors are kept separate.

---

## 6. One-line summary

**Repository → Roslyn → `CodeIndex` → (syntax graph) → semantic agent → `SemanticIndex` → combined graph →
embeddings → vector store → similarity candidates + grouping agent → refined graph and vectors → optional
graph/vector search.**

Every stage writes its output to its own module's store, and the host only coordinates the order.

---

## 7. Block layer — the same work as composable blocks

The block layer is an optional higher layer above the modules. Each block is a facade over the module contracts
above, registered fluently as `services.AddBlocks(configuration).Add…()`, and chained in a `BlockPipeline` over one
shared `BlockContext` (`Location`, `Snapshot`, `Syntax`, `IndexId`, `Semantic`, `Vectors`, `Graph`). No existing
module project references a block project; the dependency points one way, from blocks to modules.

The block composition splits the agentic semantic pass into three blocks:

| Block | Facade | Core | Input | Output |
|---|---|---|---|---|
| Deterministic syntax graph | `ISyntaxGraphBlock` (`CodeIndexing.Roslyn.Blocks`) | `CodeGraphProjector.ToGraph(CodeIndex)` | `CodeIndex` | syntax-only `CodeGraph` |
| Semantic nodes | `ISemanticNodeBlock` (`CodeVectorize.Blocks`) | `AgentSemanticNodeIndexer` (`CodeVectorize.Semantic`) | `RepositoryLocation` + `CodeIndex` | `SemanticIndex` with entities (descriptions) + `VectorizeResult` |
| Semantic edges | `ISemanticEdgeBlock` (`CodeGraph.Blocks`) | `AgentSemanticGraphIndexer` (`CodeGraph.Semantic`) | `CodeIndex` + `SemanticIndex` | `SemanticIndex` with relationships, groups and memberships + combined `CodeGraph` + `VectorizeResult` |

### 7.1. Deterministic syntax graph block

`SyntaxGraphBlock` maps the Roslyn `CodeIndex` to the syntax-only graph and stores it when an `IGraphStore` is
registered. This is the first graph pass; it contains only syntax nodes and edges.

### 7.2. Semantic nodes block

`SemanticNodeBlock` runs `AgentSemanticNodeIndexer`, saves the semantic index when an `ISemanticIndexStore` is
registered, embeds the produced entities with `ISemanticVectorizer` and stores the vectors under `semantic:<indexId>`
when an `IVectorStore` is registered. The agent has the shared read-only tools (`read_source`, `list_entities`,
`graph_neighbors`, `list_prior_semantics`, `search_semantics`): it reads one combined graph of syntax and prior
semantic nodes, so on a re-run it sees the previous pass's semantic nodes, relationships and groups. It returns only
`entities` (descriptions linked to syntax nodes through `SourceEntityId`); it does not produce relationships or
groups.

### 7.3. Semantic edges block

`SemanticEdgeBlock` runs `AgentSemanticGraphIndexer` over the semantic nodes produced by the node block. The agent
returns `relationships` and `groups` (with memberships) that reference exact semantic entity ids. The block then
saves the enriched semantic index, re-projects the combined graph through `CodeGraphProjector.ToGraph(syntax,
semantic, indexId)` and re-embeds the semantic index, so the combined graph's `SemanticCreatedAtUtc` matches the
vector set's `CreatedAtUtc`.

### 7.4. Order and iteration

The block worker runs `repository → indexing → syntax graph`, then runs `semantic nodes → semantic edges` for
`SemanticIndexing:Iterations` passes (default 1). Each pass rebuilds the semantic nodes and then the semantic edges,
reading the previous pass as context through the prior semantic index, so repeated passes can improve the result.
When the agentic blocks are not registered, the worker falls back to the indexing block's semantic pass, the
combined graph and optional vectorization, matching the `pipeline` mode.

### 7.5. Shared agent contracts

`CodeIndexer.Agent.Abstractions` holds the shared contracts and read-only tools used by both agentic blocks:
`ISemanticNodeIndexer`, `ISemanticGraphIndexer`, `ISemanticContextSearch`, `SemanticAgentTools`,
`SemanticAgentOptions`, `SemanticAgentTelemetry` and `SemanticAgentJson`. The fluent entry points
`AddSemanticNodes(configuration)` and `AddSemanticEdges(configuration)` return builders whose `AddAgent` extension
registers the concrete indexer (`AgentSemanticNodeIndexer` in `CodeVectorize.Semantic`,
`AgentSemanticGraphIndexer` in `CodeGraph.Semantic`).
