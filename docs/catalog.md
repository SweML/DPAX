# Package catalog

The NuGet V3 service index advertises `Catalog/3.0.0`. Catalog consumers can follow the index to pages and then to package snapshots. Each successful push and each change in listing state produces a new event. Repeating an operation that leaves the listing state unchanged leaves the catalog unchanged.

The migration adds one snapshot for each existing version using its listing state at upgrade time. Historical listing changes from before the migration are unavailable.
