using System;
using System.IO.Compression;
using System.Xml.Linq;

namespace Dpax.Services.Package;

public class PackageReader
{
    public static XDocument ReadManifest(Stream packageStream)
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

        using var manifestStream = manifests[0].Open();

        return XDocument.Load(manifestStream);
    }

    public static (string Id, string Version) ReadIdentity(Stream packageStream)
    {
        var manifest = ReadManifest(packageStream);

        var root = manifest.Root ?? throw new InvalidDataException("Manifest is empty.");

        if (root.Name.LocalName != "package")
            throw new InvalidDataException("Expected a package root element.");

        var ns = root.Name.Namespace;

        var metadata =
            root.Element(ns + "metadata")
            ?? throw new InvalidDataException("Manifest is missing metadata.");

        var id = metadata.Element(ns + "id")?.Value.Trim();
        var version = metadata.Element(ns + "version")?.Value.Trim();

        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidDataException("Manifest is missing a package ID.");

        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidDataException("Manifest is missing a package version.");

        return (id, version);
    }
}
