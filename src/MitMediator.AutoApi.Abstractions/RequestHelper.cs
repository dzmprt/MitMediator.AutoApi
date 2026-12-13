using System.Reflection;

namespace MitMediator.AutoApi.Abstractions;

public static class RequestHelper
{
    public static IEnumerable<RequestInfo> GetRequestsInfos(Assembly[] assemblies, string? baseUrl = null)
    {
        var requests = new List<RequestInfo>();
        foreach (var assembly in assemblies.Distinct())
        {
            foreach (var type in assembly.GetTypes())
            {
                if (type is { IsAbstract: false, IsPublic: true, ContainsGenericParameters: false } &&
                    RequestInfo.TryCreate(type, baseUrl) is { } info)
                    requests.Add(info);
            }
        }

        return requests;
    }
}
