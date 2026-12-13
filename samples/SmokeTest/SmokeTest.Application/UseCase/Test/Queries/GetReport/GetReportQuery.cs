using MitMediator;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace SmokeTest.Application.UseCase.Test.Queries.GetReport;

[ResponseContentType("text/plain")]
public sealed class GetReportQuery : KeyRequest<int>, IRequest<string>
{
    public ReportFilter[] Filters { get; init; } = [];
    public int?[] Values { get; init; } = [];
    public bool? Enabled { get; init; }
}

public sealed class ReportFilter
{
    public string? Label { get; init; }
}

public sealed class GetReportQueryHandler : MitMediator.Tasks.IRequestHandler<GetReportQuery, string>
{
    public Task<string> Handle(GetReportQuery request, CancellationToken cancellationToken)
    {
        var labels = string.Join(",", request.Filters.Select(f => f.Label));
        return Task.FromResult($"  {request.Key}|{labels}|{string.Join(",", request.Values)}|{request.Enabled}  ");
    }
}
