namespace Dpax.NuGet.Dtos;

public sealed record RegistrationIndexDto(
    int Count,
    IReadOnlyList<RegistrationPageDto> Items
);
