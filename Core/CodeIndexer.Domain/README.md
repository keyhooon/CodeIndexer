# CodeIndexer.Domain

Central domain of the core module. It is the model every module consumes and it depends on nothing itself, so it can be shared without pulling in git, Roslyn, Semantic Kernel, a graph store or an embedding provider. It deliberately mentions neither graphs nor vectors: those are separate modules with their own domains.

## Class diagram

```mermaid
classDiagram
    class CodeIndex {
        +RepositoryDescriptor Repository
        +IReadOnlyList~CodeFile~ Files
        +IReadOnlyList~CodeRelationship~ Relationships
        +DateTimeOffset CreatedAtUtc
        +EnumerateEntities() IEnumerable~CodeEntity~
        +EnumerateDiagnostics() IEnumerable~CodeDiagnostic~
    }

    class CodeFile {
        +string RelativePath
        +string Language
        +IReadOnlyList~CodeEntity~ Entities
        +IReadOnlyList~CodeRelationship~ Relationships
        +IReadOnlyList~CodeDiagnostic~ Diagnostics
    }

    class CodeEntity {
        +string Id
        +CodeEntityKind Kind
        +string Name
        +string? QualifiedName
        +string? ParentId
        +string Signature
        +string FilePath
        +CodeSpan Span
        +IReadOnlyList~string~ Modifiers
        +CodeTag Tag
        +string DisplayName
    }

    class CodeTag {
        +JsonObject Values
        +bool IsEmpty
        +Parse(string json) CodeTag
        +ToJsonString() string
    }

    class CodeSpan {
        +string FilePath
        +int StartLine
        +int StartColumn
        +int EndLine
        +int EndColumn
    }

    class CodeRelationship {
        +string SourceId
        +CodeRelationshipKind Kind
        +string TargetName
        +string? TargetId
    }

    class CodeDiagnostic {
        +string Id
        +string Severity
        +string Message
        +string FilePath
        +int Line
        +int Column
    }

    class RepositoryDescriptor {
        +string Name
        +string Location
        +string Provider
        +string? Revision
    }

    class CodeEntityKind {
        <<enumeration>>
        Unknown
        Namespace
        Class
        Interface
        Struct
        Record
        RecordStruct
        Enum
        Delegate
        Method
        Constructor
        Destructor
        Operator
        ConversionOperator
        Property
        Indexer
        Field
        Event
        EnumMember
        LocalFunction
    }

    class CodeRelationshipKind {
        <<enumeration>>
        Contains
        Inherits
        Implements
        Overrides
        Calls
        Creates
        References
    }

    CodeIndex "1" *-- "many" CodeFile : files
    CodeIndex "1" *-- "many" CodeRelationship : relationships
    CodeIndex --> RepositoryDescriptor : repository
    CodeFile "1" *-- "many" CodeEntity : entities
    CodeFile "1" *-- "many" CodeRelationship : relationships
    CodeFile "1" *-- "many" CodeDiagnostic : diagnostics
    CodeEntity --> CodeSpan : span
    CodeEntity --> CodeTag : tag
    CodeEntity --> CodeEntityKind : kind
    CodeEntity ..> CodeEntity : parentId
    CodeRelationship --> CodeEntity : sourceId
    CodeRelationship --> CodeEntity : targetId
    CodeRelationship --> CodeRelationshipKind : kind
```

## Responsibility

The project answers one question: what is extracted from a repository and handed to the rest of the system? It contains only data shapes and the small amount of logic that belongs to them.

- `CodeEntity` is the unit of code the system describes. It carries identity, kind, simple and qualified names, the parent entity, signature, source range, file, modifiers and a `Tag`.
- `CodeTag` is arbitrary structured metadata attached to an entity. It is a JSON object, so producers can attach any data shape — scalars, nested objects, arrays — without changing the core model. The core persistence store is MongoDB, which keeps the tag as a nested BSON document and round-trips it without knowing its keys.
- `CodeEntityKind` classifies declarations: namespaces, types, members, operators, enum members and local functions. `IsContainer` marks the kinds that can own other entities.
- `CodeRelationship` records how entities relate. It supports `Contains`, `Inherits`, `Implements`, `Overrides`, `Calls`, `Creates` and `References`. Targets are names in source syntax, and `TargetId` is set only when the producer already knows the target.
- `CodeFile` groups the entities, relationships and diagnostics reported for a single file. Unsupported files are still reported with empty collections so consumers always see the complete inventory.
- `CodeDiagnostic` carries provider identifiers, severity, message and one based position.
- `CodeIndex` is the aggregate result: repository descriptor, files, relationships and creation timestamp. `EnumerateEntities` and `EnumerateDiagnostics` flatten the index.
- `RepositoryDescriptor` records which provider produced an index and which revision was requested or resolved.

## Design rules

- Keep this project dependency free; every module references it, and it must never reference a module back.
- Never add graph, vector or storage types here. Graph models live in `CodeGraph.Domain`, vectors in `CodeVectorize.Domain`, and storage in the persistence projects of each module.
- Extend the enums instead of overloading existing values with unrelated meanings.
- Prefer adding a domain type over leaking provider specific types such as Roslyn syntax nodes, git objects or embedding vectors.
- Identity strings are opaque. Treat them as keys, not as parsable paths, so analyzers stay free to choose a stable scheme.

## Usage

```csharp
var names = index.EnumerateEntities().Select(entity => entity.DisplayName);
var relationships = index.Relationships;

// Attach arbitrary metadata to an entity without changing the core model.
var tag = new CodeTag(new JsonObject { ["complexity"] = 12, ["attributes"] = new JsonArray("HttpGet") });
var entity = existingEntity with { Tag = tag };
```
