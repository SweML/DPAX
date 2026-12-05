namespace Dpax.Services;

public class FileSystemStorageService(ILogger<FileSystemStorageService> logger, string rootPath)
    : IStorageService
{
    private readonly string _rootPath = Path.GetFullPath(rootPath);

    public Task DeleteObjectAsync(string objectPath, CancellationToken cancellationToken = default)
    {
        string path = ResolvePath(objectPath);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
            // Deleting a missing object is successful even when its parent is absent.
        }
        return Task.CompletedTask;
    }

    public Task<Stream?> GetObjectAsync(
        string objectPath,
        CancellationToken cancellationToken = default
    )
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
                    Share = FileShare.Read | FileShare.Delete,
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

    public Task ReplaceObjectAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken = default
    )
    {
        string oldPath = ResolvePath(sourcePath);
        string newPath = ResolvePath(destinationPath);
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
        File.Move(oldPath, newPath, overwrite: true);
        return Task.CompletedTask;
    }

    public Task RenameObjectAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken = default
    )
    {
        string oldPath = ResolvePath(sourcePath);
        string newPath = ResolvePath(destinationPath);

        cancellationToken.ThrowIfCancellationRequested();

        Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);

        try
        {
            // File.Move's Unix existence check and rename can race and overwrite another writer.
            // Creating a hard link claims the destination atomically without replacing it.
            File.CreateHardLink(newPath, oldPath);
        }
        catch (IOException ex) when (IsAlreadyExistsError(ex))
        {
            throw new ObjectAlreadyExistsException(destinationPath, ex);
        }

        File.Delete(oldPath);

        return Task.CompletedTask;
    }

    private static bool IsAlreadyExistsError(IOException exception)
    {
        // Use the actual OS error, rather than treating every failed move as a conflict.
        return OperatingSystem.IsWindows()
            ? (exception.HResult & 0xFFFF) is 80 or 183 // ERROR_FILE_EXISTS / ERROR_ALREADY_EXISTS
            : exception.HResult == 17; // EEXIST on Unix
    }

    public async Task StoreObjectAsync(
        string objectPath,
        Stream stream,
        CancellationToken cancellationToken = default
    )
    {
        string path = ResolvePath(objectPath);
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The source stream must be readable.", nameof(stream));
        }
        cancellationToken.ThrowIfCancellationRequested();

        if (File.Exists(path))
        {
            throw new ObjectAlreadyExistsException(objectPath);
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

            // Publish the completed file without overwriting a competing writer.
            try
            {
                File.CreateHardLink(path, temporaryPath);
            }
            catch (IOException ex) when (IsAlreadyExistsError(ex))
            {
                throw new ObjectAlreadyExistsException(objectPath, ex);
            }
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

        string fullPath = Path.GetFullPath(filePath, _rootPath);

        string relativePath = Path.GetRelativePath(_rootPath, fullPath);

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
