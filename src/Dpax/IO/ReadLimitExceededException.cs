namespace Dpax.IO;

internal sealed class ReadLimitExceededException(long maximumBytes)
    : Exception($"Content exceeds the limit of {maximumBytes} bytes.");
