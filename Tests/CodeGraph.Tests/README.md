# Graph tests

Run the repository-to-index-to-graph tests and SQLite round-trip test:

The integration tests also project semantic assertions, verify links and unresolved targets, and round-trip the combined graph through each provider.

```sh
dotnet test Tests/CodeGraph.Tests/CodeGraph.Tests.csproj
```

The tests require Git and the .NET 9 SDK and use temporary local repositories. The Neo4j integration test is skipped unless the following environment variables are set: `CODEINDEXER_TEST_NEO4J_URI`, `CODEINDEXER_TEST_NEO4J_USER`, and `CODEINDEXER_TEST_NEO4J_PASSWORD`. `CODEINDEXER_TEST_NEO4J_DATABASE` is optional and defaults to `neo4j`. The Neo4j test creates a uniquely identified temporary graph and removes only its own graph after the test.
