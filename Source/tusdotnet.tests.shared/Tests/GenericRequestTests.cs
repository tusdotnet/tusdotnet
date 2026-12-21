using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using Shouldly;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.test.Data;
using tusdotnet.test.Extensions;
using Xunit;
#if pipelines
using tusdotnet.test.Helpers;
using System;
#endif
#if netfull
using Owin;
#endif
#if netstandard
using Microsoft.AspNetCore.Builder;
#endif

namespace tusdotnet.test.Tests
{
    public class GenericRequestTests
    {
        [Theory]
        [InlineData("0")]
        [InlineData("0.1b")]
        [InlineData("0.0.2")]
        [InlineData("1.0.1")]
        [InlineData("1.1.1")]
        [InlineData("1.0.0b")]
        public async Task Returns_412_Precondition_Failed_If_Tus_Resumable_Does_Not_Match_The_Supported_Version(
            string version
        )
        {
            var store = Substitute.For<ITusStore, ITusCreationStore, ITusTerminationStore>();
            store.FileExistAsync("testfile", Arg.Any<CancellationToken>()).Returns(true);

            using var server = TestServerFactory.Create(store);

            var options = server
                .CreateRequest("/files")
                .AddHeader("Tus-Resumable", version)
                .SendAsync("OPTIONS");
            var post = server
                .CreateRequest("/files")
                .AddHeader("Tus-Resumable", version)
                .SendAsync("POST");
            var head = server
                .CreateRequest("/files/testfile")
                .AddHeader("Tus-Resumable", version)
                .SendAsync("HEAD");
            var patch = server
                .CreateRequest("/files/testfile")
                .AddHeader("Tus-Resumable", version)
                .SendAsync("PATCH");
            var delete = server
                .CreateRequest("/files/testfile")
                .AddHeader("Tus-Resumable", version)
                .SendAsync("DELETE");

            await Task.WhenAll(options, post, head, patch, delete);

            // Options does not care about the Tus-Resumable header according to spec.
            options.Result.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            post.Result.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
            head.Result.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
            patch.Result.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
            delete.Result.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        }

#if pipelines

        [Theory]
        [InlineData(true, true, true)]
        [InlineData(false, true, false)]
        [InlineData(true, false, false)]
        public async Task Uses_Pipelines_If_Configured_And_Store_Supports_It(
            bool usePipelinesInConfig,
            bool storeSupportsPipelines,
            bool expectedPipelinesToBeUsed
        )
        {
            var store = storeSupportsPipelines
                ? MockStoreHelper.CreateWithExtensions<ITusPipelineStore>()
                : MockStoreHelper.CreateWithExtensions<ITusStore>();

            var fileId = Guid.NewGuid().ToString();

            store.WithExistingFile(fileId);

            var pipelineStore = store as ITusPipelineStore;

            if (expectedPipelinesToBeUsed)
            {
                pipelineStore.AppendDataAsync(default, default, default).ReturnsForAnyArgs(1);
            }
            else
            {
                store.AppendDataAsync(default, default, default).ReturnsForAnyArgs(1);
            }

            using var server = TestServerFactory.Create(
                new DefaultTusConfiguration
                {
                    UrlPath = "/files",
                    Store = store,
                    UsePipelinesIfAvailable = usePipelinesInConfig,
                }
            );

            var response = await server
                .CreateTusResumableRequest($"files/{fileId}")
                .AddBody(1)
                .AddHeader("Upload-Offset", "0")
                .SendAsync("PATCH");

            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

            if (expectedPipelinesToBeUsed)
            {
                await pipelineStore
                    .ReceivedWithAnyArgs()
                    .AppendDataAsync(default, default, default);
            }
            else
            {
                await store.ReceivedWithAnyArgs().AppendDataAsync(default, default, default);
            }
        }
#endif
    }
}
