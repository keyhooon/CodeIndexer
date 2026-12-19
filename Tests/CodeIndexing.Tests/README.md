# Indexing tests

Run the analyzer, indexing and SQLite integration tests with:

```sh
dotnet test Tests/CodeIndexing.Tests/CodeIndexing.Tests.csproj
```

Git and the .NET 9 SDK are required. The tests create temporary local repositories and databases and do not require remote Git repositories. The MongoDB test is skipped unless `CODEINDEXER_TEST_MONGODB` contains a MongoDB connection string. The configured account must be able to create and drop a uniquely named temporary test database.

PowerShell example:

```powershell
$env:CODEINDEXER_TEST_MONGODB = '<MongoDB connection string>'
dotnet test Tests/CodeIndexing.Tests/CodeIndexing.Tests.csproj
Remove-Item Env:CODEINDEXER_TEST_MONGODB
```

The integration tests index source files through the repository providers and round-trip the resulting domain model through SQLite or MongoDB. MongoDB and SQLite tests use isolated data and do not write to the application's database.
