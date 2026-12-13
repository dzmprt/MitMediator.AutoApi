using System.Net;
using System.Net.Http.Json;
using Moq;
using Moq.Protected;

namespace MitMediator.AutoApi.HttpMediator.Tests;

public class HttpMediatorTests
{
    [Theory]
    [InlineData(false, "outer-in,inner-in,handler,inner-out,outer-out", "sent")]
    [InlineData(true, "outer-in,inner-in,outer-out", "cached")]
    public async Task Pipeline_PreservesOrderAndAllowsShortCircuit(bool cached, string expected, string result)
    {
        var calls = new List<string>();
        using var cts = new CancellationTokenSource();
        var request = new SampleRequest();
        var handler = new Mock<IClientRequestHandler<SampleRequest, string>>(MockBehavior.Strict);
        handler.Setup(h => h.HandleAsync(request, cts.Token)).Returns(() =>
        {
            calls.Add("handler");
            return ValueTask.FromResult("sent");
        });
        var pipeline = new ClientRequestPipeline<SampleRequest, string>(
            [new TraceBehavior("outer", calls), new TraceBehavior("inner", calls, cached)], handler.Object);

        Assert.Equal(result, await pipeline.InvokeAsync(request, cts.Token));
        Assert.Equal(expected, string.Join(",", calls));
    }

    private sealed class TraceBehavior(string name, List<string> calls, bool cached = false)
        : IClientPipelineBehavior<SampleRequest, string>
    {
        public async ValueTask<string> HandleAsync(SampleRequest request,
            IClientRequestHandlerNext<SampleRequest, string> nextPipe, CancellationToken cancellationToken)
        {
            calls.Add(name + "-in");
            if (cached) return "cached";
            var result = await nextPipe.InvokeAsync(request, cancellationToken);
            calls.Add(name + "-out");
            return result;
        }
    }

    [Theory]
    [InlineData("/api", "https://host/api/v1/samples")]
    [InlineData("api", "https://host/root/api/v1/samples")]
    [InlineData("https://other/api/", "https://other/api/v1/samples")]
    public void AbsoluteUrl_UsesHttpClientUriResolution(string path, string expected)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>()))
            .Returns(() => new HttpClient { BaseAddress = new Uri("https://host/root/") });
        var services = new Mock<IServiceProvider>();
        services.Setup(s => s.GetService(typeof(IHttpClientFactory))).Returns(factory.Object);

        var mediator = new HttpMediator(services.Object, path);
        Assert.Equal(expected, mediator.GetRequestAbsoluteUrl<SampleRequest, string>(new()));
    }

    [Fact]
    public async Task RepeatedNext_InvokesDownstreamBehaviorOnEveryAttempt()
    {
        var downstream = new Mock<IClientPipelineBehavior<SampleRequest, string>>();
        downstream.Setup(b => b.HandleAsync(It.IsAny<SampleRequest>(),
                It.IsAny<IClientRequestHandlerNext<SampleRequest, string>>(), default))
            .ReturnsAsync("handled");
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient());
        var services = new Mock<IServiceProvider>();
        services.Setup(s => s.GetService(typeof(IHttpClientFactory))).Returns(factory.Object);
        services.Setup(s => s.GetService(typeof(IEnumerable<IClientPipelineBehavior<SampleRequest, string>>)))
            .Returns(new IClientPipelineBehavior<SampleRequest, string>[] { new RepeatBehavior(), downstream.Object });

        var mediator = new HttpMediator(services.Object, "api");
        Assert.Equal("handled/handled", await mediator.SendAsync<SampleRequest, string>(new(), default));
    }

    private sealed class RepeatBehavior : IClientPipelineBehavior<SampleRequest, string>
    {
        public async ValueTask<string> HandleAsync(SampleRequest request,
            IClientRequestHandlerNext<SampleRequest, string> nextPipe, CancellationToken cancellationToken)
        {
            await Task.Yield();
            var first = await nextPipe.InvokeAsync(request, cancellationToken);
            return first + "/" + await nextPipe.InvokeAsync(request, cancellationToken);
        }
    }

    public class SampleRequest : IRequest<string> { }
    
    public class SampleVoidRequest : IRequest{ }
    
    [Fact]
    public async Task SendAsync_ShouldInvokePipelineAndReturnResponse()
    {
        var serviceProviderMock = new Mock<IServiceProvider>();
        var expectedResponse = "test-response";
        var cancellationToken = CancellationToken.None;
        
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();

        var httpMessageHandlerMock = new Mock<HttpMessageHandler>();
        httpMessageHandlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.OK,
                Content = JsonContent.Create(expectedResponse)
            });

        var httpClient = new HttpClient(httpMessageHandlerMock.Object);

        httpClientFactoryMock
            .Setup(f => f.CreateClient(It.IsAny<string>()))
            .Returns(httpClient);

        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IHttpClientFactory)))
            .Returns(httpClientFactoryMock.Object);

        var request = new SampleRequest();
        var behaviorMock = new Mock<IClientPipelineBehavior<SampleRequest, string>>();
        
        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IEnumerable<IClientPipelineBehavior<SampleRequest, string>>)))
            .Returns(new[] { behaviorMock.Object });
        
        var headerInjectorMock = new Mock<IHttpHeaderInjector<SampleRequest, string>>();

        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IEnumerable<IHttpHeaderInjector<SampleRequest, string>>)))
            .Returns(new[] { headerInjectorMock.Object });
        
        behaviorMock
            .Setup(b => b.HandleAsync(request, It.IsAny<IClientRequestHandlerNext<SampleRequest, string>>(), It.IsAny<CancellationToken>()))
            .Returns(async (SampleRequest _, IClientRequestHandlerNext<SampleRequest, string> next, CancellationToken _) => await next.InvokeAsync(request, cancellationToken));

        var mediator = new HttpMediator(serviceProviderMock.Object, "https://localhost", "default");

        // Act
        var result = await mediator.SendAsync<SampleRequest, string>(request, cancellationToken);

        // Assert
        Assert.Equal(expectedResponse, result);
        behaviorMock.Verify(b => b.HandleAsync(It.IsAny<SampleRequest>(), It.IsAny<IClientRequestHandlerNext<SampleRequest, string>>(), cancellationToken), Times.Once);
    }
    
    [Fact]
    public async Task SendAsync_ShouldInvokePipelineNoResponse()
    {
        var serviceProviderMock = new Mock<IServiceProvider>();
        var cancellationToken = CancellationToken.None;
        
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();

        var httpMessageHandlerMock = new Mock<HttpMessageHandler>();
        httpMessageHandlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.OK,
            });

        var httpClient = new HttpClient(httpMessageHandlerMock.Object);

        httpClientFactoryMock
            .Setup(f => f.CreateClient(It.IsAny<string>()))
            .Returns(httpClient);

        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IHttpClientFactory)))
            .Returns(httpClientFactoryMock.Object);

        var request = new SampleVoidRequest();
        var behaviorMock = new Mock<IClientPipelineBehavior<SampleVoidRequest, Unit>>();
        
        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IEnumerable<IClientPipelineBehavior<SampleVoidRequest, Unit>>)))
            .Returns(new[] { behaviorMock.Object });
        
        var headerInjectorMock = new Mock<IHttpHeaderInjector<SampleVoidRequest, Unit>>();

        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IEnumerable<IHttpHeaderInjector<SampleVoidRequest, Unit>>)))
            .Returns(new[] { headerInjectorMock.Object });
        
        behaviorMock
            .Setup(b => b.HandleAsync(request, It.IsAny<IClientRequestHandlerNext<SampleVoidRequest, Unit>>(), It.IsAny<CancellationToken>()))
            .Returns(async (SampleVoidRequest _, IClientRequestHandlerNext<SampleVoidRequest, Unit> next, CancellationToken _) => await next.InvokeAsync(request, cancellationToken));

        var mediator = new HttpMediator(serviceProviderMock.Object, "https://localhost", "default");

        // Act
        var result = await mediator.SendAsync(request, cancellationToken);

        // Assert
        Assert.Equal(Unit.Value, result);
        behaviorMock.Verify(b => b.HandleAsync(It.IsAny<SampleVoidRequest>(), It.IsAny<IClientRequestHandlerNext<SampleVoidRequest, Unit>>(), cancellationToken), Times.Once);
    }
    
    [Fact]
    public void GetRequestAbsoluteUrl_WithGenericResponse_WhenBaseAddressIsNull_ReturnsCorrectUrl()
    {
        // Arrange
        var request = new SampleRequest();
        var serviceProviderMock = new Mock<IServiceProvider>();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        var httpClient = new HttpClient() ;
        httpClientFactoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);
        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IHttpClientFactory)))
            .Returns(httpClientFactoryMock.Object);
        var httpMediator = new HttpMediator(serviceProviderMock.Object, "api", "defaultClient");


        // Act
        var result = httpMediator.GetRequestAbsoluteUrl<SampleRequest, string>(request);

        // Assert
        Assert.Equal("api/v1/samples", result);
    }
    
    [Fact]
    public void GetRequestAbsoluteUrl_WithGenericResponse_ReturnsCorrectUrl()
    {
        // Arrange
        var request = new SampleRequest();
        var serviceProviderMock = new Mock<IServiceProvider>();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        var httpClient = new HttpClient { BaseAddress = new Uri("https://api.example.com/") };
        httpClientFactoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);
        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IHttpClientFactory)))
            .Returns(httpClientFactoryMock.Object);
        var httpMediator = new HttpMediator(serviceProviderMock.Object, "api", "defaultClient");


        // Act
        var result = httpMediator.GetRequestAbsoluteUrl<SampleRequest, string>(request);

        // Assert
        Assert.Equal("https://api.example.com/api/v1/samples", result);
    }

    [Fact]
    public void GetRequestAbsoluteUrl_WithoutGenericResponse_ReturnsCorrectUrl()
    {
        // Arrange
        var request = new SampleVoidRequest();
        var serviceProviderMock = new Mock<IServiceProvider>();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        var httpClient = new HttpClient { BaseAddress = new Uri("https://api.example.com/") };
        httpClientFactoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);
        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IHttpClientFactory)))
            .Returns(httpClientFactoryMock.Object);
        var httpMediator = new HttpMediator(serviceProviderMock.Object, "api", "defaultClient");


        // Act
        var result = httpMediator.GetRequestAbsoluteUrl(request);

        // Assert
        Assert.Equal("https://api.example.com/api/v1/samples/void", result);
    }
    
}