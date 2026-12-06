using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Dpax.Dtos;
using Dpax.IO;
using Dpax.Results;
using NuGet.Versioning;

namespace Dpax.Services.Package;

public static class PackageReader
{
    private const int MaxEmbeddedFileBytes = 1024 * 1024;

    private static XDocument ReadManifest(ZipArchive archive, long maximumManifestBytes)
    {
        using var manifestStream = FindManifest(archive, maximumManifestBytes).Open();
        using var limitedManifest = new LimitedReadStream(manifestStream, maximumManifestBytes);
        using var xmlReader = XmlReader.Create(
            limitedManifest,
            new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = maximumManifestBytes,
            }
        );

        return XDocument.Load(xmlReader);
    }

    internal static async Task<byte[]> ReadManifestBytesAsync(
        Stream packageStream,
        long maximumManifestBytes,
        CancellationToken ct
    )
    {
        using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);
        using var manifestStream = FindManifest(archive, maximumManifestBytes).Open();
        using var limitedManifest = new LimitedReadStream(manifestStream, maximumManifestBytes);
        using var result = new MemoryStream();
        await limitedManifest.CopyToAsync(result, ct);
        return result.ToArray();
    }

    private static ZipArchiveEntry FindManifest(ZipArchive archive, long maximumManifestBytes)
    {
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
            throw new InvalidDataException(
                $"Manifest exceeds the limit of {maximumManifestBytes} bytes."
            );

        return manifests[0];
    }

    public static Result<PackageMetadata, InvalidPackage> ReadMetadata(
        Stream packageStream,
        long maximumManifestBytes,
        bool symbols = false
    )
    {
        try
        {
            using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);
            var metadata = ReadRequiredMetadata(archive, maximumManifestBytes);
            if (symbols)
                ValidateSymbolArchive(archive);
            var id = metadata.Element(metadata.Name.Namespace + "id")!.Value.Trim();
            var version = metadata.Element(metadata.Name.Namespace + "version")!.Value.Trim();

            return PackageIdentityValidator.Validate(id, version) switch
            {
                Success<PackageIdentity> success => new Success<PackageMetadata>(
                    new PackageMetadata(
                        success.Value,
                        version,
                        Value("authors") ?? string.Empty,
                        Value("description") ?? string.Empty,
                        Value("title"),
                        Value("tags"),
                        Value("projectUrl"),
                        ReadPackageTypes(metadata),
                        RequiresSemVer2(metadata, version),
                        ReadAssetLinks(archive, metadata)
                    )
                ),
                Failure<InvalidPackage> failure => new Failure<InvalidPackage>(failure.Error),
            };

            string? Value(string name) =>
                metadata.Element(metadata.Name.Namespace + name)?.Value.Trim();
        }
        catch (Exception ex)
            when (ex is InvalidDataException or XmlException or ReadLimitExceededException)
        {
            return new Failure<InvalidPackage>(new InvalidPackage(ex.Message));
        }
    }

    private static bool RequiresSemVer2(XElement metadata, string version)
    {
        var ns = metadata.Name.Namespace;
        return NuGetVersion.Parse(version).IsSemVer2
            || metadata
                .Elements(ns + "dependencies")
                .Descendants(ns + "dependency")
                .Any(dependency => RequiresSemVer2((string?)dependency.Attribute("version")));
    }

    internal static bool RequiresSemVer2(string? range) =>
        !string.IsNullOrWhiteSpace(range)
        && VersionRange.TryParse(range, out var parsed)
        && (parsed.MinVersion?.IsSemVer2 == true || parsed.MaxVersion?.IsSemVer2 == true);

    private static void ValidateSymbolArchive(ZipArchive archive)
    {
        bool foundSymbols = false;
        Span<byte> header = stackalloc byte[4];
        foreach (var entry in archive.Entries)
        {
            if (entry.Name.Length == 0)
                continue;

            switch (Path.GetExtension(entry.Name).ToLowerInvariant())
            {
                case ".pdb":
                    using (var pdb = entry.Open())
                    {
                        if (
                            pdb.ReadAtLeast(header, header.Length, throwOnEndOfStream: false)
                                != header.Length
                            || !header.SequenceEqual("BSJB"u8)
                        )
                            throw new InvalidDataException(
                                "Symbol packages must contain portable PDBs."
                            );
                    }
                    foundSymbols = true;
                    break;
                case ".nuspec" or ".xml" or ".psmdcp" or ".rels" or ".p7s":
                    break;
                default:
                    throw new InvalidDataException(
                        "The symbol package contains an unsupported file type."
                    );
            }
        }

        if (!foundSymbols)
            throw new InvalidDataException("The symbol package contains no PDBs.");
    }

    private static string[] ReadPackageTypes(XElement metadata)
    {
        var ns = metadata.Name.Namespace;
        var names = metadata
            .Elements(ns + "packageTypes")
            .Elements(ns + "packageType")
            .Select(type => ((string?)type.Attribute("name"))?.Trim() ?? string.Empty)
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return names.Length == 0 ? ["Dependency"] : names;
    }

    internal static IReadOnlyList<RegistrationDependencyGroupDto> ReadDependencyGroups(
        Stream packageStream,
        long maximumManifestBytes
    )
    {
        using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);
        var metadata = ReadRequiredMetadata(archive, maximumManifestBytes);
        var ns = metadata.Name.Namespace;
        var dependencies = metadata.Element(ns + "dependencies");
        if (dependencies is null)
            return [];

        var groups = new List<RegistrationDependencyGroupDto>();
        var ungrouped = ReadDependencies(dependencies);
        if (ungrouped.Length > 0)
            groups.Add(new RegistrationDependencyGroupDto(null, ungrouped));

        foreach (var group in dependencies.Elements(ns + "group"))
        {
            string? framework = ((string?)group.Attribute("targetFramework"))?.Trim();
            groups.Add(
                new RegistrationDependencyGroupDto(
                    string.IsNullOrEmpty(framework) ? null : framework,
                    ReadDependencies(group)
                )
            );
        }

        return groups;

        RegistrationDependencyDto[] ReadDependencies(XElement parent)
        {
            var result = new List<RegistrationDependencyDto>();
            foreach (var dependency in parent.Elements(ns + "dependency"))
            {
                string? id = ((string?)dependency.Attribute("id"))?.Trim();
                if (string.IsNullOrEmpty(id))
                    continue;

                string? version = ((string?)dependency.Attribute("version"))?.Trim();
                if (string.IsNullOrEmpty(version))
                    result.Add(new RegistrationDependencyDto(id, null));
                else if (VersionRange.TryParse(version, out var range))
                    result.Add(new RegistrationDependencyDto(id, range.ToNormalizedString()));
            }

            return result.ToArray();
        }
    }

    internal static async Task<byte[]?> ReadEmbeddedFileAsync(
        Stream packageStream,
        long maximumManifestBytes,
        string elementName,
        CancellationToken ct
    )
    {
        using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);
        var metadata = ReadRequiredMetadata(archive, maximumManifestBytes);
        var element = metadata.Element(metadata.Name.Namespace + elementName);
        if (elementName == "license" && (string?)element?.Attribute("type") != "file")
            return null;

        var entry = FindEmbeddedFile(archive, element?.Value);
        if (entry is null)
            return null;

        using var stream = entry.Open();
        using var limitedFile = new LimitedReadStream(stream, MaxEmbeddedFileBytes);
        using var result = new MemoryStream();
        try
        {
            await limitedFile.CopyToAsync(result, ct);
            return result.ToArray();
        }
        catch (ReadLimitExceededException)
        {
            return null;
        }
    }

    private static PackageAssetLinks ReadAssetLinks(ZipArchive archive, XElement metadata)
    {
        var ns = metadata.Name.Namespace;
        string? icon = WebUrl(metadata.Element(ns + "iconUrl"));
        var embeddedIcon = FindEmbeddedFile(archive, metadata.Element(ns + "icon")?.Value);
        if (embeddedIcon is not null)
        {
            using var stream = embeddedIcon.Open();
            Span<byte> header = stackalloc byte[8];
            int count = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (PackageAssetLinks.IconContentType(header[..count]) is not null)
                icon = "icon";
        }

        string? license = WebUrl(metadata.Element(ns + "licenseUrl"));
        string? expression = null;
        var element = metadata.Element(ns + "license");
        switch ((string?)element?.Attribute("type"))
        {
            case "file" when FindEmbeddedFile(archive, element.Value) is not null:
                license = "license";
                break;
            case "expression" when !string.IsNullOrWhiteSpace(element.Value):
                expression = element.Value.Trim();
                license = "https://licenses.nuget.org/" + Uri.EscapeDataString(expression);
                break;
        }

        return new PackageAssetLinks(icon, license, expression);

        static string? WebUrl(XElement? element)
        {
            string? value = element?.Value.Trim();
            return
                Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https"
                ? value
                : null;
        }
    }

    private static ZipArchiveEntry? FindEmbeddedFile(ZipArchive archive, string? value)
    {
        string? path = value?.Trim().Replace('\\', '/');
        if (string.IsNullOrEmpty(path))
            return null;

        var segments = path.Split('/');
        if (segments.Any(segment => segment is "" or "." or ".."))
            return null;

        string escaped = string.Join('/', segments.Select(Uri.EscapeDataString));
        var entry = archive.GetEntry(path) ?? archive.GetEntry(escaped);
        return entry is not null && entry.Length <= MaxEmbeddedFileBytes ? entry : null;
    }

    private static XElement ReadRequiredMetadata(ZipArchive archive, long maximumManifestBytes)
    {
        var manifest = ReadManifest(archive, maximumManifestBytes);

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
            throw new InvalidDataException(
                "Manifest must contain exactly one package ID and version."
            );

        var id = ids[0].Value.Trim();
        var version = versions[0].Value.Trim();

        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidDataException("Manifest is missing a package ID.");

        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidDataException("Manifest is missing a package version.");

        return metadata;
    }
}
