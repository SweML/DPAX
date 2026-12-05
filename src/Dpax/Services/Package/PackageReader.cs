using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Dpax.IO;
using Dpax.Results;

namespace Dpax.Services.Package;

public static class PackageReader
{
    private static XDocument ReadManifest(Stream packageStream, long maximumManifestBytes)
    {
        using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);

        var manifests = archive
            .Entries.Where(entry =>
                !entry.FullName.Contains('/')
                && !entry.FullName.Contains('\\')
                && entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)
            )
            .ToArray();

        if (manifests.Length != 1)
        {
            throw new InvalidDataException("Package must contain exactly one root .nuspec file.");
        }

        if (manifests[0].Length > maximumManifestBytes)
            throw new InvalidDataException($"Manifest exceeds the limit of {maximumManifestBytes} bytes.");

        using var manifestStream = manifests[0].Open();
        using var limitedManifest = new LimitedReadStream(manifestStream, maximumManifestBytes);
        using var xmlReader = XmlReader.Create(limitedManifest, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = maximumManifestBytes,
        });

        return XDocument.Load(xmlReader);
    }

    public static Result<PackageIdentity, InvalidPackage> ReadIdentity(
        Stream packageStream, long maximumManifestBytes)
    {
        try
        {
            var (id, version) = ReadRequiredIdentity(packageStream, maximumManifestBytes);
            return PackageIdentityValidator.Validate(id, version);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or ReadLimitExceededException)
        {
            return new Failure<InvalidPackage>(new InvalidPackage(ex.Message));
        }
    }

    private static (string Id, string Version) ReadRequiredIdentity(Stream packageStream, long maximumManifestBytes)
    {
        var manifest = ReadManifest(packageStream, maximumManifestBytes);

        var root = manifest.Root ?? throw new InvalidDataException("Manifest is empty.");

        if (root.Name.LocalName != "package")
            throw new InvalidDataException("Expected a package root element.");

        var ns = root.Name.Namespace;

        var metadataElements = root.Elements(ns + "metadata").Take(2).ToArray();
        if (metadataElements.Length != 1)
            throw new InvalidDataException("Manifest must contain exactly one metadata element.");

        var metadata = metadataElements[0];
        var ids = metadata.Elements(ns + "id").Take(2).ToArray();
        var versions = metadata.Elements(ns + "version").Take(2).ToArray();
        if (ids.Length != 1 || versions.Length != 1)
            throw new InvalidDataException("Manifest must contain exactly one package ID and version.");

        var id = ids[0].Value.Trim();
        var version = versions[0].Value.Trim();

        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidDataException("Manifest is missing a package ID.");

        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidDataException("Manifest is missing a package version.");

        return (id, version);
    }
}
