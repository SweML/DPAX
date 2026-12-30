# Publishing to Dpax

Administrators can create named keys under **API keys**. Choose **Read only** for restore clients or **Read / write** for publishing and listing changes. Set a lifetime of 1–365 days. Copy the secret to a secret store before closing the dialog. Dpax stores only a digest. To rotate a key, create its replacement, update clients, then revoke the old key.

Feed reads remain public by default. To require a key for all NuGet reads, set `Publishing__RequireReadKey=true` and restart Dpax. Configure the NuGet source with Basic authentication, a nonempty username such as `nuget`, and the key as its password. For example, a source named `Dpax` can use a secret environment variable named `NuGetPackageSourceCredentials_Dpax` with the value `Username=nuget;Password=<key>;ValidAuthenticationTypes=Basic`. HTTP clients can also send the key in `X-NuGet-ApiKey`.

The optional server setting `Publishing__ApiKey` still grants read and write access independently of managed keys. Remove it and restart after migrating clients if every key must expire. Feed keys do not grant access to the management APIs.

Use a write-capable key with `dotnet nuget push --api-key`, or supply it through the NuGet client's `NUGET_API_KEY` environment variable. For a private feed, also configure source credentials for service discovery. Use HTTPS for a deployed feed and keep the key in your deployment or CI secret store.

The same key authorizes `DELETE /v3/package/{id}/{version}` to unlist and `POST /v3/package/{id}/{version}` to relist. Unlisted packages remain downloadable by exact version.

To run the CLI integration check with the repository's .NET SDK, run the following from the repository root.

```powershell
dotnet build src/Dpax -c Release
dotnet run --file scripts/TestNuGetCli.cs
```

The check starts a local feed with isolated storage and SQLite under `artifacts/nuget-cli/`. It verifies authenticated push, NuGet package discovery, unlisting via `dotnet nuget delete`, transitive restore from a fresh cache, and search visibility after relisting.
