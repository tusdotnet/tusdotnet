#if NETCOREAPP3_1_OR_GREATER
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using tusdotnet.Adapters;
using tusdotnet.Extensions.Internal;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using Xunit;

namespace tusdotnet.test.Tests.ModelTests
{
    public class TusHandleRequestResultTests
    {
        [Fact]
        public async Task Writing_A_Result_Does_Not_Write_The_Response_When_Request_Is_Aborted()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var body = new MemoryStream();
            var httpContext = new DefaultHttpContext { RequestAborted = cts.Token };
            httpContext.Response.Body = body;

            var response = new ResponseAdapter();
            response.SetResponse(HttpStatusCode.Conflict, "conflict");
            response.SetHeader("Tus-Resumable", "1.0.0");
            var result = TusHandleRequestResult.FromResponse(
                response,
                Substitute.For<ITusStore>(),
                "file1",
                isUploadComplete: false
            );

            await TusResponseWriter.WriteAsync(result, httpContext);

            httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
            httpContext.Response.Headers.Count.ShouldBe(0);
            body.Length.ShouldBe(0);
        }

        [Fact]
        public async Task GetFileAsync_Returns_The_Completed_File()
        {
            var store = Substitute.For<ITusStore, ITusReadableStore>();
            var file = Substitute.For<ITusFile>();
            ((ITusReadableStore)store)
                .GetFileAsync("file1", Arg.Any<CancellationToken>())
                .Returns(file);

            var result = CreateResult(store, "file1", isUploadComplete: true);

            result.IsUploadComplete.ShouldBeTrue();
            (await result.GetFileAsync()).ShouldBeSameAs(file);
        }

        [Fact]
        public async Task GetFileAsync_Returns_Null_When_No_Upload_Completed()
        {
            var store = Substitute.For<ITusStore, ITusReadableStore>();

            var result = CreateResult(store, "file1", isUploadComplete: false);

            result.IsUploadComplete.ShouldBeFalse();
            (await result.GetFileAsync()).ShouldBeNull();
        }

        [Fact]
        public async Task GetFileAsync_Returns_Null_When_Store_Is_Not_Readable()
        {
            var store = Substitute.For<ITusStore>();

            var result = CreateResult(store, "file1", isUploadComplete: true);

            (await result.GetFileAsync()).ShouldBeNull();
        }

        private static TusHandleRequestResult CreateResult(
            ITusStore store,
            string fileId,
            bool isUploadComplete
        )
        {
            var response = new ResponseAdapter();
            response.SetResponse(System.Net.HttpStatusCode.NoContent);
            return TusHandleRequestResult.FromResponse(response, store, fileId, isUploadComplete);
        }
    }
}
#endif
