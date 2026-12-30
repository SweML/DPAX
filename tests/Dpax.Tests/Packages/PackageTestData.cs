using System.IO.Compression;

namespace Dpax.Tests.Packages;

internal static class PackageTestData
{
    internal static string Manifest(string id, string version) =>
        $"<package><metadata><id>{id}</id><version>{version}</version></metadata></package>";

    internal static MultipartFormDataContent CreateUpload(byte[] package)
    {
        var body = new MultipartFormDataContent();
        // NuGet ignores the part name and file name; the first section is the package.
        body.Add(
            new ByteArrayContent(package),
            "arbitrary-name",
            "arbitrary-file.nupkg"
        );
        return body;
    }

    internal static byte[] CreatePackage(string? manifest = null)
    {
        using var package = new MemoryStream();
        using (
            var archive = new ZipArchive(
                package,
                ZipArchiveMode.Create,
                leaveOpen: true
            )
        )
        {
            using var writer = new StreamWriter(
                archive.CreateEntry("Example.nuspec").Open()
            );
            writer.Write(
                manifest
                    ?? """
                    <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
                      <metadata>
                        <id>Example</id>
                        <version>1.0.0</version>
                        <authors>Dpax</authors>
                        <description>Test package.</description>
                      </metadata>
                    </package>
                    """
            );
        }
        return package.ToArray();
    }
}
