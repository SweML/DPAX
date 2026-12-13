using Dpax.Persistence;
using Dpax.Persistence.Entities;

namespace Dpax.Search.LoadTests;

internal static class SearchDataset
{
    public static async Task SeedAsync(
        DpaxDbContext database,
        int packageCount
    )
    {
        string[] versions =
        [
            "1.0.0",
            "1.9.0",
            "1.10.0",
            "2.0.0-beta.1",
            "3.0.0",
        ];
        for (int index = 0; index < packageCount; index++)
        {
            string id =
                $"Bench.{(index % 10 == 0 ? "Logging" : "Package")}.{index:D6}";
            database.Packages.Add(
                new Package
                {
                    NormalizedId = id.ToLowerInvariant(),
                    DisplayId = id,
                    Versions = versions
                        .Select(
                            (version, versionIndex) =>
                                new PackageVersion
                                {
                                    Version = version,
                                    NormalizedVersion = version,
                                    IsPrerelease = versionIndex == 3,
                                    IsListed = versionIndex != 4,
                                    Authors =
                                        "Example Team, Example Contributor",
                                    Description =
                                        $"A reproducible load-test package for {id}. "
                                        + new string('x', 256),
                                    Title = id,
                                    Tags = "benchmark testing search",
                                    ProjectUrl =
                                        "https://example.com/packages",
                                    PublishedAtUtc = new DateTimeOffset(
                                        2026,
                                        1,
                                        1,
                                        0,
                                        0,
                                        0,
                                        TimeSpan.Zero
                                    ),
                                    PackageSizeBytes = 100_000,
                                    DownloadCount =
                                        index * 10L + versionIndex,
                                }
                        )
                        .ToList(),
                }
            );

            if ((index + 1) % 500 == 0 || index + 1 == packageCount)
            {
                await database.SaveChangesAsync();
                database.ChangeTracker.Clear();
            }
        }
    }
}
