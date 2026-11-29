namespace Dpax.Services;

public interface IStorageService
{
    /// <summary>
    /// Stores a new object from the stream's current position, leaving the supplied stream open.
    /// An existing object is never overwritten.
    /// </summary>
    Task StoreObject(string filePath, Stream stream, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renames an object without overwriting an existing destination.
    /// </summary>
    /// <exception cref="ObjectAlreadyExistsException">The destination already exists.</exception>
    Task RenameObject(string oldName, string newName, CancellationToken ct);

    Task DeleteObject(string objectPath);

    /// <summary>
    /// Opens an object for reading, or returns null if it does not exist.
    /// The caller owns and must dispose the returned stream.
    /// </summary>
    Task<Stream?> GetObject(string objectPath, CancellationToken cancellationToken = default);
}
