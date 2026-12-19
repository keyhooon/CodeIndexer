# CodeIndexer.Semantic.Domain

Domain model for inferred code meaning: responsibilities, uses, concepts, business rules, workflows and relationships inferred from a repository. It contains data models only; it does not analyze code, call a model, generate embeddings or persist results.

## Model

- `SemanticIndex` describes one semantic result, its repository, the optional key of the source `CodeIndex`, its files and aggregate relationships.
- `SemanticFile` groups entities, relationships and diagnostics attributed to a source file.
- `SemanticEntity` represents a code element or inferred concept. `SourceEntityId` links it to a `CodeEntity` when there is an originating declaration; concepts without a matching code entity leave it null.
- `SemanticProperty` carries a named, structured JSON value, such as a responsibility, purpose, usage or business constraint. Producers define the names and shapes; multiple assertions can use the same name.
- `SemanticRelationship` connects semantic entities using a producer-defined kind, such as `validates`, `depends-on` or `implements-rule`. A missing `TargetId` means the target was not resolved to an entity in this index.
- `SemanticAssertionContext` records the producer, supporting evidence and optional confidence separately for each entity, property and relationship. An absent confidence is not a zero-confidence result. Confidence is producer-defined, expected to be between zero and one, and is not automatically comparable between producers.
- `SemanticEvidence` can point to a code entity and source span or provide an explanation without a code location.
- `SemanticGroup` represents a named concept such as order payment, independently of any one source file. It has its own identifier, description and assertion context.
- `SemanticGroupMember` records an explicit membership with its own evidence and confidence. Its member can be a semantic entity or a syntax entity; the same member can belong to multiple groups. Groups and memberships are optional on `SemanticIndex`, so older indexes remain readable.

For example, a producer can create a group and attach both kinds of member:

```csharp
var group = new SemanticGroup("order-payment", "Order payment", "Payment processing", context);
var members = new[]
{
    new SemanticGroupMember(group.Id, semanticEntity.Id, SemanticGroupMemberDomain.Semantic, context),
    new SemanticGroupMember(group.Id, syntaxEntity.Id, SemanticGroupMemberDomain.Syntax, context)
};
var groupedIndex = semanticIndex with { Groups = [group], GroupMembers = members };
```

Group IDs are unique among groups within the index and use a separate namespace from entity IDs. A membership's group must exist. Missing members remain unresolved in the graph; syntax memberships additionally require a matching source index and fingerprint. Groups and membership assertions are supplied by a producer, not inferred automatically.

Semantic entity and relationship IDs are opaque. `SemanticRelationship.SourceId` and non-null `TargetId` refer to semantic entity IDs; `SourceEntityId` and evidence source IDs refer to the originating code index instead. Entity IDs must be unique inside one semantic index. A relationship may cross files and is recorded in the aggregate `SemanticIndex.Relationships`; file-level relationships are also included there, following the core index convention.

The project references `CodeIndexer.Domain.Abstractions` for the shared index metadata, repository descriptor, source span and diagnostic. No graph, vector, storage, analyzer or model SDK types enter the domain. Semantic assertions are distinct from syntax facts and may be uncertain, inferred or unsupported; consumers should inspect their provenance and evidence before treating them as authoritative.

`System.Text.Json.Nodes` values are mutable. Producers and consumers must treat property values and supplied collections as immutable once published. This model does not validate references or confidence, define a controlled vocabulary, or merge conflicting assertions; those responsibilities belong to future producers or consumers.
