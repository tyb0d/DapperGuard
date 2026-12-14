# What a Dapper analyzer found in 100 repositories

The most interesting result was an “unused parameter” message. A city search supplied a country, the SQL appeared to use it, and the query still missed Kyiv.

DapperGuard raised nine diagnostics across seven repositories. We reproduced two incorrect behaviors in isolated tests. One other finding was exactly what the developer intended.

## A search that silently misses a row

The [Modern SQLite example](https://github.com/anton-martyniuk/Modern/blob/cbb57f71084c995870c9d51c17ca58e1171f8ed2/examples/Modern.Dapper.Examples/Repositories/CityRepository.cs#L22-L25) passes an anonymous object with a Country property. Here’s the filter.

```sql
WHERE country LIKE '%@Country%'
```

Inside the single quotes, SQLite looks for the characters `@Country`. The parameter value never enters the comparison. That explains why DG003, normally informational, was worth following up.

To try it without a database server, use this in a SQLite session.

```sql
WITH cities(name, country) AS (
  VALUES ('Kyiv', 'Ukraine'), ('London', 'Great Britain')
)
SELECT name,
       country LIKE '%@Country%' AS original_match,
       country LIKE '%' || 'Ukraine' || '%' AS corrected_match
FROM cities;
```

Kyiv changes from 0 to 1. London stays at 0. In the application, keep the input bound and concatenate only the wildcards around the parameter.

```sql
WHERE country LIKE '%' || @Country || '%'
```

With Dapper 2.1.66 and Microsoft.Data.Sqlite 10.0.2, both `Ukraine` and `krai` returned just Kyiv. Canada and null returned no rows. The [proposed change](https://github.com/anton-martyniuk/Modern/pull/11) preserves substring matching. This is SQLite syntax. The analyzer targets T-SQL and recognized the original pattern because the syntax overlaps.

## An update missing its ID

In [a device repository](https://github.com/Boriszn/Dapp.API/blob/ec89d41174159ba8e3dc694a0056fa5bc6b36300/src/Dapp.Api/Data/Repositories/DeviceRepository.cs#L61-L65), the SQL uses two parameters.

```sql
UPDATE Devices SET DeviceTitle = @DeviceTitle WHERE DeviceId = @DeviceId
```

The call supplies only `new { device.DeviceTitle }`. DG002 flags the missing ID. The smallest change is to pass both members.

```csharp
new { device.DeviceId, device.DeviceTitle }
```

In a two-row SQLite test, the original call failed before either title changed. The corrected call renamed only the requested device. We repeated the check with Dapper 1.50.4 and 2.1.66. The upstream SQL Server application was not run.

## A warning to leave alone

Dapper’s own [TestExtraFields](https://github.com/DapperLib/Dapper/blob/050288cf5c186af282848fbe760322c25de9a9ae/tests/Dapper.Tests/MiscTests.cs#L337-L346) returns a column called Name1. DG001 suggests Name, a plausible typo correction that would undermine a test of unmapped columns. Check what a query is meant to do before accepting an edit.

## How much did the analyzer actually check?

The survey used partial Roslyn compilations at pinned revisions. No third-party application or build script ran.

| Measurement | Count |
| --- | ---: |
| C# files read | 18,219 |
| Calls resolved to Dapper | 3,600 |
| Calls eligible for parameter comparison | 989 |
| Comparisons with at least one parameter on either side | 462 |
| Repositories represented by those 462 calls | 40 |

The sample includes tests, demos and multiple SQL dialects. Dynamic SQL and missing dependencies limit coverage. These numbers describe this sample and cannot estimate how often Dapper applications have bugs.

[Inspect the counts and reproduce the survey](scan/README.md) · [Download the results](scan/survey100.csv)

## Try one build

From a C# project using Dapper and SQL Server, run the preview with the .NET 8 SDK or later.

```sh
dotnet add package Tyb0d.DapperGuard --version 0.1.0-alpha.4
dotnet build
```

Which warning would you fix, and which would you suppress? [Share a minimal example](https://github.com/tyb0d/DapperGuard/issues/new) using fictional data and no connection strings.
