# Publishing a DapperGuard preview

The repository and assembly are named DapperGuard. The NuGet package ID is **Tyb0d.DapperGuard**. Version 0.1.0-alpha.4 is already published. Never reuse a published version.

## Prepare a new version

1. Update Version in src/DapperGuard.csproj and the corresponding package version in example/Example.csproj. Update release notes, CHANGELOG.md and diagnostic release files as appropriate.
2. Use a clean checkout with the .NET 8 SDK. Run the checks below. The install test uses a fresh package cache and the local artifact.
3. Open the example in a Roslyn editor. Check the FristName alias fix and the Id to UserId binding, then undo both changes.

```sh
dotnet run --project tests
dotnet run --project verification
dotnet pack src -c Release -o artifacts -p:RepositoryUrl=https://github.com/tyb0d/DapperGuard -warnaserror
python3 tests/install.py
dotnet build example
python3 tests/public_cases.py
python3 example/compare.py
```

## Manual release only

1. Confirm Check passes on the reviewed main commit. Verify that the requested version is new and matches the project.
2. Confirm the [NuGet trusted publishing policy](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) permits tyb0d/DapperGuard, workflow file publish.yml and environment release for the existing package Tyb0d.DapperGuard. Keep the scope limited to that package.
3. To publish, manually dispatch **Publish DapperGuard preview** on main with the exact prerelease version and NuGet profile name. This publishes the validated package. Do not dispatch for a dry run.
4. After indexing, install Tyb0d.DapperGuard at that exact version in a new Dapper project using an empty package cache. Verify the expected diagnostics. Tag the published commit, create its GitHub prerelease, and update the README version and NuGet link.

The original GitHub alpha.4 asset used the local package ID DapperGuard. Its NuGet counterpart uses Tyb0d.DapperGuard with identical analyzer binaries. Install only one.
