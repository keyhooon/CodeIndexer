# CodeIndexer.Domain.Abstractions

Shared domain types for syntax and semantic indexes. `ICodeIndex` exposes only the repository descriptor and creation time; `RepositoryDescriptor`, `CodeSpan` and `CodeDiagnostic` are shared value types. The syntax and semantic models retain their own entities, relationships and other model-specific data. Shared types use the existing `CodeIndexer.Domain` namespace.
