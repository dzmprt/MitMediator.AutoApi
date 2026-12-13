using MitMediator.AutoApi.Abstractions.Attributes;

namespace MitMediator.AutoApi.Abstractions.Tests;

public class StreamRequestTests
{
    private sealed class BlobCommand : StreamRequest, IRequest;
    private sealed class CreateBlobCommand : StreamRequest, IRequest;
    [Method(MethodType.Get)]
    private sealed class InvalidBlobCommand : StreamRequest, IRequest;
    private sealed class MixedBlobCommand : StreamRequest, IFileRequest, IRequest
    {
        string IFileRequest.GetFileName() => "blob";
    }

    private sealed class DeleteBlobCommand : StreamRequest, IRequest;

    [Method(MethodType.Put)]
    private sealed class UploadBlobCommand : StreamRequest, IRequest;

    [Fact]
    public void StreamRequest_RespectsExplicitPutAndRejectsInferredDelete()
    {
        Assert.Equal(MethodType.Put, new RequestInfo(typeof(UploadBlobCommand)).MethodType);
        Assert.Throws<NotSupportedException>(() => new RequestInfo(typeof(DeleteBlobCommand)));
    }

    [Fact]
    public void StreamRequest_RequiresStreamAndAllowsOmittingName()
    {
        var request = new BlobCommand();
        Assert.Throws<InvalidOperationException>(() => request.GetFileStream());
        Assert.Throws<ArgumentNullException>(() => request.SetFile(null!));
        Assert.Throws<ArgumentException>(() => request.SetFile(Stream.Null, " "));
        request.SetFile(Stream.Null, "old.bin");
        request.SetFile(Stream.Null);
        Assert.Null(request.GetFileName());
        Assert.Same(Stream.Null, request.GetFileStream());
    }

    [Fact]
    public void StreamRequest_DefaultsToPostAndPreservesPostCreate()
    {
        Assert.Equal(MethodType.Post, new RequestInfo(typeof(BlobCommand)).MethodType);
        Assert.Equal(MethodType.PostCreate, new RequestInfo(typeof(CreateBlobCommand)).MethodType);
    }

    [Fact]
    public void StreamRequest_RejectsUnsupportedMethodsAndAmbiguousBodies()
    {
        Assert.Throws<NotSupportedException>(() => new RequestInfo(typeof(InvalidBlobCommand)));
        Assert.Throws<NotSupportedException>(() => new RequestInfo(typeof(MixedBlobCommand)));
    }
}
