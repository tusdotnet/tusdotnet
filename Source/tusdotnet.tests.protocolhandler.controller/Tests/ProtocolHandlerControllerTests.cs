using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.test.Extensions;
using tusdotnet.test.Helpers;
using Xunit;

namespace tusdotnet.test.Tests
{
    public class ProtocolHandlerControllerTests
    {
        [Theory]
        [InlineData("GET")]
        [InlineData("PUT")]
        public async Task Request_Methods_Not_Used_By_The_Tus_Protocol_Are_Ignored(string method)
        {
            using var server = TestServerFactory.Create(
                MockStoreHelper.CreateWithExtensions<ITusCreationStore>()
            );

            // GET and PUT are routed to the controller action but are not tus requests.
            var response = await server
                .CreateTusResumableRequest("/files")
                .AddHeader("Upload-Length", "100")
                .SendAsync(method);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task Completed_Upload_Exposes_The_File_On_The_Result()
        {
            var file = Substitute.For<ITusFile>();
            var store = Substitute.For<ITusStore, ITusCreationStore, ITusReadableStore>();
            ((ITusCreationStore)store)
                .CreateFileAsync(0, null, Arg.Any<CancellationToken>())
                .Returns("file1");
            ((ITusReadableStore)store)
                .GetFileAsync("file1", Arg.Any<CancellationToken>())
                .Returns(file);

            var services = new ServiceCollection();
            services
                .AddTus()
                .WithConfiguration(_ => Task.FromResult(
                    new DefaultTusConfiguration { Store = store }
                ));

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            var handler = scope.ServiceProvider.GetRequiredService<ITusProtocolHandler>();

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Scheme = "https";
            httpContext.Request.Host = new HostString("localhost");
            httpContext.Request.Path = "/files";
            httpContext.Request.Method = "POST";
            httpContext.Request.Body = new MemoryStream();
            httpContext.Request.Headers["Tus-Resumable"] = "1.0.0";
            httpContext.Request.Headers["Upload-Length"] = "0";
            httpContext.Response.Body = new MemoryStream();

            var result = await handler.HandleAsync(
                httpContext,
                new TusEndpointConfiguration("/files")
            );

            result.IsHandled.ShouldBeTrue();
            result.IsUploadComplete.ShouldBeTrue();
            result.StatusCode.ShouldBe(HttpStatusCode.Created);
            (await result.GetFileAsync()).ShouldBeSameAs(file);
        }

        [Fact]
        public async Task Incomplete_Upload_Still_Exposes_The_File_On_The_Result()
        {
            var file = Substitute.For<ITusFile>();
            var store = Substitute.For<ITusStore, ITusCreationStore, ITusReadableStore>();
            ((ITusCreationStore)store)
                .CreateFileAsync(100, null, Arg.Any<CancellationToken>())
                .Returns("file1");
            ((ITusReadableStore)store)
                .GetFileAsync("file1", Arg.Any<CancellationToken>())
                .Returns(file);

            var services = new ServiceCollection();
            services
                .AddTus()
                .WithConfiguration(_ => Task.FromResult(
                    new DefaultTusConfiguration { Store = store }
                ));

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            var handler = scope.ServiceProvider.GetRequiredService<ITusProtocolHandler>();

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Scheme = "https";
            httpContext.Request.Host = new HostString("localhost");
            httpContext.Request.Path = "/files";
            httpContext.Request.Method = "POST";
            httpContext.Request.Body = new MemoryStream();
            httpContext.Request.Headers["Tus-Resumable"] = "1.0.0";
            httpContext.Request.Headers["Upload-Length"] = "100";
            httpContext.Response.Body = new MemoryStream();

            var result = await handler.HandleAsync(
                httpContext,
                new TusEndpointConfiguration("/files")
            );

            result.IsHandled.ShouldBeTrue();
            result.IsUploadComplete.ShouldBeFalse();
            result.StatusCode.ShouldBe(HttpStatusCode.Created);
            (await result.GetFileAsync()).ShouldBeSameAs(file);
        }
    }
}
