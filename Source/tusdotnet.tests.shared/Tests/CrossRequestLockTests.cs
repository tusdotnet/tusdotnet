using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using Shouldly;
using tusdotnet.Interfaces;
using tusdotnet.test.Extensions;
using Xunit;

namespace tusdotnet.test.Tests
{
    /// <summary>
    /// Tests that DELETE and PATCH requests for the same file cannot happen at the same time.
    /// </summary>
    public class CrossRequestLockTests
    {
        [Fact]
        public async Task Returns_423_Locked_For_A_Patch_Request_If_A_Delete_Is_Ongoing()
        {
            var fileId = Guid.NewGuid().ToString();

            var deleteStarted = new TaskCompletionSource<bool>();
            var completeDelete = new TaskCompletionSource<bool>();
            var store = Substitute.For<ITusStore, ITusTerminationStore>();
            store.FileExistAsync(fileId, Arg.Any<CancellationToken>()).Returns(true);
            ((ITusTerminationStore)store)
                .DeleteFileAsync(fileId, Arg.Any<CancellationToken>())
                .Returns(async _ =>
                {
                    deleteStarted.TrySetResult(true);
                    await completeDelete.Task;
                });

            using var server = TestServerFactory.Create(store);

            var deleteRequest = server
                .CreateRequest($"/files/{fileId}")
                .AddTusResumableHeader()
                .SendAsync("DELETE");

            await deleteStarted.Task;

            var patchRequest = server
                .CreateRequest($"/files/{fileId}")
                .AddBody()
                .AddHeader("Upload-Offset", "0")
                .AddTusResumableHeader()
                .SendAsync("PATCH");

            var patchResponse = await patchRequest;
            patchResponse.StatusCode.ShouldBe((HttpStatusCode)423);
            completeDelete.TrySetResult(true);

            var deleteResponse = await deleteRequest;
            deleteResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        [Fact]
        public async Task Returns_423_Locked_For_A_Delete_Request_If_A_Patch_Is_Ongoing()
        {
            var fileId = Guid.NewGuid().ToString();
            var patchStarted = new TaskCompletionSource<bool>();
            var completePatch = new TaskCompletionSource<bool>();
            var store = Substitute.For<ITusStore, ITusTerminationStore>();
            store.FileExistAsync(fileId, Arg.Any<CancellationToken>()).Returns(true);
            store.GetUploadOffsetAsync(fileId, Arg.Any<CancellationToken>()).Returns(0);
            store.GetUploadLengthAsync(fileId, Arg.Any<CancellationToken>()).Returns(10);
            store
                .AppendDataAsync(fileId, Arg.Any<Stream>(), Arg.Any<CancellationToken>())
                .Returns(async _ =>
                {
                    patchStarted.TrySetResult(true);
                    await completePatch.Task;
                    return 3L;
                });
            ((ITusTerminationStore)store)
                .DeleteFileAsync(fileId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(0));

            using var server = TestServerFactory.Create(store);

            var patchRequest = server
                .CreateRequest($"/files/{fileId}")
                .AddBody()
                .AddHeader("Upload-Offset", "0")
                .AddTusResumableHeader()
                .SendAsync("PATCH");

            await patchStarted.Task;

            var deleteRequest = server
                .CreateRequest($"/files/{fileId}")
                .AddTusResumableHeader()
                .SendAsync("DELETE");

            var deleteResponse = await deleteRequest;
            deleteResponse.StatusCode.ShouldBe((HttpStatusCode)423);
            completePatch.TrySetResult(true);

            var patchResponse = await patchRequest;
            patchResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
    }
}
