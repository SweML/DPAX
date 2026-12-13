namespace Dpax.Services;

public interface IStorageService
{
    /// <summary>
    /// Stores a new object from the stream's current position, leaving the supplied stream open.
    /// An existing object is never overwritten.
    /// </summary>
    /// <exception cref="ObjectAlreadyExistsException">The destination already exists.</exception>
    Task StoreObjectAsync(
        string objectPath,
        Stream stream,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Renames an object without overwriting an existing destination.
    /// </summary>
    /// <exception cref="ObjectAlreadyExistsException">The destination already exists.</exception>
    Task RenameObjectAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Moves a staged object into place, atomically replacing any prior destination.
    /// </summary>
    Task ReplaceObjectAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Deletes an object if it exists. Missing objects are ignored.
    /// </summary>
    Task DeleteObjectAsync(string objectPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens an object for reading, or returns null if it does not exist.
    /// The caller owns and must dispose the returned stream.
    /// </summary>
    Task<Stream?> GetObjectAsync(string objectPath, CancellationToken cancellationToken = default);
}
