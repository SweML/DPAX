# NuGet client integration test plan

Status: Deferred until SQLite persistence and deterministic test seeding are available.

The goal is to verify that real NuGet clients can use Dpax as a package source. Existing API tests remain useful for checking endpoint behavior; this future suite will also exercise service discovery, real HTTP requests, package resolution, and downloads through the .NET CLI.

This is future work. Prioritize SQLite and the underlying package behavior before implementing this suite. The proposed structure and fixtures below can be adjusted as the storage design develops.

## Prerequisites

- SQLite persistence with a way to configure a separate database file for tests.
- Package metadata and package content storage that can use temporary locations.
- A repeatable way to create the schema and seed a known set of packages.
- Configuration for binding the server to a test address and port. URLs advertised by the service index must point to that running instance.
- Search support for the first scenarios, followed by package resolution and download support before adding restore scenarios.

## Test structure

Use a separate xUnit project, provisionally `tests/Dpax.ClientTests`, so client integration tests appear in the existing CI test reports.

Start Dpax as a separate process listening on a local port, then invoke actual `dotnet` commands against its service index. Keep the server, database, and package files local to the CI runner. These tests should not depend on a deployed environment or on nuget.org for fixture packages.

For each isolated test environment:

1. Create a temporary directory for the SQLite database, package storage, client cache, and consumer projects.
2. Create the database schema through the application's normal schema initialization or migration mechanism.
3. Seed package metadata and matching package contents.
4. Start Dpax with those storage paths and the test listening address.
5. Wait for readiness with a bounded timeout, checking for early process exit.
6. Execute client commands and assert their results.
7. Capture client output and server logs before stopping the server and removing temporary state, including after failures.

Read-only scenarios may share a seeded server within a test collection. Scenarios that mutate packages or storage should have their own environment. Keep parallel tests from sharing writable databases, package directories, or client caches.

## Deterministic seeding

Seed each environment explicitly. Avoid a shared developer database or a checked-in SQLite database that can drift from the schema.

Create small fixture packages with fixed IDs, versions, metadata, and known contents. Generate them locally from minimal fixture projects, or use versioned package fixtures if that becomes simpler. Any package generation needed for the suite should happen before the client assertions begin.

The seed must include both database metadata and the corresponding `.nupkg` files in the expected package storage. Search results alone are insufficient for restore tests. Metadata, dependencies, versions, and package content must agree.

Suggested fixture set, introduced as the relevant features become available:

| Fixture | Purpose |
| --- | --- |
| A package with a known ID and searchable metadata | Search and exact identity assertions |
| Two stable versions of that package | Version selection |
| A prerelease version | Stable versus prerelease filtering and resolution |
| A package depending on another fixture package | Transitive dependency resolution |
| A small library exposing a known public type | Verify the consumer can compile against the downloaded package |

Reserve an ID and version that are deliberately absent for negative cases. For an empty-feed scenario, create the schema without adding packages.

Choose the seeding entry point when the persistence design is established. Prefer existing application services where practical; a test-only seeder is also an option. Keep seed setup separate from client behavior: a restore test should not depend on publishing working first. Test publishing separately if it becomes supported.

## Client and cache isolation

Create a fresh consumer project and package directory for each restore scenario. Use an isolated NuGet configuration containing only the intended test source, and bypass the HTTP cache. Bypassing the HTTP cache alone does not prevent reuse from the global packages directory.

Use fixed package versions except in scenarios specifically testing version selection. Avoid `--ignore-failed-sources`, which could hide a broken feed. If upstream proxying becomes part of Dpax, use a local fixture upstream for routine CI tests.

## Initial scenarios

Begin with search once persisted search data and seeding are ready.

| Scenario | Client operation | Assertions |
| --- | --- | --- |
| Known package search | `dotnet package search` using the Dpax service index and JSON output | Successful exit, expected package ID and version |
| No matches | Search for an absent package | Successful exit with no matching results |
| Service discovery | Search using only the service index URL | Client follows the advertised resource to the running server |
| Empty feed | Search an initialized but unseeded database | Successful exit with no results |

Run the server on a configurable test port so hard-coded service resource URLs are exposed by the discovery scenario.

## Restore and package scenarios

Add these after package resolution and download endpoints are implemented.

| Scenario | Assertions |
| --- | --- |
| Restore a seeded package | Restore succeeds and resolves the expected version from Dpax |
| Build a consumer | Consumer code referencing a fixture package type compiles after restore; build with no further restore |
| Restore a dependency chain | Both the requested package and its dependency resolve to the expected versions |
| Request an absent package or version | Restore fails with the relevant NuGet diagnostic |
| Stable and prerelease selection | Resolved version matches the requested constraint and prerelease behavior |
| Restart with existing storage | Seeded package data remains usable after restarting Dpax against the same database and package files |

Inspect structured search output and the consumer's resolved dependency information, rather than relying only on console text or a successful exit code. Assert failure diagnostics without matching the entire CLI message verbatim.

If publishing is supported later, add a separate pack, push, restore, and build scenario using a package absent from the initial seed.

## CI execution and reporting

Keep discovery under `tests/` compatible with the existing workflow. The client test project should emit the same report formats used by the other tests, so individual scenarios and failures appear in the GitHub Actions summary.

Preserve server logs, client standard output and standard error, command exit codes, and relevant restore diagnostics as failure artifacts. Apply timeouts to server startup and each client process. Always stop child processes during cleanup.

Start with the SDK already used by CI. Consider testing additional supported SDK versions once the core behavior is stable.

## Implementation order

1. Establish SQLite persistence and package storage configuration.
2. Add deterministic schema initialization and seeding for isolated test environments.
3. Add server process lifecycle management and client command execution in the test project.
4. Add seeded search, empty search, and service discovery scenarios.
5. Add restore and consumer build scenarios when package downloads are supported.
6. Expand into dependency resolution, version selection, persistence across restarts, and publishing as those features mature.

## References

- [.NET package search](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-package-search)
- [.NET restore](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-restore)
- [NuGet cache behavior](https://learn.microsoft.com/en-us/nuget/consume-packages/managing-the-global-packages-and-cache-folders)
