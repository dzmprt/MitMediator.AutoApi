using MitMediator.AutoApi.Abstractions;

namespace MitMediator.AutoApi;

internal static class EndpointResult
{
    public static IResult Create<TRequest, TResponse>(
        TRequest request,
        RequestInfo requestInfo,
        TResponse result,
        HttpContext ctx)
    {
        var created = requestInfo.MethodType == MethodType.PostCreate;
        var location = created ? RouteValueEncoder.GetCreatedLocation(ctx, requestInfo, request, result) : null;

        if (result is ITotalCount totalCount)
        {
            ctx.Response.Headers.Append("X-Total-Count", totalCount.TotalCount.ToString());
        }

        switch (result)
        {
            case Unit:
                return !created ? Results.Ok() : Results.Created(location, null);
            case string text when requestInfo.ContentType is not null:
                return Results.Text(text, requestInfo.ContentType, statusCode: created ? StatusCodes.Status201Created : StatusCodes.Status200OK);
            case byte[] bytes:
                return Results.File(bytes, requestInfo.ContentType ?? "application/octet-stream");
            case FileResponse fileResponse:
                return Results.File(fileResponse.File, requestInfo.ContentType ?? "application/octet-stream", fileResponse.FileName);
            case Stream stream:
                if (stream.CanSeek)
                {
                    stream.Seek(0, SeekOrigin.Begin);
                }
                return Results.File(stream, requestInfo.ContentType ?? "application/octet-stream");
            case FileStreamResponse fileStreamResponse:
                if (fileStreamResponse.File.CanSeek)
                {
                    fileStreamResponse.File.Seek(0, SeekOrigin.Begin);
                }
                return Results.File(fileStreamResponse.File, requestInfo.ContentType ?? "application/octet-stream", fileStreamResponse.FileName);
        }

        return !created ? Results.Ok(result) : Results.Created(location, result);
    }
}
