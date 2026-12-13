using System.Security.Cryptography;
using System.Text;
using Dpax.Configuration;
using Microsoft.Extensions.Options;

namespace Dpax.Services.Package;

public sealed class PackageWriteAuthorizer(
    IOptions<PublishingOptions> options
)
{
    private readonly byte[]? _keyHash = HashKey(options.Value.ApiKey);

    public bool IsAllowed(string? key) =>
        _keyHash is not null
        && HashKey(key) is { } candidate
        && CryptographicOperations.FixedTimeEquals(_keyHash, candidate);

    private static byte[]? HashKey(string? key) =>
        string.IsNullOrWhiteSpace(key)
            ? null
            : SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
