# Benchmarks and load test

Measurements for NFR-13. This folder holds the BenchmarkDotNet project `NetEvolve.ForgeCMS.Benchmarks` and the k6 script. Baseline numbers, allocation budgets and time budgets exist.

## BenchmarkDotNet

Run a class (Release only):

```bash
dotnet run -c Release --project benchmarks/NetEvolve.ForgeCMS.Benchmarks -- --filter '*PageRenderingBenchmarks*' --inprocess
```

| Class | Methods | What is measured |
| --- | --- | --- |
| `Rendering/PageRenderingBenchmarks` | `PostCacheMiss`, `PostSharedTagCacheMiss`, `PostCacheHit`, `ListCacheMiss`, `ListCacheHit` | A post with a 10 KB body and the list page (10 of 25 posts), each with the page cache off (miss) and warm (hit); `PostSharedTagCacheMiss` renders a post (cache off) in a site of 150 posts that all share one tag. Black box: an in-process site (flat-file store, default theme) on a test server, requested over HTTP. |
| `Store/ContentStoreBenchmarks` | `ReadSingle`, `QueryPage`, `TagFilter`, `IndexColdBuild` | The flat-file store with 100 and 1,000 generated items: one read, page 2 of the collection (10 per page, newest first), the tag filter and the cold build of the index. |
| `Search/SearchSnippetBenchmarks`, `Search/PostgreSqlSnippetBenchmarks`, `Search/SearchIndexBuildBenchmarks`, `Search/SearchCandidatesBenchmarks` | `Page`, `Snippet`, `ReplaceAll` | A result page of the in-memory index (50 matching documents), one snippet of the PostgreSQL index (no database) and a full rebuild of the in-memory index; bodies up to 256 KB with the match at the start, at the end or in the title only; and a query that 10,000 short documents match. Run with `--filter '*.Benchmarks.Search.*'`. No budgets. |
| `Markdown/MarkdownRendererBenchmarks`, `FlatFile/FrontMatterReaderBenchmarks` | see the classes | Existing; the latter has a budget in `FlatFile/budgets.json`. |

- The content is generated at run time into a temporary folder and deleted afterwards; nothing is stored in the repository.
- The store has no tag filter of its own. `TagFilter` therefore requests the term page `/tags/bench/` (every item carries the tag `bench`), which is the only tag filter ForgeCMS has.
- `ContentStoreBenchmarks` configures its own short, in-process job (3 warm-up and 3 measured iterations), because the 1,000-item cases are slow. Started with `--job default`, BenchmarkDotNet runs the default job as well.
- Every method returns its result and the setup fails when an address does not answer 200, so no case measures an error page.
- The budget script matches the method name, so the names above are stable. Allocation budgets for these classes are in `budgets.json` next to them.

### Filter strings for `.github/workflows/benchmarks.yml`

The workflow lists the classes by name. Its filter contains these two classes:

```text
*PageRenderingBenchmarks* *ContentStoreBenchmarks*
```

### Baseline numbers

Environment: Intel i7-7567U (4 logical cores), .NET 11.0.1, BenchmarkDotNet 0.15.8, `ShortRun` (3 iterations, in process, a single launch). Median times and allocations per operation. **The times are noisy** (the intervals are wide) and only show the order of magnitude; allocations are stable and are the basis of the budgets.

| Case | Median | Allocated |
| --- | ---: | ---: |
| `PostCacheMiss` | 2,338 us | 355 KB |
| `PostSharedTagCacheMiss` | 776 us | 376 KB |
| `PostCacheHit` | 228 us | 86.6 KB |
| `ListCacheMiss` | 241 us | 109 KB |
| `ListCacheHit` | 57.6 us | 30.0 KB |

| Case | 100 items | 1,000 items |
| --- | ---: | ---: |
| `ReadSingle` | 60.6 us, 22.1 KB | 60.3 us, 22.1 KB |
| `QueryPage` | 7.71 us, 6.55 KB | 159 us, 52.3 KB |
| `TagFilter` | 281 us, 106 KB | 238 us, 106 KB |
| `IndexColdBuild` | 2.46 ms, 2,577 KB | 50.2 ms, 25,387 KB |

`PostCacheMiss`, `PostSharedTagCacheMiss`, `ListCacheMiss` and `TagFilter` were measured again after related posts and cards were built from the collection snapshot (summary, draft flag and collection per member) instead of one full file read per candidate (issue 480). Before: 2,153 KB, 23,185 KB (new case, measured with the old code), 781 KB and 329 KB. The times of the other cases and the budget times were not re-measured; the cards use a snapshot only when it is already built (a post request builds it), so the setup of `TagFilter` requests one post first. The time budget of `PostSharedTagCacheMiss` is an estimate (see Budgets).

The numbers in earlier versions of this file (for example 266 KB for `PostCacheMiss`) were stale: the benchmark code has not changed since it was added, and a run of that very commit allocates 2,134 KB for `PostCacheMiss`, so the old numbers came from an earlier draft of the run and not from a different method.

### Budgets

Allocation budgets are the local baseline plus 25 %, rounded up to 1 KB, in `Rendering/budgets.json` and `Store/budgets.json`. A key is the method name, or `Method(Parameter=value)` for a parameterized case. Time budgets (`maxMeanNanoseconds`, checked by `Markdown/check-budgets.sh`) are 5 times the mean of a default-job run on the CI runner (`benchmarks.yml`, ubuntu-26.04), rounded up to two significant digits; the time budget of `PostSharedTagCacheMiss` has no CI run yet and is estimated from the local ratio to `PostCacheMiss`, to be replaced after the first default-job run of `benchmarks.yml`. A test checks that each file names every benchmark case.

## k6 load test

`k6/sample.js` requests the home page, one post, the post list and the sitemap with a ramping number of virtual users (up to 100, 35 seconds). The thresholds in the script (`p(95)<5` ms, less than 1 % failures) document the target and never stop the run.

The container resource `k6` in `aspire/ForgeCMS.AppHost/Program.cs` (its own block at the end) runs `grafana/k6` with the script mounted read-only. It starts only on demand: it is never started by the AppHost or by the end-to-end tests.

1. Start the sample so that the container can reach it: `dotnet run -c Release --project samples/ForgeCMS.Sample -- --urls http://0.0.0.0:5080 --environment Development`.
2. Start the AppHost and start the resource `k6` by hand in the dashboard. The target is `http://host.docker.internal:5080`; set `K6:BaseUrl` (for example the environment variable `K6__BaseUrl`) to change it.
3. Without the container: `k6 run -e BASE_URL=http://localhost:5080 benchmarks/k6/sample.js`.

The image is pinned to `grafana/k6:latest` by digest through the locals `k6ImageTag` and `k6ImageDigest` in the k6 block of the AppHost. Renovate keeps the digest current (rule in `renovate.json`).

The AppHost with the k6 resource is built by a test, but the resource has not been started in the development environment (no k6 and no Docker there), so the container run and the script against it are unverified. The four addresses of the script were checked with `curl` against the running sample.
