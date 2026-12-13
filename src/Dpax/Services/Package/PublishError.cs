namespace Dpax.Services.Package;

public sealed record InvalidPackage(string Message);

public sealed record PackageAlreadyExists(string Id, string Version);

public sealed record PackageTooLarge(long MaximumBytes);

public sealed record PackageNotFound(string Id, string Version);

public union PublishError(InvalidPackage, PackageAlreadyExists, PackageTooLarge, PackageNotFound);
