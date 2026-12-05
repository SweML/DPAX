# Search load tests

Install [k6 1.5.x](https://grafana.com/docs/k6/latest/set-up/install-k6/) and put `k6` on PATH, or set `DPAX_K6_PATH` to its executable. The summary script is tested with k6 1.5.0's summary format.

Run from the repository root in Release mode:

```powershell
dotnet run --project performance/Dpax.Search.LoadTests -c Release
```

The runner starts the actual application on Kestrel using an available localhost port. It creates a separate SQLite database per dataset, applies the real migrations, and seeds metadata without uploading package archives. Application console logging is disabled during measurement.

k6 drives concurrent users through six search cases: browse, a selective package-ID match, a broad substring match, no matches, a deep page, and prerelease browsing. Each user cycles through the cases without think time. Users execute concurrently. A preflight check validates HTTP responses, result counts, and page sizes before measurement; requests also validate those fields under load. HTTP errors and invalid results fail the run.

## Default matrix

- 1,000, 10,000, and 50,000 packages.
- Five versions per package: three stable versions, one prerelease, and one unlisted version.
- 1, 8, and 32 concurrent users per dataset.
- Five seconds of unreported warm-up, followed by 20 seconds of measurement per combination.

The complete matrix takes approximately four minutes plus seeding and report generation. Seeding and application startup are outside the measured workload. Databases and HTML, CSV, Markdown, and raw JSON reports are saved under `artifacts/search-load-tests/<run>/`. `run.json` records the workload settings and runtime environment. Each dataset/user combination has its own report folder; the root `summary.csv` combines all combinations for comparison.

## Short smoke run

```powershell
$env:DPAX_LOAD_SIZES = "1000,10000"
$env:DPAX_LOAD_USERS = "1,8"
$env:DPAX_LOAD_SECONDS = "5"
$env:DPAX_LOAD_WARMUP_SECONDS = "1"
dotnet run --project performance/Dpax.Search.LoadTests -c Release
```

The same variables configure longer experiments. `DPAX_LOAD_SIZES` accepts comma-separated counts of at least 100 packages; `DPAX_LOAD_USERS` accepts positive concurrent-user counts. Measurement duration must be at least five seconds and warm-up at least one second. Remove the environment variables to restore defaults. The process exits unsuccessfully if the measured run contains failed requests or fails to exercise every query shape. Increase duration if a large dataset/concurrency combination cannot complete all query shapes.

## Reading the results

Compare each query's p50/p95/p99 latency, RPS, and failure count across datasets at the same concurrency. Summing query RPS gives aggregate search requests per second. Counts and latencies in the summary reports exclude warm-up. RPS uses the elapsed measurement window, including time allowed for in-flight requests to finish.

This is a closed-loop read workload: slower responses reduce the rate at which users issue their next requests. It does not impose a fixed arrival rate or identify an overload limit. Latency uses k6's HTTP request duration (send, wait, and receive); client-side JSON validation is outside that timing but reduces attainable throughput. The server and load generator run in separate processes on the same machine and compete for CPU. This is a local scaling baseline, not a production capacity estimate.

Queries repeat against a warmed cache. This does not measure cold disk access, simultaneous publishing, network latency between hosts, or different numbers of versions per package. Run longer samples more than once before drawing conclusions; short smoke runs only verify that the harness works. No performance threshold is enforced in normal CI. The project is built with the solution but is not part of the `tests/` test-project discovery.

The reports use [k6 metrics](https://grafana.com/docs/k6/latest/using-k6/metrics/) and its [constant-user executor](https://grafana.com/docs/k6/latest/using-k6/scenarios/executors/constant-vus/). Raw summary JSON also includes k6's built-in metrics, which include warm-up unless explicitly filtered by scenario.
