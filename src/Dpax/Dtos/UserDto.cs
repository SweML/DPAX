namespace Dpax.Dtos;

public sealed record UserDto(
    string Id,
    string? UserName,
    string? Email,
    string[] Roles
);
