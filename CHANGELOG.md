# Release notes

## 0.1.0-alpha.4

DapperGuard checks Dapper calls at build time without connecting to your database.

- DG004 detects duplicate result names in typed queries, including repeated aliases and bare columns from joins. Dapper multi-mapping is excluded.
- DG002 now offers a quick fix for a single missing parameter paired with a single unused inline member. Review the name and the value before applying it.
- The package includes all four rules and both quick fixes. An installation test exercises the actual NuGet package in a fresh project.

### Try it

Build the example and review the warnings. If a diagnostic is wrong, share a minimal, anonymized query and the result type through the issue template. Reports involving custom mappings, intentionally repeated columns or unsupported parameter styles are particularly useful.

### Known limits

This preview targets T-SQL. Some valid Dapper extensions, dynamic SQL and custom parameter types are skipped. Editor integration has been tested through Roslyn APIs. Interactive IDE testing remains outstanding.

## Earlier internal builds

- Alpha 3 added missing and unused parameter checks.
- Alpha 2 added single-use SQL locals and inline command support.
- Alpha 1 introduced the alias typo rule and quick fix.
