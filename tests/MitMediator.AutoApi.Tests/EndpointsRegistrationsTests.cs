using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.TestHost;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Tests.RequestsForTests;
using MitMediator.AutoApi.Tests.RequestsForTests.Test.Queries.Get;

namespace MitMediator.AutoApi.Tests;

public class EndpointsRegistrationsTests
{
    public class DummyRequestHandler<TRequest, TResponse> : IRequestHandler<TRequest, TResponse>
        where TRequest : IRequest<TResponse>
    {
        public ValueTask<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken)
        {
            throw new NotImplementedException();
        }
    }

    [Fact]
    public async Task UseAutoApi_RegistersAllExpectedRoutes()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddOnlyMitMediator();

        var requestTypes = typeof(GetTestQuery).Assembly
            .GetTypes()
            .Where(t => t.GetInterfaces()
                .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .ToList();

        foreach (var requestType in requestTypes)
        {
            var responseType = requestType
                .GetInterfaces()
                .First(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>))
                .GetGenericArguments()[0];

            var handlerInterface = typeof(IRequestHandler<,>).MakeGenericType(requestType, responseType);
            var dummyHandlerType = typeof(DummyRequestHandler<,>).MakeGenericType(requestType, responseType);

            builder.Services.AddTransient(handlerInterface, dummyHandlerType);
        }

        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        app.UseAutoApi("api");
        await app.StartAsync();

        var endpointDataSource = app.Services.GetRequiredService<EndpointDataSource>();
        var endpoints = endpointDataSource.Endpoints;

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/tests/with-suffix"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/tests/{key}"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/tests/{key1}/{key2}"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/tests/{key1}/{key2}/{key3}"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/tests/{key1}/{key2}/{key3}/{key4}"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}"));
        Assert.Contains(endpoints,
            e => Matches(e, "GET", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/{key7}"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "my_custom_path/{key}/some_field"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "my_custom_path_with_2Keys/{key1}/some_field/{key2}"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v2/tests"));

        Assert.Contains(endpoints, e => Matches(e, "PUT", "api/v1/tests"));
        Assert.Contains(endpoints, e => Matches(e, "PUT", "api/v1/tests/{key}/by-key"));
        Assert.Contains(endpoints, e => Matches(e, "PUT", "api/v1/tests/{key1}/{key2}/by2-keys"));
        Assert.Contains(endpoints, e => Matches(e, "PUT", "api/v1/tests/{key1}/{key2}/{key3}/by3-keys"));
        Assert.Contains(endpoints, e => Matches(e, "PUT", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/by4-keys"));
        Assert.Contains(endpoints, e => Matches(e, "PUT", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/by5-keys"));
        Assert.Contains(endpoints,
            e => Matches(e, "PUT", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/by6-keys"));
        Assert.Contains(endpoints,
            e => Matches(e, "PUT", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/{key7}/by7-keys"));

        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key}/by-key"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/by2-keys"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/by3-keys"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/by4-keys"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/by5-keys"));
        Assert.Contains(endpoints,
            e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/by6-keys"));
        Assert.Contains(endpoints,
            e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/{key7}/by7-keys"));

        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/create"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key}/by-key/create"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/by2-keys/create"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/by3-keys/create"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/by4-keys/create"));
        Assert.Contains(endpoints,
            e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/by5-keys/create"));
        Assert.Contains(endpoints,
            e => Matches(e, "POST", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/by6-keys/create"));

        Assert.Contains(endpoints, e => Matches(e, "DELETE", "api/v1/tests"));
        Assert.Contains(endpoints, e => Matches(e, "DELETE", "api/v1/tests/{key}/by-key"));
        Assert.Contains(endpoints, e => Matches(e, "DELETE", "api/v1/tests/{key1}/{key2}/by2-keys"));
        Assert.Contains(endpoints, e => Matches(e, "DELETE", "api/v1/tests/{key1}/{key2}/{key3}/by3-keys"));
        Assert.Contains(endpoints, e => Matches(e, "DELETE", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/by4-keys"));
        Assert.Contains(endpoints, e => Matches(e, "DELETE", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/by5-keys"));
        Assert.Contains(endpoints,
            e => Matches(e, "DELETE", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/by6-keys"));
        Assert.Contains(endpoints,
            e => Matches(e, "DELETE", "api/v1/tests/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/{key7}/by7-keys"));


        var ignored = new RequestInfo(typeof(IgnoreCommand), "api");
        Assert.True(ignored.IsIgnored);
        Assert.DoesNotContain(endpoints, e => Matches(e, "POST", ignored.Pattern));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/custom-tag-but/remove-tag-from-suffix"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/custom-tag-withs/but-remove-tag-from-suffix"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/custom-tag-empty-suffix"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/files/with-custom-name"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/files/stream-with-custom-name"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/files/txt"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/files/png"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/files"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/files/stream"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/files/update"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/files"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/files/{key}/with-key"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/files/{key1}/{key2}/with-key2"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/files/{key1}/{key2}/{key3}/with-key3"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/files/{key1}/{key2}/{key3}/{key4}/with-key4"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/files/{key1}/{key2}/{key3}/{key4}/{key5}/with-key5"));
        Assert.Contains(endpoints, e => Matches(e, "POST", "api/v1/files/{key1}/{key2}/{key3}/{key4}/{key5}/{key6}/with-key6"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/buses/suffix"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/cities"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/heroes"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/potatoes"));
        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/quizzes"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v2/my-books/favorite"));

        Assert.Contains(endpoints, e => Matches(e, "DELETE", "with-keys/{key1}/field/{key2}"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/lists"));

        Assert.Contains(endpoints, e => Matches(e, "GET", "api/v1/nots/supported-prefix"));

        Assert.Contains(endpoints, e => MatchesWithRoutKeysTypes(e, "GET", "api/v1/tests/{key1:int}/{key2}/{key3:long}/{key4:bool}/{key5:datetime}/{key6:guid}/{key7:decimal}/key7-with-different-types"));
        Assert.Contains(endpoints, e => MatchesWithRoutKeysTypes(e, "GET", "api/v1/tests/{key1:datetime}/{key2:datetime}/date-keys"));

    }

    private static bool Matches(Endpoint endpoint, string verb, string pattern)
    {
        var routeEndpoint = (RouteEndpoint)endpoint;
        var patternFromEndpointWithoutKeysTypes = routeEndpoint.RoutePattern.RawText!
            .Replace(":int", null)
            .Replace(":long", null)
            .Replace(":bool", null)
            .Replace(":datetime", null)
            .Replace(":decimal", null)
            .Replace(":double", null)
            .Replace(":float", null)
            .Replace(":guid", null);
        return patternFromEndpointWithoutKeysTypes == pattern &&
               routeEndpoint.Metadata.OfType<HttpMethodMetadata>()
                   .Any(m => m.HttpMethods.Contains(verb));
    }

    private static bool MatchesWithRoutKeysTypes(Endpoint endpoint, string verb, string pattern)
    {
        var routeEndpoint = (RouteEndpoint)endpoint;
        return routeEndpoint.RoutePattern.RawText == pattern &&
               routeEndpoint.Metadata.OfType<HttpMethodMetadata>()
                   .Any(m => m.HttpMethods.Contains(verb));
    }
}