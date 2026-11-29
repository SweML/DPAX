namespace Dpax.Services.Package;

public sealed record InvalidPackage(string Message);

public sealed record PackageAlreadyExists(string Id, string Version);

public union PublishError(InvalidPackage, PackageAlreadyExists);
