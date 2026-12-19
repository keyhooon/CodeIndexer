# Repository tests

Run the Git, file system, SQLite and end-to-end repository tests with:

```sh
dotnet test Tests/CodeRepository.Tests/CodeRepository.Tests.csproj
```

The tests require Git and the .NET 9 SDK. They create isolated temporary repositories and SQLite databases and do not require network access after NuGet packages are restored. The integration tests clone local `file://` URLs, read repository content and save and reload snapshot metadata from SQLite. The SQLite repository store does not persist file content.
