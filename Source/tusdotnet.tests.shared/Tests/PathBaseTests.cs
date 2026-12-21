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
    public class PathBaseTests
    {
        private const string PathBase = "/mybase";

        [Fact]
        public async Task Includes_The_Path_Base_In_The_Location_Header_When_Creating_A_File()
        {
            var store = MockStoreHelper.CreateWithExtensions<ITusCreationStore>();
            ((ITusCreationStore)store)
                .CreateFileAsync(100, null, Arg.Any<CancellationToken>())
                .Returns("file1");

            using var server = TestServerFactory.Create(
                new DefaultTusConfiguration { UrlPath = "/files", Store = store },
                PathBase
            );

            var response = await server
                .CreateTusResumableRequest("/mybase/files")
                .AddHeader("Upload-Length", "100")
                .SendAsync("POST");

            response.StatusCode.ShouldBe(HttpStatusCode.Created);
            response.Headers.Location.ToString().ShouldBe("/mybase/files/file1");
        }

        [Fact]
        public async Task Handles_Requests_To_A_File_When_A_Path_Base_Is_Used()
        {
            var store = Substitute.For<ITusStore>();
            store.FileExistAsync("file1", Arg.Any<CancellationToken>()).Returns(true);
            store.GetUploadOffsetAsync("file1", Arg.Any<CancellationToken>()).Returns(0);
            store.GetUploadLengthAsync("file1", Arg.Any<CancellationToken>()).Returns(100);

            using var server = TestServerFactory.Create(
                new DefaultTusConfiguration { UrlPath = "/files", Store = store },
                PathBase
            );

            var response = await server
                .CreateTusResumableRequest("/mybase/files/file1")
                .SendAsync("HEAD");

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.ShouldContainHeader("Upload-Offset", "0");
            response.ShouldContainHeader("Upload-Length", "100");
        }
    }
}
