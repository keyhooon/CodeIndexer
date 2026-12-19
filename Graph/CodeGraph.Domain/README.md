# CodeGraph.Domain

Domain of the graph module. It projects syntax indexes and optional semantic indexes into graph nodes and edges.

For a combined graph, call `CodeGraphProjector.ToGraph(syntaxIndex, semanticIndex, sourceIndexId)`. Syntax and semantic entity identifiers receive `syntax:` and `semantic:` prefixes. Semantic relationships remain separate from syntax relationships, and `DESCRIBES_CODE` links point from semantic entities to their explicit `SourceEntityId`. Unknown targets and unmatched links remain unresolved. Semantic node and relationship metadata contains the complete serialized source assertion, including properties, provenance, confidence and evidence spans; it is stored as JSON rather than separate graph nodes.

A semantic producer must set `SourceIndexId` to the syntax store key and `SourceIndexFingerprint` to `CodeGraphProjector.SourceFingerprint(syntaxIndex)`. The fingerprint covers the serialized syntax index, excluding its creation timestamp. Source links resolve only if the repository descriptor, source key and fingerprint match and the referenced syntax entity exists. The fingerprint may change when serialization or ordering changes, producing a conservative unresolved link. The legacy syntax-only projector retains its existing IDs and output.

Each `SemanticGroup` becomes a `SemanticGroup` node with a `semantic-group:` identifier. Explicit `SemanticGroupMember` assertions become `HAS_MEMBER` edges from the group to a syntax or semantic entity. Each group and membership carries its own serialized assertion context. Missing members remain unresolved; a membership referring to a missing group is rejected. Syntax memberships require the same source verification as `DESCRIBES_CODE` links.

The worker runs the semantic agent when enabled; otherwise it loads a semantic index from the core store if one exists. An older semantic index with no fingerprint is included but its source links remain unresolved. SQLite and Neo4j preserve domain and metadata fields; older graphs without those fields remain readable. Combined graphs record the semantic index creation time so vector search can reject a differently versioned vector set.

## Responsibility

- `CodeGraph` is the projected graph: the repository descriptor and creation time of the source index plus the nodes and edges derived from it.
- `CodeGraphNode` is one entity of the index, carrying its id, kind, label, file path and line.
- `CodeGraphEdge` is one relationship of the index. Edges whose target could not be resolved are kept with `IsResolved` set to `false`, so consumers can decide whether to drop, display or resolve them later.
- `CodeGraphProjector.ToGraph` is pure domain logic: it reads the central code model and produces the graph model without touching any storage. Relationship targets are resolved by simple name only when exactly one entity carries that name.

## Notes

- The core domain knows nothing about graphs; this module depends on it, never the reverse.
- Persistence of graphs lives in `CodeGraph.Persistence.Sqlite`, in the graph module's own database.
