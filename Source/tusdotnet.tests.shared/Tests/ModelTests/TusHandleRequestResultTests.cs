#if NETCOREAPP3_1_OR_GREATER
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using Shouldly;
using tusdotnet.Adapters;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using Xunit;

namespace tusdotnet.test.Tests.ModelTests
{
    public class TusHandleRequestResultTests
    {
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
