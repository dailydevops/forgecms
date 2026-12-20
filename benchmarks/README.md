# Benchmarks and load test

Measurements for NFR-13. This folder holds the BenchmarkDotNet project `NetEvolve.ForgeCMS.Benchmarks` and the k6 script. Only baseline numbers exist so far; budgets are proposed on issue #62 and confirmed by the owner.

## BenchmarkDotNet

Run a class (Release only):

```bash
dotnet run -c Release --project benchmarks/NetEvolve.ForgeCMS.Benchmarks -- --filter '*PageRenderingBenchmarks*' --inprocess
```

| Class | Methods | What is measured |
| --- | --- | --- |
| `Rendering/PageRenderingBenchmarks` | `PostCacheMiss`, `PostCacheHit`, `ListCacheMiss`, `ListCacheHit` | A post with a 10 KB body and the list page (10 of 25 posts), each with the page cache off (miss) and warm (hit). Black box: an in-process site (flat-file store, default theme) on a test server, requested over HTTP. |
| `Store/ContentStoreBenchmarks` | `ReadSingle`, `QueryPage`, `TagFilter`, `IndexColdBuild` | The flat-file store with 100 and 1,000 generated items: one read, page 2 of the collection (10 per page, newest first), the tag filter and the cold build of the index. |
| `Markdown/MarkdownRendererBenchmarks`, `FlatFile/FrontMatterReaderBenchmarks` | see the classes | Existing; the latter has a budget in `FlatFile/budgets.json`. |

- The content is generated at run time into a temporary folder and deleted afterwards; nothing is stored in the repository.
- The store has no tag filter of its own. `TagFilter` therefore requests the term page `/tags/bench/` (every item carries the tag `bench`), which is the only tag filter ForgeCMS has.
- `ContentStoreBenchmarks` configures its own short, in-process job (3 warm-up and 3 measured iterations), because the 1,000-item cases are slow. Started with `--job default`, BenchmarkDotNet runs the default job as well.
- Every method returns its result and the setup fails when an address does not answer 200, so no case measures an error page.
- The budget script matches the method name, so the names above are stable. No budget exists for these classes yet.

### Filter strings for `.github/workflows/benchmarks.yml`

The workflow lists the classes by name. Add these two to its filter (the workflow is not edited by this change):

```text
*PageRenderingBenchmarks* *ContentStoreBenchmarks*
```

### Baseline numbers

Environment: one development machine limited to one core, .NET 11.0.1, BenchmarkDotNet 0.15.8, `ShortRun` (3 iterations, in process, a single launch). **These numbers are noisy** (the errors are as large as the means in several rows) and only show the order of magnitude. Do not derive budgets from them; the CI machine decides.

| Case | Mean | Allocated |
| --- | ---: | ---: |
| `PostCacheMiss` | 5.5 ms | 266 KB |
| `PostCacheHit` | 0.22 ms | 82 KB |
| `ListCacheMiss` | 1.8 ms | 772 KB |
| `ListCacheHit` | 0.33 ms | 28 KB |

| Case | 100 items | 1,000 items |
| --- | ---: | ---: |
| `ReadSingle` | 6.3 ms (outlier, see below) | 0.26 ms |
| `QueryPage` | 0.22 ms | 0.65 ms |
| `TagFilter` | 5.6 ms | 5.3 ms |
| `IndexColdBuild` | 16 ms (2.6 MB) | 110 ms (25 MB) |

The `ReadSingle` row for 100 items is an outlier of a noisy run (6.3 ms mean with an error larger than the mean); the 1,000-item row is the better estimate.

## k6 load test

`k6/sample.js` requests the home page, one post, the post list and the sitemap with a ramping number of virtual users (up to 100, 35 seconds). The thresholds in the script (`p(95)<5` ms, less than 1 % failures) document the target and never stop the run.

The container resource `k6` in `aspire/ForgeCMS.AppHost/Program.cs` (its own block at the end) runs `grafana/k6` with the script mounted read-only. It starts only on demand: it is never started by the AppHost or by the end-to-end tests.

1. Start the sample so that the container can reach it: `dotnet run -c Release --project samples/ForgeCMS.Sample -- --urls http://0.0.0.0:5080 --environment Development`.
2. Start the AppHost and start the resource `k6` by hand in the dashboard. The target is `http://host.docker.internal:5080`; set `K6:BaseUrl` (for example the environment variable `K6__BaseUrl`) to change it.
3. Without the container: `k6 run -e BASE_URL=http://localhost:5080 benchmarks/k6/sample.js`.

**Open item: the image is not pinned.** The tag and the digest of `grafana/k6` are supplied by the owner on issue #62. Until then the locals `k6ImageTag` and `k6ImageDigest` in the k6 block of the AppHost hold the value `UNSET`, and starting the resource fails with a message that names them. Replace both values to enable it.

The AppHost with the k6 resource is built by a test, but the resource has not been started in the development environment (no k6 and no Docker there), so the container run and the script against it are unverified. The four addresses of the script were checked with `curl` against the running sample.
