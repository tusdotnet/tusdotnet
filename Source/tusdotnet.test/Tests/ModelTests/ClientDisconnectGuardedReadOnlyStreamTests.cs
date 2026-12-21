using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Shouldly;
using tusdotnet.Helpers;
using tusdotnet.Models;
using tusdotnet.test.Data;
using tusdotnet.test.Helpers.Streams;
using Xunit;

namespace tusdotnet.test.Tests.ModelTests
{
    public class ClientDisconnectGuardedReadOnlyStreamTests
    {
        [Theory]
        [InlineData(ClientDisconnectKind.IOException)]
        [InlineData(ClientDisconnectKind.DerivedIOException)]
        public async Task ReadAsync_Treats_Transport_Errors_As_Disconnect(ClientDisconnectKind kind)
        {
            var cts = new CancellationTokenSource();
            var guard = new ClientDisconnectGuardWithTimeout(TimeSpan.FromSeconds(60), cts.Token);
            var stream = new ClientDisconnectGuardedReadOnlyStream(
                new ThrowingStream(ClientDisconnectTestHelpers.CreateException(kind)),
                guard
            );

            (await stream.ReadAsync(new byte[10], 0, 10, cts.Token)).ShouldBe(0);
        }

        [Fact]
        public async Task ReadAsync_Returns_Zero_On_Subsequent_Reads_After_Disconnect()
        {
            var cts = new CancellationTokenSource();
            var guard = new ClientDisconnectGuardWithTimeout(TimeSpan.FromSeconds(60), cts.Token);
            var stream = new ClientDisconnectGuardedReadOnlyStream(
                new ThrowingStream(new IOException("Connection reset by peer")),
                guard
            );

            (await stream.ReadAsync(new byte[10], 0, 10, guard.GuardedToken)).ShouldBe(0);
            (await stream.ReadAsync(new byte[10], 0, 10, guard.GuardedToken)).ShouldBe(0);
        }

        [Fact]
        public void Dispose_Does_Not_Dispose_The_Backing_Stream()
        {
            var backing = new MemoryStream(new byte[1]);
            var cts = new CancellationTokenSource();
            var guard = new ClientDisconnectGuardWithTimeout(TimeSpan.FromSeconds(60), cts.Token);

            new ClientDisconnectGuardedReadOnlyStream(backing, guard).Dispose();

            backing.CanRead.ShouldBeTrue();
        }
    }
}
