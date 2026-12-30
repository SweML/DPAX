namespace Dpax.Dtos;

public sealed record UserDto(
    string Id,
    string? UserName,
    string? Email,
    string[] Roles,
    bool IsDisabled,
    DateTimeOffset? CreatedAtUtc,
    DateTimeOffset? LastLoginAtUtc
);

public sealed record UpdateUserRequest(bool? IsAdmin, bool? IsDisabled);

public sealed record ResetUserPasswordRequest(string Password);
