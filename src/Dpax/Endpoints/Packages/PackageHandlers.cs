using Dpax.Dtos.PackageRegistry;
using Dpax.Features.Packages;
using Dpax.Persistence;
using Dpax.Persistence.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NuGet.Versioning;

namespace Dpax.Endpoints.Packages;

public static class PackageHandlers
{
    private const string NuGetVersionCollation = "NUGET_VERSION";

    internal static Task<List<PackageDto>> GetPackagesAsync(
        HttpContext context,
        DpaxDbContext dbContext
    )
    {
        RegisterVersionCollation(dbContext);

        return ProjectPackages(
                dbContext.Packages.OrderBy(package => package.NormalizedId)
            )
            .ToListAsync(context.RequestAborted);
    }

    internal static async Task<
        Results<Ok<PackageDetailsDto>, NotFound>
    > GetPackageAsync(
        Guid packageId,
        DpaxDbContext dbContext,
        CancellationToken ct
    )
    {
        RegisterVersionCollation(dbContext);

        var package = await dbContext
            .Packages.Where(package => package.Id == packageId)
            .Select(package => new PackageDetailsDto(
                package.Id,
                package.DisplayId,
                package
                    .Versions.AsQueryable()
                    .Where(version => version.IsListed)
                    .OrderByDescending(version =>
                        EF.Functions.Collate(
                            version.NormalizedVersion,
                            NuGetVersionCollation
                        )
                    )
                    .Select(PackageVersionMappings.LatestListedDetails)
                    .FirstOrDefault()
            ))
            .SingleOrDefaultAsync(ct);

        return package is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(package);
    }

    internal static async Task<
        Results<Ok<List<PackageVersionDto>>, NotFound>
    > GetVersionsAsync(
        Guid packageId,
        HttpContext context,
        DpaxDbContext dbContext
    )
    {
        RegisterVersionCollation(dbContext);

        var versions = await dbContext
            .Packages.Where(package => package.Id == packageId)
            .Select(package =>
                package
                    .Versions.AsQueryable()
                    .OrderByDescending(version =>
                        EF.Functions.Collate(
                            version.NormalizedVersion,
                            NuGetVersionCollation
                        )
                    )
                    .Select(PackageVersionMappings.Summary)
                    .ToList()
            )
            .SingleOrDefaultAsync(context.RequestAborted);

        return versions is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(versions);
    }

    internal static async Task<
        Results<Ok<PackageVersionDetailsDto>, NotFound>
    > GetVersionAsync(
        Guid packageId,
        Guid versionId,
        DpaxDbContext dbContext,
        CancellationToken ct
    )
    {
        var version = await dbContext
            .PackageVersions.Where(version =>
                version.PackageId == packageId && version.Id == versionId
            )
            .Select(PackageVersionMappings.Details)
            .SingleOrDefaultAsync(ct);

        return version is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(version);
    }

    private static IQueryable<PackageDto> ProjectPackages(
        IQueryable<Package> packages
    ) =>
        packages.Select(package => new PackageDto
        {
            Id = package.Id,
            Name = package.DisplayId,
            Version = package
                .Versions.AsQueryable()
                .Where(version => version.IsListed)
                .OrderByDescending(version =>
                    EF.Functions.Collate(
                        version.NormalizedVersion,
                        NuGetVersionCollation
                    )
                )
                .Select(PackageVersionMappings.LatestListed)
                .FirstOrDefault(),
        });

    private static void RegisterVersionCollation(DpaxDbContext dbContext)
    {
        var connection = (SqliteConnection)dbContext.Database.GetDbConnection();
        connection.CreateCollation(
            NuGetVersionCollation,
            static (left, right) =>
                VersionComparer.VersionRelease.Compare(
                    NuGetVersion.Parse(left),
                    NuGetVersion.Parse(right)
                )
        );
    }

    internal static async Task<
        Results<NoContent, NotFound>
    > SetVersionListingAsync(
        Guid packageId,
        Guid versionId,
        UpdatePackageVersionListingDto request,
        PackageService packageService,
        CancellationToken ct
    )
    {
        var updated = await packageService.SetListingAsync(
            packageId,
            versionId,
            request.IsListed,
            ct
        );
        return updated ? TypedResults.NoContent() : TypedResults.NotFound();
    }
}
