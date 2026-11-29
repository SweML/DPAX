namespace Dpax.Results;

public sealed record Success<T>(T Value);

public sealed record Failure<TError>(TError Error);

public union Result<T, TError>(Success<T>, Failure<TError>);
