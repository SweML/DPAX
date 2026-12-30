namespace Dpax.NuGet.IO;

public sealed class ReadLimitExceededException(long maximumBytes)
    : Exception($"Content exceeds the limit of {maximumBytes} bytes.");
