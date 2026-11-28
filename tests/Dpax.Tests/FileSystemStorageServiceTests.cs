using Dpax.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dpax.Tests;

public sealed class FileSystemStorageServiceTests : IDisposable
{
    // xUnit creates a new class instance for each test, keeping filesystem state isolated.
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory(
        "Dpax.Storage.Tests."
    );
    private readonly string _storageRoot;
    private readonly FileSystemStorageService _storage;

    public FileSystemStorageServiceTests()
    {
        // Keep a parent sandbox so escaped object paths stay inside test-owned storage.
        _storageRoot = Directory
            .CreateDirectory(Path.Combine(_directory.FullName, "storage"))
            .FullName;
        _storage = new FileSystemStorageService(
            NullLogger<FileSystemStorageService>.Instance,
            _storageRoot
        );
    }

    [Fact]
    public async Task GetObject_WhenObjectDoesNotExist_ReturnsNull()
    {
        await using var stream = await _storage.GetObject("missing.nupkg", TestContext.Current.CancellationToken);

        Assert.Null(stream);
    }

    [Fact]
    public async Task GetObject_WhenObjectExists_ReturnsItsContents()
    {
        const string objectPath = "package.nupkg";
        byte[] contents = [0, 1, 127, 128, 255];
        await File.WriteAllBytesAsync(
            Path.Combine(_storageRoot, objectPath),
            contents,
            TestContext.Current.CancellationToken
        );

        await using var stream = await _storage.GetObject(objectPath, TestContext.Current.CancellationToken);

        Assert.NotNull(stream);
        using var actual = new MemoryStream();
        await stream.CopyToAsync(actual, TestContext.Current.CancellationToken);
        Assert.Equal(contents, actual.ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1024)]
    public async Task StoreObject_WhenObjectDoesNotExist_WritesStreamContents(int length)
    {
        const string objectPath = "package.nupkg";
        byte[] contents = Enumerable
            .Range(0, length)
            .Select(index => (byte)(index % 256))
            .ToArray();
        using var stream = new MemoryStream(contents, writable: false);

        await _storage.StoreObject(objectPath, stream, TestContext.Current.CancellationToken);

        byte[] actual = await File.ReadAllBytesAsync(
            Path.Combine(_storageRoot, objectPath),
            TestContext.Current.CancellationToken
        );
        Assert.Equal(contents, actual);
    }

    [Fact]
    public async Task StoreObject_WhenObjectExists_ThrowsAndPreservesExistingContents()
    {
        const string objectPath = "package.nupkg";
        byte[] original = [0, 1, 127, 128, 255];
        string path = Path.Combine(_storageRoot, objectPath);
        await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
        using var stream = new MemoryStream(new byte[] { 10, 20, 30 }, writable: false);

        await Assert.ThrowsAsync<IOException>(() => _storage.StoreObject(objectPath, stream, TestContext.Current.CancellationToken));

        byte[] actual = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(original, actual);
        Assert.Equal(0L, stream.Position);
    }

    [Fact]
    public async Task StoreObject_WhenSourceFails_ReleasesDestinationFileHandle()
    {
        using var source = new InterruptedStream();
        await Assert.ThrowsAsync<IOException>(() => _storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken));

        // This must also work if the failed operation removed the destination entirely.
        using var exclusive = File.Open(
            Path.Combine(_storageRoot, "package.nupkg"),
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.None
        );
    }

    [Fact]
    public async Task StoreObject_WhenSourceFails_DoesNotLeaveAnIncompleteObject()
    {
        using var source = new InterruptedStream();
        await Assert.ThrowsAsync<IOException>(() => _storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken));

        Assert.False(File.Exists(Path.Combine(_storageRoot, "package.nupkg")));
        Assert.Empty(Directory.GetFiles(_storageRoot));
        await using var stored = await _storage.GetObject("package.nupkg", TestContext.Current.CancellationToken);
        Assert.Null(stored);
    }

    [Fact]
    public async Task StoreObject_AfterFailedAttempt_CanRetryTheSameObjectPath()
    {
        using var interrupted = new InterruptedStream();
        await Assert.ThrowsAsync<IOException>(() =>
            _storage.StoreObject("package.nupkg", interrupted, TestContext.Current.CancellationToken)
        );
        byte[] contents = [10, 20, 30, 40];
        using var retry = new MemoryStream(contents, writable: false);

        await _storage.StoreObject("package.nupkg", retry, TestContext.Current.CancellationToken);

        Assert.Equal(
            contents,
            await File.ReadAllBytesAsync(
                Path.Combine(_storageRoot, "package.nupkg"),
                TestContext.Current.CancellationToken
            )
        );
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(32)]
    public async Task StoreObject_WithConcurrentWriters_StoresExactlyOneCompleteObject(int writerCount)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        byte[][] contents = Enumerable
            .Range(1, writerCount)
            .Select(value => Enumerable.Repeat((byte)value, 1024).ToArray())
            .ToArray();
        var attempts = contents
            .Select(payload =>
                Task.Run(
                    async () =>
                    {
                        await start.Task.WaitAsync(
                            TimeSpan.FromSeconds(10),
                            TestContext.Current.CancellationToken
                        );
                        using var source = new MemoryStream(payload, writable: false);
                        var storage = new FileSystemStorageService(
                            NullLogger<FileSystemStorageService>.Instance,
                            _storageRoot
                        );
                        return await Record.ExceptionAsync(() =>
                            storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken)
                        );
                    },
                    TestContext.Current.CancellationToken
                )
            )
            .ToArray();

        start.SetResult();
        var errors = await Task.WhenAll(attempts);

        int winner = Assert.Single(
            Enumerable.Range(0, errors.Length),
            index => errors[index] is null
        );
        Assert.All(errors.Where(error => error is not null), error => Assert.IsType<IOException>(error));
        byte[] actual = await File.ReadAllBytesAsync(
            Path.Combine(_storageRoot, "package.nupkg"),
            TestContext.Current.CancellationToken
        );
        Assert.Equal(contents[winner], actual);
        Assert.Single(Directory.GetFiles(_storageRoot));
    }

    [Fact]
    public async Task StoreObject_WithPathOutsideRoot_RejectsItWithoutCreatingAFile()
    {
        string outsidePath = Path.Combine(_directory.FullName, "outside.nupkg");
        using var source = new MemoryStream(new byte[] { 1, 2, 3 }, writable: false);

        var error = await Record.ExceptionAsync(() =>
            _storage.StoreObject("../outside.nupkg", source, TestContext.Current.CancellationToken)
        );

        Assert.False(
            File.Exists(outsidePath),
            "An object must not be written outside the storage root."
        );
        Assert.IsType<ArgumentException>(error);
    }

    [Fact]
    public async Task GetObject_WithPathOutsideRoot_RejectsItWithoutReturningItsContents()
    {
        string outsidePath = Path.Combine(_directory.FullName, "outside.nupkg");
        await File.WriteAllBytesAsync(
            outsidePath,
            [1, 2, 3],
            TestContext.Current.CancellationToken
        );

        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await using var source = await _storage.GetObject("../outside.nupkg", TestContext.Current.CancellationToken);
        });
    }

    [Fact]
    public async Task StoreObject_WithNestedObjectPath_CreatesParentsAndStoresContents()
    {
        const string objectPath = "packages/example/1.0.0/example.nupkg";
        byte[] contents = [1, 2, 3];
        using var source = new MemoryStream(contents, writable: false);

        await _storage.StoreObject(objectPath, source, TestContext.Current.CancellationToken);

        Assert.Equal(
            contents,
            await File.ReadAllBytesAsync(
                Path.Combine(_storageRoot, objectPath),
                TestContext.Current.CancellationToken
            )
        );
    }

    [Fact]
    public async Task StoreObject_AfterSuccess_LeavesTheCallersStreamOpen()
    {
        using var source = new MemoryStream(new byte[] { 1, 2, 3 }, writable: false);

        await _storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken);

        Assert.True(source.CanRead);
        source.Position = 0;
        Assert.Equal(1, source.ReadByte());
    }

    [Fact]
    public async Task StoreObject_AfterFailure_LeavesTheCallersStreamOpen()
    {
        using var source = new InterruptedStream();

        await Assert.ThrowsAsync<IOException>(() => _storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken));

        Assert.True(source.CanRead);
    }

    [Fact]
    public async Task GetObject_WhenFileIsExclusivelyLocked_PropagatesIOException()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("This test relies on Windows file sharing enforcement.");
        }

        string path = Path.Combine(_storageRoot, "package.nupkg");
        using var locked = File.Open(
            path,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None
        );

        await Assert.ThrowsAsync<IOException>(async () =>
        {
            await using var source = await _storage.GetObject("package.nupkg", TestContext.Current.CancellationToken);
        });
    }

    [Fact]
    public async Task GetObject_WhenParentDirectoryDoesNotExist_ReturnsNull()
    {
        await using var source = await _storage.GetObject("missing/package.nupkg", TestContext.Current.CancellationToken);

        Assert.Null(source);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task ObjectOperations_WithInvalidPath_ThrowArgumentException(string objectPath)
    {
        using var source = new MemoryStream(new byte[] { 1, 2, 3 }, writable: false);

        await Assert.ThrowsAsync<ArgumentException>(() => _storage.StoreObject(objectPath, source, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await using var stored = await _storage.GetObject(objectPath, TestContext.Current.CancellationToken);
        });
        Assert.Empty(Directory.GetFiles(_storageRoot));
    }

    [Fact]
    public async Task StoreObject_WithRelativeStorageRoot_StoresInConfiguredDirectory()
    {
        var storage = new FileSystemStorageService(
            NullLogger<FileSystemStorageService>.Instance,
            Path.GetRelativePath(Environment.CurrentDirectory, _storageRoot)
        );
        byte[] contents = [1, 2, 3];
        using var source = new MemoryStream(contents, writable: false);

        await storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken);

        Assert.Equal(contents, await File.ReadAllBytesAsync(
            Path.Combine(_storageRoot, "package.nupkg"), TestContext.Current.CancellationToken
        ));
    }

    [Fact]
    public async Task StoreObject_WithPositionedSource_CopiesFromCurrentPosition()
    {
        using var source = new MemoryStream(new byte[] { 1, 2, 3, 4 }, writable: false);
        source.Position = 2;

        await _storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 3, 4 }, await File.ReadAllBytesAsync(
            Path.Combine(_storageRoot, "package.nupkg"), TestContext.Current.CancellationToken
        ));
    }

    [Fact]
    public async Task StoreObject_WhileCopyIsInProgress_DoesNotExposeTheObject()
    {
        using var source = new PausedStream();
        Task upload = _storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken);
        try
        {
            await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            await using var stored = await _storage.GetObject("package.nupkg", TestContext.Current.CancellationToken);
            Assert.Null(stored);
            Assert.False(File.Exists(Path.Combine(_storageRoot, "package.nupkg")));
        }
        finally
        {
            source.Resume.TrySetResult();
            await upload;
        }

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, await File.ReadAllBytesAsync(
            Path.Combine(_storageRoot, "package.nupkg"), TestContext.Current.CancellationToken
        ));
        Assert.Single(Directory.GetFiles(_storageRoot));
    }

    [Fact]
    public async Task StoreObject_WhenAnotherWriterPublishesFirst_PreservesTheWinningObject()
    {
        using var source = new PausedStream();
        Task upload = _storage.StoreObject("package.nupkg", source, TestContext.Current.CancellationToken);
        byte[] winner = [10, 20, 30];
        try
        {
            await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            using var competingSource = new MemoryStream(winner, writable: false);

            await _storage.StoreObject("package.nupkg", competingSource, TestContext.Current.CancellationToken);
        }
        finally
        {
            source.Resume.TrySetResult();
            await Assert.ThrowsAsync<IOException>(() => upload);
        }

        Assert.Equal(winner, await File.ReadAllBytesAsync(
            Path.Combine(_storageRoot, "package.nupkg"), TestContext.Current.CancellationToken
        ));
        Assert.Single(Directory.GetFiles(_storageRoot));
    }

    [Fact]
    public async Task ObjectOperations_WhenAlreadyCancelled_DoNotAccessStorage()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();
        using var source = new MemoryStream(new byte[] { 1, 2, 3 }, writable: false);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _storage.StoreObject("package.nupkg", source, cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await using var stored = await _storage.GetObject("package.nupkg", cancellation.Token);
        });

        Assert.Equal(0L, source.Position);
        Assert.Empty(Directory.GetFiles(_storageRoot));
    }

    [Fact]
    public async Task StoreObject_WhenCancelledDuringCopy_RemovesUploadAndLeavesSourceOpen()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var source = new PausedStream();
        Task upload = _storage.StoreObject("package.nupkg", source, cancellation.Token);
        try
        {
            await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upload);
        }

        Assert.True(source.CanRead);
        Assert.Empty(Directory.GetFiles(_storageRoot));
    }

    public void Dispose()
    {
        _directory.Delete(recursive: true);
    }

    private sealed class PausedStream : MemoryStream
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            await destination.WriteAsync(new byte[] { 1, 2 }, cancellationToken);
            Started.TrySetResult();
            await Resume.Task.WaitAsync(cancellationToken);
            await destination.WriteAsync(new byte[] { 3, 4 }, cancellationToken);
        }
    }

    // Simulate an upload that transfers some bytes and then loses its source connection.
    private sealed class InterruptedStream : Stream
    {
        private readonly MemoryStream _prefix = new(new byte[] { 1, 2, 3 }, writable: false);

        public override bool CanRead => _prefix.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_prefix.Position == _prefix.Length)
            {
                throw new IOException("Simulated source interruption.");
            }

            return _prefix.Read(buffer);
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ValueTask<int>(Read(buffer.Span));
        }

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _prefix.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
