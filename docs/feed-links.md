# Package links in NuGet clients

If you already operate a package website or a reporting page, configure its URL templates through server environment variables.

| Variable | Example |
|---|---|
| `FeedLinks__PackageDetails` | `https://packages.example.com/{id}/{version}` |
| `FeedLinks__ReportAbuse` | `https://packages.example.com/{id}/{version}/report` |
| `FeedLinks__Owner` | `DpaxTeam` |
| `FeedLinks__OwnerDetails` | `https://packages.example.com/profiles/{owner}` |

NuGet clients substitute the package ID and version before opening the URL. The destination should handle any casing and accept both normalized and original version strings. Dpax advertises each link only when its setting is present.

When configured, the feed owner appears on every search result. Package authors still come from each package's manifest. The owner details URL requires an HTTPS template with an `{owner}` placeholder.
