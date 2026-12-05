# Publishing to Dpax

Set `Publishing__ApiKey` in the server's environment to a randomly generated secret and restart Dpax. When the setting is empty or absent, the feed serves read requests and rejects package writes.

Use the same secret with `dotnet nuget push --api-key`, or supply it through the NuGet client's `NUGET_API_KEY` environment variable. Use HTTPS for a deployed feed and keep the key in your deployment or CI secret store.

The same key authorizes `DELETE /v3/package/{id}/{version}` to unlist and `POST /v3/package/{id}/{version}` to relist. Unlisted packages remain downloadable by exact version.

To upload a portable symbol archive, generate a `.snupkg` next to the `.nupkg` and set `NUGET_SYMBOL_API_KEY` to the same publishing key before running `dotnet nuget push`. Dpax accepts symbols for versions already on the feed. Symbol archives can be retrieved from `/v3/flatcontainer/{id}/{version}/{id}.{version}.snupkg` using the lowercase ID and normalized version.

To run the CLI integration check with the repository's .NET SDK, run the following from the repository root.

```powershell
dotnet build src/Dpax -c Release
dotnet run --file scripts/TestNuGetCli.cs
```

The check starts a local feed with isolated storage and SQLite under `artifacts/nuget-cli/`. It verifies authenticated push, NuGet package discovery, unlisting via `dotnet nuget delete`, transitive restore from a fresh cache, and search visibility after relisting. The restore also verifies that NuGet Audit reports a sample advisory served by the local feed.
