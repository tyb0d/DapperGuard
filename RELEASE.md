# Maintainer checklist for 0.1.0-alpha.4

## Before publication

- Review the MIT license, contributor attribution, package ID and repository owner. Public name searches do not reserve a name.
- Select the GitHub repository and set its description to “Roslyn analyzer for Dapper that catches missing SQL parameters, alias typos and duplicate columns during builds.”
- Suggested topics include dapper, dotnet, csharp, roslyn-analyzer, sql-server and code-fix.
- Verify both code actions interactively in Visual Studio or another Roslyn host. Open example/Example.csproj after packing. Confirm the FristName edit and the Id to UserId binding, then undo both edits.
- Use a clean checkout, a fresh package cache and a .NET 8 SDK. The commands below prepare local files only. Set REPOSITORY_URL to the selected GitHub project URL for package metadata.

```sh
dotnet run --project tests
dotnet run --project verification
dotnet pack src -c Release -o artifacts -p:RepositoryUrl="$REPOSITORY_URL" -warnaserror
python3 tests/install.py
python3 tests/public_cases.py
python3 example/compare.py
```

## Manual preview release

1. Push the reviewed source to the main branch of the selected public repository. Confirm the Check workflow passes.
2. While signed in to [NuGet.org](https://www.nuget.org/), open Trusted Publishing and create a GitHub policy for the repository owner, repository DapperGuard, workflow file `publish.yml` and environment `release`. Restrict it to DapperGuard and allow the initial package publication. See [Microsoft’s setup guide](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing).
3. In GitHub Actions, choose Publish DapperGuard preview, then Run workflow on main. Enter the exact prerelease version and the NuGet profile username. No API key is required as input. This action publishes the package once validation passes. Do not dispatch it for a dry run.
4. Confirm the listed package restores in a new consumer. Create a GitHub prerelease for the published commit using CHANGELOG.md. The included local alpha.4 tag identifies the earlier tested snapshot. Before the first public tag, make sure the public tag names the actual published commit.
5. Update the public README installation instructions after NuGet indexing. Adapt the announcement below to the community's rules and include working links.

## Suggested announcement after publication

I built DapperGuard after seeing how easily a one-letter SQL alias typo can leave a C# property at its default value. The analyzer runs during builds and needs no database access. It also catches missing parameters and duplicate result names. I tried it on 30 public repositories and found a missing parameter in an Execute call. I’d love to hear which warnings helped, which were noisy, and which Dapper patterns you want supported next.
