namespace MitMediator.AutoApi.Abstractions.Tests;

using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

public class FileRequestTests
{
    [Fact]
    public async Task ReadingBeforeSetFile_ReportsMissingFile()
    {
        var request = new FileRequest();
        Assert.Throws<InvalidOperationException>(request.GetFileStream);
        Assert.Throws<InvalidOperationException>(request.GetFileName);
        await Assert.ThrowsAsync<InvalidOperationException>(() => request.ReadToEndAsync(default));
    }

    [Fact]
    public async Task ReadToEndAsync_ReturnsCorrectBytes()
    {
        // Arrange
        var content = "Hello!";
        var contentBytes = Encoding.UTF8.GetBytes(content);
        using var inputStream = new MemoryStream(contentBytes);

        var fileRequest = new FileRequest();
        fileRequest.SetFile(inputStream, "greeting.txt");

        // Act
        var result = await fileRequest.ReadToEndAsync(CancellationToken.None);

        // Assert
        Assert.Equal(contentBytes, result);
        Assert.Equal("greeting.txt", fileRequest.GetFileName());
        Assert.NotNull(fileRequest.GetFileName());
        Assert.True(fileRequest.GetFileStream().CanRead);
    }

    [Fact]
    public async Task ReadToEndAsync_ResetsStreamPosition()
    {
        // Arrange
        var content = "Stream position test";
        var contentBytes = Encoding.UTF8.GetBytes(content);
        using var inputStream = new MemoryStream(contentBytes);

        var fileRequest = new FileRequest();
        fileRequest.SetFile(inputStream, "position.txt");
        inputStream.Seek(5, SeekOrigin.Begin);

        // Act
        var result = await fileRequest.ReadToEndAsync(CancellationToken.None);

        // Assert
        Assert.Equal(contentBytes, result); // Should read from beginning
    }

    [Fact]
    public async Task ReadToEndAsync_DoesNotSeekNonSeekableStream()
    {
        var content = Encoding.UTF8.GetBytes("streamed content");
        using var inputStream = new NonSeekableStream(content);
        var fileRequest = new FileRequest();
        fileRequest.SetFile(inputStream, "stream.txt");

        var result = await fileRequest.ReadToEndAsync(CancellationToken.None);

        Assert.Equal(content, result);
    }

    [Fact]
    public async Task FileStreamResponse_DoesNotSeekNonSeekableStream()
    {
        var content = Encoding.UTF8.GetBytes("response content");
        using var inputStream = new NonSeekableStream(content);
        var response = new FileStreamResponse(inputStream, "response.txt");

        var result = await response.ReadToEndAsync(CancellationToken.None);

        Assert.Equal(content, result);
    }

    [Fact]
    public async Task ReadToEndAsync_CombinesShortReadsAndReturnsIndependentArray()
    {
        byte[] content = [1, 2, 3, 4, 5];
        using var source = new ShortReadStream(content) { Position = 2 };
        var response = new FileStreamResponse(source, "test.bin");

        var result = await response.ReadToEndAsync(default);

        Assert.Equal(content, result);
        Assert.NotSame(content, result);
        Assert.Equal(content.Length, source.Position);
    }

    [Fact]
    public async Task ReadToEndAsync_EmptyStreamReturnsEmptyArray()
    {
        using var source = new MemoryStream();
        var request = new FileRequest();
        request.SetFile(source, "empty.bin");
        Assert.Empty(await request.ReadToEndAsync(default));
    }

    [Fact]
    public async Task ReadToEndAsync_TruncatedStreamThrowsInsteadOfReturningPartialBuffer()
    {
        using var source = new TruncatedStream([1, 2, 3]);
        var request = new FileRequest();
        request.SetFile(source, "truncated.bin");
        await Assert.ThrowsAsync<EndOfStreamException>(() => request.ReadToEndAsync(default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadToEndAsync_PreCancelledDoesNotConsumeOrRewindStream(bool seekable)
    {
        using MemoryStream source = seekable ? new MemoryStream([1, 2, 3]) : new NonSeekableStream([1, 2, 3]);
        Assert.Equal(1, source.ReadByte());
        var response = new FileStreamResponse(source, "test.bin");
        var token = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response.ReadToEndAsync(token));
        Assert.Equal(2, source.ReadByte());
    }

    private sealed class ShortReadStream(byte[] data) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => base.ReadAsync(buffer[..Math.Min(2, buffer.Length)], cancellationToken);
    }

    private sealed class TruncatedStream(byte[] data) : MemoryStream(data)
    {
        public override long Length => base.Length + 1;
    }

    private sealed class NonSeekableStream(byte[] buffer) : MemoryStream(buffer)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}