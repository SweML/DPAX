namespace Dpax.Features.Users.Dtos;

public sealed record UpdateUserRequest(bool? IsAdmin, bool? IsDisabled);
