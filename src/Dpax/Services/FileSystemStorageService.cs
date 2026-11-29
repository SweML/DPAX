namespace Dpax.Services;

public class FileSystemStorageService(
    ILogger<FileSystemStorageService> logger,
    string? rootPath = null
) : IStorageService
{
    private readonly string _anchoredPath = Path.GetFullPath(rootPath ?? AppContext.BaseDirectory);

    public Task DeleteObject(string objectPath)
    {
        File.Delete(ResolvePath(objectPath));
        return Task.CompletedTask;
    }

    public Task<Stream?> GetObject(string objectPath, CancellationToken cancellationToken = default)
    {
        string path = ResolvePath(objectPath);
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogDebug("Trying to fetch object at {Path}", path);

        try
        {
            Stream stream = new FileStream(
                path,
                new FileStreamOptions
                {
                    Mode = FileMode.Open,
                    Access = FileAccess.Read,
                    Share = FileShare.Read,
                    Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                }
            );
            return Task.FromResult<Stream?>(stream);
        }
        catch (FileNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
        catch (DirectoryNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    public Task RenameObject(string oldName, string newName, CancellationToken ct = default)
    {
        string oldPath = ResolvePath(oldName);
        string newPath = ResolvePath(newName);

        ct.ThrowIfCancellationRequested();

        Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);

        try
        {
            File.Move(oldPath, newPath, overwrite: false);
        }
        catch (IOException ex) when (IsAlreadyExistsError(ex))
        {
            throw new ObjectAlreadyExistsException(newName, ex);
        }

        return Task.CompletedTask;
    }

    private static bool IsAlreadyExistsError(IOException exception)
    {
        // Use the actual OS error, rather than treating every failed move as a conflict.
        return OperatingSystem.IsWindows()
            ? (exception.HResult & 0xFFFF) is 80 or 183 // ERROR_FILE_EXISTS / ERROR_ALREADY_EXISTS
            : exception.HResult == 17; // EEXIST on Unix
    }

    public async Task StoreObject(
        string filePath,
        Stream stream,
        CancellationToken cancellationToken = default
    )
    {
        string path = ResolvePath(filePath);
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The source stream must be readable.", nameof(stream));
        }
        cancellationToken.ThrowIfCancellationRequested();

        if (File.Exists(path))
        {
            throw new IOException("An object already exists at the specified path.");
        }

        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, $".dpax-{Guid.NewGuid():N}.tmp");
        bool temporaryFileCreated = false;
        try
        {
            await using (
                var file = new FileStream(
                    temporaryPath,
                    new FileStreamOptions
                    {
                        Mode = FileMode.CreateNew,
                        Access = FileAccess.Write,
                        Share = FileShare.None,
                        Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                    }
                )
            )
            {
                temporaryFileCreated = true;
                await stream.CopyToAsync(file, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Reserves the path by creating a link.
            File.CreateHardLink(path, temporaryPath);
        }
        finally
        {
            if (temporaryFileCreated)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(
                        ex,
                        "Failed to remove temporary upload at {Path}",
                        temporaryPath
                    );
                }
            }
        }
    }

    private string ResolvePath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (Path.IsPathRooted(filePath))
        {
            throw new ArgumentException("Object path must be relative.", nameof(filePath));
        }

        string fullPath = Path.GetFullPath(filePath, _anchoredPath);

        string relativePath = Path.GetRelativePath(_anchoredPath, fullPath);

        if (
            relativePath == "."
            || relativePath == ".."
            || relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || Path.IsPathRooted(relativePath)
        )
        {
            throw new ArgumentException(
                "Object path is outside the storage directory.",
                nameof(filePath)
            );
        }

        return fullPath;
    }
}
