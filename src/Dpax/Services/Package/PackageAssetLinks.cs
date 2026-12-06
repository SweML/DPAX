namespace Dpax.Services.Package;

public sealed record PackageAssetLinks(string? Icon, string? License, string? LicenseExpression)
{
    private static ReadOnlySpan<byte> PngMagic => [137, 80, 78, 71, 13, 10, 26, 10];
    private static ReadOnlySpan<byte> JpegMagic => [255, 216, 255];

    internal static string? Resolve(string? link, string? contentBaseUrl, string id, string version)
    {
        if (link is not ("icon" or "license"))
            return link;

        return contentBaseUrl is null ? null : $"{contentBaseUrl}{id}/{version}/{link}";
    }

    internal static string? IconContentType(ReadOnlySpan<byte> prefix)
    {
        if (prefix.StartsWith(PngMagic))
            return "image/png";
        if (prefix.StartsWith(JpegMagic))
            return "image/jpeg";
        return null;
    }
}
