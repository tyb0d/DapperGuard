# DapperGuard source survey

## 100-repository compatibility survey

[Download all 100 results and commit IDs](survey100.csv). The analyzer resolved 3,600 Dapper calls across 18,219 C# files. It could compare parameters on 989 calls. Of those, 462 calls in 40 repositories supplied or referenced a parameter. Column checks covered 208 explicit projections. These are coverage measurements, not user counts.

| Rule | Reports |
| --- | ---: |
| DG001 alias suggestion | 1 |
| DG002 missing parameter | 3 |
| DG003 unused parameter | 5 |
| DG004 duplicate column | 0 |

Nine diagnostics across seven repositories include intentional test cases and repeated examples. They do not establish nine bugs.

One example illustrates why DG003 can matter. In a synthetic SQLite test with Canada and France, a filter using `LIKE '%@Country%'` returned zero rows when searching for `anad`. The quoted token is literal text. With `LIKE @Country` and the argument `new { Country = $"%{country}%" }`, the same test returned Canada. The test demonstrates the binding behavior in isolation.

### Sample and reproduction

We retained 28 original rows with a bound Dapper call and added 72 distinct revisions with at least one bound call. New candidates came from star-sorted GitHub results for non-archived C# repositories tagged dapper, size 10–5,500 KB. We filtered for a recognized license, a Dapper import and a readable archive. The sample favors small projects and includes tests, examples and non-SQL Server code. No third-party project was built or run. The original 30-project results are preserved below.

To reproduce this sample with the same scanner, run the following from a clean checkout in a POSIX shell. The manifest includes the two fields used by the download script. Use a separate archive cache to avoid mixing revisions.

```sh
SURVEY_MANIFEST=survey100.csv EXPANDED=1 python3 scan/reproduce.py scan/archives/100 > results100.csv 2> review100.log
cut -d, -f1-16 scan/survey100.csv | diff - results100.csv
```

## Alpha 4

The [expanded rerun](alpha4-expanded.csv) covered the same 30 revisions and 12,994 files. Of 2,347 bound calls, 764 supported parameter comparisons, 322 supplied or referenced a parameter and 174 had explicit result projections checked for duplicates. 140 of those projections contained aliases.

An early build flagged four repeated labels in two [Dapper multi-mapping tests](https://github.com/DapperLib/Dapper/blob/050288cf5c186af282848fbe760322c25de9a9ae/tests/Dapper.Tests/AsyncTests.cs#L415-L449). Reusing Id and Name for separate objects is intentional. After excluding the runtime splitOn overload from result checks, the final pass reported zero DG004 warnings. DG001, DG002 and DG003 findings were unchanged from alpha 3. The smaller alias count reflects the exclusion of multi-mapping calls.

In the isolated duplicate-alias example, DapperGuard issued DG004 and Dapper.AOT 1.1.0 issued DAP221. Both detected the duplicate.

The duplicate rule has positive regression examples but no confirmed natural defect in this sample. The survey is a convenience sample of applications, libraries and tests.

## Alpha 3

One missing parameter in application code, two unused sample parameters and one intentional alias mismatch were found across 30 pinned repositories. These are source-level findings. The survey did not run any third-party project.

| Metric | Original generic queries | Expanded calls including original queries |
| --- | ---: | ---: |
| Calls bound to Dapper | 1,173 | 2,347 |
| Calls whose parameters could be compared | 458 | 764 |
| Calls with at least one supplied or referenced parameter | 179 | 322 |
| Repositories containing those parameterized calls | 16 | 18 |
| DG001 alias warnings | 1 | 1 |
| DG002 missing parameters | 0 | 1 |
| DG003 unused members | 0 | 2 |

Both passes used the same revisions and 12,994 source files. The second includes non-generic queries, Execute, ExecuteScalar and QueryMultiple, plus async variants. The columns overlap. Only 322 of the expanded calls provided positive evidence about actual parameter usage. The remaining checked calls had no external parameters on either side.

### Manual review

- [AspNet.Identity.Dapper, UserClaimsTable.cs lines 77–83](https://github.com/whisperdancer/AspNet.Identity.Dapper/blob/23dea7ff866c59e7913bf795de3f626696980ccd/AspNet.Identity.Dapper/UserClaimsTable.cs#L77-L83) references @value without a matching member. The SQL compares two parameter names where a column comparison appears intended. Check the intended column and schema before changing it. A synthetic Dapper 2.1.66 reproduction using Microsoft.Data.Sqlite rejected the missing name and a corrected predicate matched exactly one of two rows. This verifies the binding problem on a local analogue. It does not establish upstream runtime behavior or a production incident.
- MiniProfiler's [ASP.NET sample](https://github.com/MiniProfiler/dotnet/blob/bcb52dd70c8707e5f60b4521f801481ba028ec92/samples/Samples.AspNet/Controllers/TestController.cs#L140-L154) and [MVC5 sample](https://github.com/MiniProfiler/dotnet/blob/bcb52dd70c8707e5f60b4521f801481ba028ec92/samples/Samples.Mvc5/Controllers/HomeController.cs#L331-L344) supply name while the SQL uses only duration and yesterday. These are two copies of one sample pattern. Neither demonstrates a runtime failure.
- The Dapper TestExtraFields warning described below remains intentional. No alias bug was confirmed.

### Isolated build comparison

Each row was compiled in a separate rebuild under .NET SDK 8.0.419 with Dapper 2.1.66. Dapper.AOT 1.1.0 had module-level AOT and SQL Server mode enabled. DG003 was promoted to a warning to make informational output visible. A dash means no compiler diagnostic was observed for that case.

| Case | DapperGuard alpha 3 | Dapper.AOT 1.1.0 |
| --- | --- | --- |
| FristName alias | DG001 | — |
| Id supplied for @UserId | DG002 | DAP018, DAP214 |
| @UserId with no parameter object | DG002 | — |
| Extra member alongside a used one | DG003 | — |
| Wrong name with single-use local SQL | DG002 | — |
| Valid call | — | — |

These six examples measure one configuration. Run the commands below after packing the analyzer.

```sh
python3 example/compare.py
dotnet run --project verification
```

[Original call set](alpha3.csv) · [Expanded call set](alpha3-expanded.csv)

## Earlier alias-only survey

The question was whether DG001 could find real mapping mistakes. This is a convenience sample of 30 public GitHub repositories, including libraries, tests, teaching examples and applications. Selection favored projects with generic query calls and apparent SQL aliases. These results cannot estimate the prevalence of mistakes in production.

### Alpha 1 and 2 findings

No confirmed upstream bugs. Of 12,994 C# files, the survey found 1,528 syntactic candidates and bound 1,173 calls to Dapper. The updated rule reached identifier aliases in 142 calls (12.1% of bound calls) across only five repositories. Dapper tests accounted for 82 of those calls. The other 25 repositories provide no evidence of alias accuracy.

| Stage | Alpha 1 | Alpha 2 |
| --- | ---: | ---: |
| Eligible class result | 717 | 717 |
| SQL resolved | 409 | 464 |
| Supported SELECT | 161 | 176 |
| Calls containing aliases | 132 | 142 |
| Alias occurrences | 469 | 481 |
| Diagnostics | 3 | 1 |
| Confirmed defects | 0 | 0 |

All ten additional calls with aliases were in Dapper tests. Before adding more rules, target applications with handwritten T-SQL and measure which common patterns prevent analysis. Keep injected mutations separate from natural defects.

### Baseline review

All three baseline diagnostics came from two deliberate test cases in Dapper itself.

- [Issue1993_Query](https://github.com/DapperLib/Dapper/blob/050288cf5c186af282848fbe760322c25de9a9ae/tests/Dapper.Tests/ConstructorTests.cs#L270-L284) enables underscore matching directly before a query. Both field_first and field_last correctly populate the expected properties. Alpha 2 recognizes this explicit setting. A setting elsewhere in an application is still invisible to the rule.
- [TestExtraFields](https://github.com/DapperLib/Dapper/blob/050288cf5c186af282848fbe760322c25de9a9ae/tests/Dapper.Tests/MiscTests.cs#L337-L346) deliberately returns Name1. The suggested Name would change the purpose of the test. This stays a warning because a trailing digit could be a genuine typo elsewhere.

## Method and limitations

The scanner takes GitHub source ZIPs, reads C# entries under 1,000,000 bytes and creates a partial Roslyn compilation for each archive. For Dapper itself it reads only tests/Dapper.Tests so the local SqlMapper source cannot shadow the referenced package. It uses .NET 8 references, Dapper 2.1.66, common global imports and minimal SqlConnection stand-ins. No external project code or build scripts run. No databases are contacted.

In the original scan, candidates are calls named like supported Query methods with a single explicit type argument. Some belong to unrelated APIs. Bound calls resolve to Dapper.SqlMapper in the Dapper assembly. Missing project dependencies, conflicting namespaces and compilation symbols can prevent binding. The scanner directly invokes the analyzer's inspection logic on those calls with counters compiled only into the survey tool. It bypasses IDE filtering, generated-code exclusions and project diagnostic configuration.

The DTO column counts eligible parameterless classes. The next column counts resolved SQL strings, which may include procedure names. Parsed counts supported SELECT shapes with available members, aliased counts those containing identifier aliases, and aliases counts those identifiers. Unmatched is the raw name mismatch count before underscore handling and typo filtering. Repeated calls count separately. Alpha 3 adds checked and parameterized counts, followed by separate diagnostic counts.

## Reproduce

Use .NET SDK 8.0.419 and Python 3 from the repository root. The optional argument is a directory for caching the pinned archives. The script validates the commit stored in each archive comment. The current scanner includes a DG004 column and the alpha 4 multi-mapping exclusion. The second command reproduces the expanded alpha 4 result. The second command uses a POSIX shell.

```sh
python3 scan/reproduce.py > results.csv 2> review.log
EXPANDED=1 python3 scan/reproduce.py > expanded.csv 2> expanded.log
```

[Source revisions](sources.csv) · [Alpha 1 results](alpha1.csv) · [Alpha 2 results](alpha2.csv)
