using System.Text.Json.Serialization;

namespace Dpax.Dtos;

public sealed record RegistrationDependencyGroupDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TargetFramework,
    IReadOnlyList<RegistrationDependencyDto> Dependencies
);

public sealed record RegistrationDependencyDto(
    string Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Range
);
