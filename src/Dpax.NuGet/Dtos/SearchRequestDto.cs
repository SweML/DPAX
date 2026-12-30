namespace Dpax.NuGet.Dtos;

public sealed record SearchRequestDto(
    string? Q = null,
    int Skip = 0,
    int Take = 20,
    bool Prerelease = false,
    string? SemVerLevel = null,
    string? PackageType = null
);
