namespace Dpax.Services;

public sealed class ObjectAlreadyExistsException(string objectPath, Exception innerException)
    : IOException($"An object already exists at '{objectPath}'.", innerException);
