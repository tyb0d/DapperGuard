# DapperGuard

A build-time Roslyn analyzer for Dapper and T-SQL. Runs locally without a database connection.

```csharp
db.Query<UserDto>(
    "SELECT FirstName AS FristName FROM Users WHERE Id = @UserId",
    new { Id = user.Id });
```

If UserDto has a FirstName property, DG001 suggests correcting the alias. DG002 points out that the query expects UserId while the anonymous object supplies Id. Check the value and accept the suggested binding only if it represents the intended user.

| Rule | Severity | Purpose |
| --- | --- | --- |
| DG001 | Warning | Likely typo in a column alias |
| DG002 | Warning | Missing parameter |
| DG003 | Info | Unused parameter |
| DG004 | Warning | Duplicate column name in a single-object result |

Add the package to the project containing the Dapper calls. Use PrivateAssets="all" to keep it local to that project. Configure severity in .editorconfig.

```ini
[*.cs]
dotnet_diagnostic.DG003.severity = warning
```

This preview checks constant T-SQL and simple single-use locals. Parameter checks cover anonymous objects, null and omitted parameters. Dynamic SQL, stored procedures and custom binding conventions may be skipped or produce inaccurate suggestions. Column diagnostics exclude multi-mapping and wildcard projections. Review all suggested edits before use.

MIT license. Microsoft ScriptDom is bundled under its own MIT notice in THIRD-PARTY.txt.
