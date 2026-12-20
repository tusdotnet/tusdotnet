using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using Shouldly;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.test.Extensions;
using tusdotnet.test.Helpers;
using Xunit;

namespace tusdotnet.test.Tests
{
    public class ProtocolHandlerMinimalApiTests
    {
        [Fact]
        public async Task Uses_The_Url_Path_From_The_Endpoint_Configuration()
        {
            var config = new DefaultTusConfiguration
            {
                UrlPath = "/uploads",
                Store = CreateStore(),
            };

            using var server = TestServerFactory.Create(config);

            var response = await server
                .CreateTusResumableRequest("/uploads")
                .AddHeader("Upload-Length", "100")
                .SendAsync("POST");

            response.StatusCode.ShouldBe(HttpStatusCode.Created);
            response.Headers.Location.ToString().ShouldBe("/uploads/file1");
        }

        [Fact]
        public async Task Supports_Root_Endpoint_With_A_Path_Base()
        {
            var config = new DefaultTusConfiguration
            {
                UrlPath = "/",
                Store = CreateStore(),
            };

            using var server = TestServerFactory.Create(config, "/mybase");

            var createResponse = await server
                .CreateTusResumableRequest("/mybase/")
                .AddHeader("Upload-Length", "100")
                .SendAsync("POST");

            createResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
            createResponse.Headers.Location.ToString().ShouldBe("/mybase/file1");

            var headResponse = await server
                .CreateTusResumableRequest("/mybase/file1")
                .SendAsync("HEAD");

            headResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Only_Routes_The_Request_Methods_Used_By_The_Tus_Protocol()
        {
            using var server = TestServerFactory.Create(CreateStore());

            var response = await server.CreateRequest("/files").SendAsync("GET");

            response.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
        }

        [Fact]
        public async Task Returns_Not_Found_For_Requests_That_Are_Not_Tus_Requests()
        {
            using var server = TestServerFactory.Create(CreateStore(), mapNonTusMethods: true);

            var response = await server.CreateRequest("/files").SendAsync("GET");

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        private static ITusStore CreateStore()
        {
            var store = MockStoreHelper.CreateWithExtensions<ITusCreationStore>();
            ((ITusCreationStore)store)
                .CreateFileAsync(100, null, Arg.Any<CancellationToken>())
                .Returns("file1");
            store.FileExistAsync("file1", Arg.Any<CancellationToken>()).Returns(true);
            store.GetUploadOffsetAsync("file1", Arg.Any<CancellationToken>()).Returns(0);
            store.GetUploadLengthAsync("file1", Arg.Any<CancellationToken>()).Returns(100);
            return store;
        }
    }
}
