using Dpax.NuGet.IO;

namespace Dpax.NuGet.Tests;

public sealed class LimitedReadStreamTests
{
    [Fact]
    public void Read_ExactLimitAllowsEndOfStream()
    {
        using var source = new MemoryStream([1, 2, 3]);
        using var limited = new LimitedReadStream(source, 3);
        byte[] buffer = new byte[8];

        Assert.Equal(3, limited.Read(buffer));
        Assert.Equal([1, 2, 3], buffer[..3]);
        Assert.Equal(0, limited.Read(buffer));
    }

    [Fact]
    public async Task ReadAsync_EnforcesLimitAcrossReadsAndLeavesSourceOpen()
    {
        using var source = new MemoryStream([1, 2, 3, 4, 5]);
        var ct = TestContext.Current.CancellationToken;
        byte[] buffer = new byte[8];
        await using (var limited = new LimitedReadStream(source, 3))
        {
            Assert.Equal(2, await limited.ReadAsync(buffer.AsMemory(0, 2), ct));
            await Assert.ThrowsAsync<ReadLimitExceededException>(() =>
                limited.ReadAsync(buffer, ct).AsTask()
            );
        }

        Assert.Equal(4, source.Position);
        Assert.Equal(5, source.ReadByte());
    }
}
