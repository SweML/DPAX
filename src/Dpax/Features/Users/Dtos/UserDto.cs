namespace Dpax.Features.Users.Dtos;

public sealed record UserDto(
    string Id,
    string? UserName,
    string? Email,
    string[] Roles,
    bool IsDisabled,
    DateTimeOffset? CreatedAtUtc,
    DateTimeOffset? LastLoginAtUtc
);
