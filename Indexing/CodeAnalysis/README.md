# CodeAnalysis

Code analysis layer. It defines `ICodeAnalyzer` and implements it with Roslyn, turning file content into the central domain model described by `CodeIndexer.Domain`.

## Responsibility

- `ICodeAnalyzer` receives repository relative path and decoded content, so the same implementation works for a working tree, a pinned git revision or content held in memory.
- `RoslynCodeAnalyzer` parses C# with a syntax tree only. No compilation, project reference or restore state is required, which keeps indexing fast and usable on repositories that do not build.
- Declarations become `CodeEntity` values: namespaces, types, records, delegates, methods, constructors, destructors, operators, conversion operators, properties, indexers, fields, events, enum members and local functions.
- Relationships are emitted as `CodeRelationship` values: `Contains` from the scope stack, `Overrides` from the modifier, `Calls` and `Creates` from invocations and object creation, `References` from field types and `Inherits` or `Implements` from base lists.
- Syntax diagnostics are converted to `CodeDiagnostic` values with one based positions.

## Design rules

- Analysis is syntactic by design. Overload resolution, type inference and cross assembly references require a compilation and are intentionally out of scope.
- Base types are classified as `Implements` when the name matches an interface declared in the same file; otherwise they are reported as `Inherits`. Consumers that need certainty should resolve the target through their own semantic model.
- Entity ids are file relative and derived from declaration order, which keeps them stable for a given file revision and cheap to compute.
- Unsupported files still yield a `CodeFile` with empty collections so the file inventory stays complete.

## Extending

Add a new language by implementing `ICodeAnalyzer` and reporting the same domain types. The indexer selects analyzers through `CanAnalyze`, so a solution can host several implementations side by side.
