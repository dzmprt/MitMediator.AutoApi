using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MitMediator.AutoApi.HttpMediator;
using SmokeTest.Application.UseCase.Test.Queries.GetReport;

namespace SmokeTest;

internal static class ApiContractChecks
{
    public static async Task VerifyHeadersAsync(HttpClient client)
    {
        using var created = await client.PostAsJsonAsync("api/v1/tests/create", new { TestData = "smoke" });
        if (created.StatusCode != HttpStatusCode.Created ||
            created.Headers.Location?.OriginalString != "/api/v1/tests/create/CreateTestKey")
            throw new InvalidDataException($"Unexpected create response: {created.StatusCode}, {created.Headers.Location}");

        using var page = await client.GetAsync("api/v1/lists");
        page.EnsureSuccessStatusCode();
        if (page.Headers.GetValues("X-Total-Count").Single() != "100")
            throw new InvalidDataException("Expected 100 total records.");
    }

    public static async Task VerifyOpenApiAsync(HttpClient client)
    {
        using var v1 = await client.GetFromJsonAsync<JsonDocument>("openapi/v1.json");
        using var v2 = await client.GetFromJsonAsync<JsonDocument>("openapi/v2.json");
        var first = v1!.RootElement.GetProperty("paths");
        var second = v2!.RootElement.GetProperty("paths");
        if (first.TryGetProperty("/api/v2/tests", out _) || second.TryGetProperty("/api/v1/tests", out _))
            throw new InvalidDataException("An endpoint appeared in the wrong API version.");
        second.GetProperty("/api/v2/tests").GetProperty("get");
        first.GetProperty("/api/v1/tests/create").GetProperty("post").GetProperty("responses").GetProperty("201");
        first.GetProperty("/api/v1/tests").GetProperty("post").GetProperty("requestBody")
            .GetProperty("content").GetProperty("application/json");
        first.GetProperty("/api/files/update").GetProperty("post").GetProperty("requestBody")
            .GetProperty("content").GetProperty("multipart/form-data");
    }

    public static async Task VerifyQueryAsync(IClientMediator mediator, HttpClient client)
    {
        var request = new GetReportQuery
        {
            Key = 17,
            Filters = [new() { Label = "a & b" }, new() { Label = "книга" }],
            Values = [0, null, 3],
            Enabled = false
        };
        var result = await mediator.SendAsync<GetReportQuery, string>(request, default);
        if (result != "  17|a & b,книга|0,,3|False  ")
            throw new InvalidDataException($"Unexpected query result '{result}'.");

        using var invalid = await client.GetAsync("api/v1/reports/17?Enabled=invalid");
        if (invalid.StatusCode != HttpStatusCode.BadRequest)
            throw new InvalidDataException($"Expected HTTP 400, received {invalid.StatusCode}.");
    }
}
