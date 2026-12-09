using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace tusdotnet.integrationtests
{
    /// <summary>
    /// End-to-end disconnect tests against a real Kestrel over raw TCP with a synchronized RST.
    /// These are not part of the fast unit test pass; run them explicitly:
    ///   dotnet test Source/tusdotnet.integrationtests/tusdotnet.integrationtests.csproj
    /// On master these are expected to be red: they reproduce the disconnect bug (data loss /
    /// exception) that the guard and the owned-pipe rewrite fix.
    /// </summary>
    public sealed class ClientDisconnectTests : IAsyncLifetime
    {
        private DisconnectHarness _harness;
        private DisconnectClient _client;

        public async Task InitializeAsync()
        {
            _harness = await DisconnectHarness.StartAsync();
            _client = new DisconnectClient(_harness.BaseAddress);
        }

        public async Task DisposeAsync()
        {
            _client.Dispose();
            await _harness.DisposeAsync();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task Reset_While_Data_Is_Buffered_Does_Not_Lose_Data_Or_Throw()
        {
            var payload = CreatePayload(256 * 1024);
            var rstAfter = 20 * 1024;

            var run = _harness.CreateRun(rstAfter);
            await _client.UploadPipeAndResetAsync(run, payload);

            run.RecordedException.ShouldBeNull();
            _harness.Errors.ShouldBeEmpty();
            run.PersistedBytes.ShouldBe(payload.Take((int)run.Persisted).ToArray());
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task Stream_Variant_Reset_Does_Not_Lose_Data_Or_Throw()
        {
            var payload = CreatePayload(256 * 1024);
            var run = _harness.CreateRun(20 * 1024);
            await _client.UploadStreamAndResetAsync(run, payload);

            run.RecordedException.ShouldBeNull();
            _harness.Errors.ShouldBeEmpty();

            run.Persisted.ShouldBeGreaterThan(0);
            run.PersistedBytes.ShouldBe(payload.Take((int)run.Persisted).ToArray());
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EndToEnd_Reset_Through_Tus_Middleware_Does_Not_Lose_Data_Or_Throw()
        {
            var payload = CreatePayload(256 * 1024);
            var run = _harness.CreateRun(20 * 1024);
            _harness.TusRun = run;

            await _client.UploadThroughTusAndResetAsync(run, payload);

            run.RecordedException.ShouldBeNull();
            _harness.Errors.ShouldBeEmpty();

            // The RST must arrive while data is buffered but not yet consumed, otherwise the
            // test does not exercise the path that loses data.
            run.UsedPipeline.ShouldBeTrue();
            run.ObservedCancel.ShouldBeTrue();
            run.BytesReadAtRst.ShouldBeGreaterThan(0);
            run.UnconsumedAtRst.ShouldBeGreaterThan(0);

            run.Persisted.ShouldBe(run.BytesReadAtRst);
            run.Persisted.ShouldBeGreaterThanOrEqualTo(run.UnconsumedAtRst);
            run.PersistedBytes.ShouldBe(payload.Take((int)run.Persisted).ToArray());
        }

        private static byte[] CreatePayload(int length)
        {
            var buffer = new byte[length];
            for (var i = 0; i < buffer.Length; i++)
            {
                buffer[i] = (byte)(i % 251);
            }

            return buffer;
        }
    }
}
