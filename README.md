# DapperGuard

[![Build](https://github.com/tyb0d/DapperGuard/actions/workflows/check.yml/badge.svg?branch=main)](https://github.com/tyb0d/DapperGuard/actions/workflows/check.yml) [![NuGet preview](https://img.shields.io/nuget/vpre/Tyb0d.DapperGuard.svg)](https://www.nuget.org/packages/Tyb0d.DapperGuard) [![Downloads](https://img.shields.io/nuget/dt/Tyb0d.DapperGuard.svg)](https://www.nuget.org/packages/Tyb0d.DapperGuard#versions-body-tab)

Catch T-SQL mapping mistakes in Dapper calls during a C# build. DapperGuard runs locally as a Roslyn analyzer and needs no database connection.

[What DapperGuard found in 100 repositories](CASE-STUDY.md) · Two reproduced bugs, one intentional mismatch and the limits of the survey.

## Install from NuGet

In a C# project that uses Dapper and SQL Server, run the following with the .NET 8 SDK or later.

```sh
dotnet add package Tyb0d.DapperGuard --version 0.1.0-alpha.4
dotnet build
```

The [NuGet preview](https://www.nuget.org/packages/Tyb0d.DapperGuard/0.1.0-alpha.4) runs during the build. If you already installed the local `DapperGuard` package, remove it before adding `Tyb0d.DapperGuard`.

## Two mistakes in one query

![A Dapper build with DG001 and DG002, followed by the corrected code](docs/demo.gif)

```csharp
db.Query<UserDto>(
    "SELECT FirstName AS FristName FROM Users WHERE Id = @UserId",
    new { Id = user.Id });
```

This compiles in ordinary C#. The misspelled alias can leave `FirstName` null, and the supplied parameter has the wrong name. DapperGuard offers two edits. Review each one to confirm the intended mapping.

```csharp
db.Query<UserDto>(
    "SELECT FirstName AS [FirstName] FROM Users WHERE Id = @UserId",
    new { UserId = user.Id });
```

| Rule | Severity | What it flags | Quick fix |
| --- | --- | --- | --- |
| DG001 | Warning | A likely typo in a result alias | Correct the alias in a direct literal |
| DG002 | Warning | A SQL parameter with no matching value | Bind a single unused inline member |
| DG003 | Info | An anonymous member the query never uses | Review the caller |
| DG004 | Warning | Repeated result names such as two columns called Id | Choose distinct names for your model |

## Run the example from source

Use .NET 8 SDK or later. Tested with SDK 8.0.419, Roslyn 4.8 and Dapper 2.1.66. From a source checkout, pack the analyzer before building the example.

```sh
dotnet pack src -c Release -o artifacts
dotnet build example
```

The example intentionally triggers DG001, DG002 and DG004. Open the example in a Roslyn-compatible editor and look for a quick action on the alias or the mismatched anonymous member. Review proposed edits before applying them.

### Alternative local installation

Use a clean package cache when testing a local build of an already published version. Replace the path below with the absolute path to the artifacts directory from the source build. The original GitHub alpha.4 download used the older local ID `DapperGuard`.

```sh
dotnet add package Tyb0d.DapperGuard --version 0.1.0-alpha.4 --source "/path/to/artifacts"
```

Keep the local package source available for clean restores. To avoid passing the analyzer to downstream projects, use `PrivateAssets="all"` on the package reference. This package has no application runtime dependencies.

### Configure diagnostics

Add the following to `.editorconfig` to show unused members in builds and suppress duplicate names where intentional.

```ini
[*.cs]
dotnet_diagnostic.DG003.severity = warning
dotnet_diagnostic.DG004.severity = none
```

## What gets checked

**Parameters.** Query, QueryFirst, QuerySingle, QueryMultiple, Execute and ExecuteScalar, including async and applicable OrDefault variants. Supply an anonymous object, null or no parameter argument. Checks cover one T-SQL batch of SELECT, INSERT, UPDATE, DELETE, DECLARE and SET variable statements. Comments, string literals, @@ functions and locally declared variables are excluded. With exactly one missing and one extra name, DG002 reports the pair together. Its quick action preserves the expression and changes only the inline binding. Shared declarations are never rewritten.

**Result columns.** DG001 and DG004 inspect a single explicit SELECT list for a class with a parameterless constructor and writable members. Matching ignores case. DG001 looks for one insertion, deletion, substitution or adjacent swap in an alias of at least three characters with one plausible unselected member. DG004 compares output names, including bare columns from joins. It skips multi-mapping and wildcard projections. For example, `SELECT u.Id, t.Id` needs distinct names if both IDs belong on one object.

**Limits.** The analyzer reads constant SQL and simple single-use local variables up to 65,536 characters, including inline CommandDefinition calls. It skips runtime-built SQL, stored procedures, unknown parameter types such as DynamicParameters, and syntax the T-SQL parser cannot parse, including some Dapper list expansions. Custom type maps and global underscore matching can cause misleading suggestions. The analyzer recognizes an explicit MatchNamesWithUnderscores assignment immediately before a query. It cannot verify the database schema, infer business intent or guarantee a query is correct.

## Found a false positive or a missed warning?

[Open an issue](https://github.com/tyb0d/DapperGuard/issues/new) with a small C# example, the SQL, the result type, and what you expected from the build. Replace real data and private schema names with fictional examples. Leave out connection strings and credentials.

## Verify locally

```sh
dotnet run --project tests
dotnet run --project verification
python3 tests/public_cases.py
python3 tests/install.py
python3 example/compare.py
```

The first command runs the local regression suite. The second exercises parameter binding on synthetic SQLite data in memory. The public cases script downloads three pinned source archives and repeats the regression suite with six additional cases. The last two commands need the packed analyzer. The install test uses a temporary project and a fresh package cache. The comparison builds each example separately with Dapper.AOT and DapperGuard.

The [100-repository survey](scan/README.md) covers 3,600 Dapper calls and includes pinned revisions, results and reproduction instructions. The survey uses partial compilations and does not execute third-party projects.

## License

MIT. The package includes Microsoft ScriptDom under its own MIT notice in THIRD-PARTY.txt. DapperGuard is an independent project.
