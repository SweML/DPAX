using Dpax.NuGet.Contracts;
using Dpax.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Dpax.NuGet.Tests;

public sealed class NuGetUploadTests
{
    private static CancellationToken Ct =>
        TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackageBody_ReadFailurePreservesCause(bool asyncRead)
    {
        var failure = new IOException("Request body disconnected.");
        using var source = new FailingReadStream(failure);
        using var body = new PackageUploadStream(source);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            ReadAsync(body, asyncRead)
        );

        Assert.Same(failure, error.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackageBody_ServerBodyLimitPreserves413(bool asyncRead)
    {
        var failure = new BadHttpRequestException(
            "Request body too large.",
            StatusCodes.Status413PayloadTooLarge
        );
        using var source = new FailingReadStream(failure);
        using var body = new PackageUploadStream(source);

        var error = await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            ReadAsync(body, asyncRead)
        );

        Assert.Same(failure, error);
    }

    [Theory]
    [InlineData(false, StatusCodes.Status400BadRequest)]
    [InlineData(true, StatusCodes.Status413PayloadTooLarge)]
    public async Task Publish_BodyFailureBeforeFirstSectionReturnsClientError(
        bool exceedsServerLimit,
        int expectedStatus
    )
    {
        var failure = exceedsServerLimit
            ? new BadHttpRequestException(
                "Request body too large.",
                StatusCodes.Status413PayloadTooLarge
            )
            : new IOException("Request body disconnected.");
        using var source = new FailingReadStream(failure);
        var request = new DefaultHttpContext().Request;
        request.ContentType = "multipart/form-data; boundary=example";
        request.Body = source;

        var response = await NuGetHandlers.PublishPackage(
            request,
            new UnexpectedPublishing(),
            Options.Create(new PackageOptions()),
            Ct
        );

        Assert.Equal(
            expectedStatus,
            Assert.IsAssignableFrom<IStatusCodeHttpResult>(response).StatusCode
        );
    }

    private static async Task ReadAsync(Stream body, bool asyncRead)
    {
        byte[] buffer = new byte[8];
        if (asyncRead)
            await body.ReadExactlyAsync(buffer, Ct);
        else
            body.ReadExactly(buffer, 0, buffer.Length);
    }

    private sealed class FailingReadStream(IOException failure) : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            throw failure;

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromException<int>(failure);
    }

    private sealed class UnexpectedPublishing : IPackagePublishing
    {
        public Task<Result<PackageIdentity, PublishError>> UploadPackageAsync(
            Stream packageStream,
            CancellationToken ct
        ) =>
            throw new InvalidOperationException(
                "The upload must be rejected before publishing."
            );

        public Task<bool> SetListingAsync(
            PackageIdentity identity,
            bool listed,
            CancellationToken ct
        ) =>
            throw new InvalidOperationException(
                "The upload must not change listing status."
            );
    }
}
