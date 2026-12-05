# Package links in NuGet clients

If you already operate a package website or a reporting page, configure its URL templates through server environment variables.

| Variable | Example |
|---|---|
| `FeedLinks__PackageDetails` | `https://packages.example.com/{id}/{version}` |
| `FeedLinks__ReportAbuse` | `https://packages.example.com/{id}/{version}/report` |

NuGet clients substitute the package ID and version before opening the URL. The destination should handle any casing and accept both normalized and original version strings. Dpax advertises each link only when its setting is present.
