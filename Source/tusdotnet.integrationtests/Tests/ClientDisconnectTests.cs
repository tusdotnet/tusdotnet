using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace tusdotnet.integrationtests.Tests
{
    /// <summary>
    /// End-to-end disconnect tests against a real Kestrel over raw TCP. Each test drives the real
    /// tusdotnet middleware into <see cref="SignalingTusStore"/>, which reads the body the same way
    /// <c>TusDiskStore</c> does (examine-only below the write threshold, consume above), so
    /// <c>ClientDisconnectGuardedPipeReader</c> and <c>ClientDisconnectGuardedReadOnlyStream</c>
    /// are exercised together with every wrapper around them.
    /// <para>
    /// These are not part of the fast unit test pass; run them explicitly:
    ///   dotnet test Source/tusdotnet.integrationtests/tusdotnet.integrationtests.csproj
    /// </para>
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
        public async Task EndToEnd_Reset_Through_Tus_Pipeline_Does_Not_Lose_Data_Or_Throw()
        {
            var payload = CreatePayload(256 * 1024);
            var run = CreateRun(DisconnectKind.Reset);

            await _client.UploadAndResetAsync(run, payload);

            run.UsedPipeline.ShouldBeTrue();
            run.ObservedCancel.ShouldBeTrue();
            run.ObservedTimeout.ShouldBeFalse();
            run.BytesReadAtRst.ShouldBeGreaterThan(0);
            run.UnconsumedAtRst.ShouldBeGreaterThan(0);
            AssertCleanRun(run, payload);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EndToEnd_Reset_Through_Tus_Stream_Does_Not_Lose_Data_Or_Throw()
        {
            var payload = CreatePayload(256 * 1024);
            var run = CreateRun(DisconnectKind.Reset, usePipelines: false);

            await _client.UploadAndResetAsync(run, payload);

            run.UsedPipeline.ShouldBeFalse();
            run.ObservedCancel.ShouldBeTrue();
            run.ObservedTimeout.ShouldBeFalse();
            run.BytesReadAtRst.ShouldBeGreaterThan(0);

            // The stream wrapper has no unconsumed buffer: every byte it returns is persisted
            // before the next read starts.
            run.UnconsumedAtRst.ShouldBe(0);
            AssertCleanRun(run, payload);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EndToEnd_ReadTimeout_Through_Tus_Pipeline_Flushes_Unconsumed_Buffer()
        {
            var payload = CreatePayload(256 * 1024);
            var run = CreateRun(DisconnectKind.Timeout);
            run.ClientReadTimeout = TimeSpan.FromSeconds(1);

            await _client.UploadAndTimeoutAsync(run, payload);

            run.UsedPipeline.ShouldBeTrue();
            run.ObservedCancel.ShouldBeTrue();
            run.ObservedTimeout.ShouldBeTrue();
            run.UnconsumedAtRst.ShouldBeGreaterThan(0);

            // The store had only persisted FlushedAtRst bytes when the client went silent. The
            // rest is the buffer the guard kept in _unconsumedBuffer and handed back as a
            // canceled read instead of losing it.
            AssertCleanRun(run, payload, exact: false);
            run.Persisted.ShouldBeGreaterThan(run.FlushedAtRst);
            run.Persisted.ShouldBeGreaterThanOrEqualTo(run.BytesReadAtRst);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EndToEnd_ReadTimeout_Through_Tus_Stream_Does_Not_Lose_Data_Or_Throw()
        {
            var payload = CreatePayload(256 * 1024);
            var run = CreateRun(DisconnectKind.Timeout, usePipelines: false);
            run.ClientReadTimeout = TimeSpan.FromSeconds(1);

            await _client.UploadAndTimeoutAsync(run, payload);

            run.UsedPipeline.ShouldBeFalse();
            run.ObservedCancel.ShouldBeTrue();
            run.ObservedTimeout.ShouldBeTrue();
            run.UnconsumedAtRst.ShouldBe(0);
            AssertCleanRun(run, payload, exact: false);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EndToEnd_HalfClose_Through_Tus_Pipeline_Does_Not_Lose_Data_Or_Throw()
        {
            var payload = CreatePayload(256 * 1024);
            var run = CreateRun(DisconnectKind.HalfClose);

            await _client.UploadAndHalfCloseAsync(run, payload);

            run.UsedPipeline.ShouldBeTrue();
            run.ObservedCancel.ShouldBeTrue();

            // A FIN is a Kestrel abort, not a read timeout.
            run.ObservedTimeout.ShouldBeFalse();
            AssertCleanRun(run, payload, exact: false);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EndToEnd_HalfClose_Through_Tus_Stream_Does_Not_Lose_Data_Or_Throw()
        {
            var payload = CreatePayload(256 * 1024);
            var run = CreateRun(DisconnectKind.HalfClose, usePipelines: false);

            await _client.UploadAndHalfCloseAsync(run, payload);

            run.UsedPipeline.ShouldBeFalse();
            run.ObservedCancel.ShouldBeTrue();
            run.ObservedTimeout.ShouldBeFalse();
            AssertCleanRun(run, payload, exact: false);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EndToEnd_Complete_Upload_Through_Tus_Pipeline_Persists_All_Data()
        {
            var payload = CreatePayload(256 * 1024);
            var run = CreateRun(DisconnectKind.None);

            await _client.UploadCompletelyAsync(run, payload);

            run.UsedPipeline.ShouldBeTrue();
            run.ObservedCancel.ShouldBeFalse();
            run.ObservedTimeout.ShouldBeFalse();
            AssertCompleteUpload(run, payload);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EndToEnd_Complete_Upload_Through_Tus_Stream_Persists_All_Data()
        {
            var payload = CreatePayload(256 * 1024);
            var run = CreateRun(DisconnectKind.None, usePipelines: false);

            await _client.UploadCompletelyAsync(run, payload);

            run.UsedPipeline.ShouldBeFalse();
            run.ObservedCancel.ShouldBeFalse();
            run.ObservedTimeout.ShouldBeFalse();
            AssertCompleteUpload(run, payload);
        }

        private DisconnectRun CreateRun(DisconnectKind kind, bool usePipelines = true)
        {
            var run = new DisconnectRun
            {
                Kind = kind,
                UsePipelines = usePipelines,
                RstAfterBytes = 20 * 1024,
            };
            _harness.TusRun = run;
            return run;
        }

        private void AssertCleanRun(DisconnectRun run, byte[] payload, bool exact = true)
        {
            run.RecordedException.ShouldBeNull();
            _harness.Errors.ShouldBeEmpty();
            run.Persisted.ShouldBeGreaterThan(
                0,
                $"received={run.Received}, readAtRst={run.BytesReadAtRst}, "
                    + $"flushedAtRst={run.FlushedAtRst}, unconsumed={run.UnconsumedAtRst}, "
                    + $"timeout={run.ObservedTimeout}"
            );

            // The whole point of the guard: data that was read must never be dropped, even when
            // it was still sitting in the unconsumed buffer at the moment of the disconnect.
            run.Persisted.ShouldBe(
                run.Received,
                $"received={run.Received}, persisted={run.Persisted}, "
                    + $"readAtRst={run.BytesReadAtRst}, flushedAtRst={run.FlushedAtRst}, "
                    + $"unconsumed={run.UnconsumedAtRst}, timeout={run.ObservedTimeout}"
            );

            if (exact)
            {
                run.Persisted.ShouldBe(
                    run.BytesReadAtRst,
                    $"persisted={run.Persisted}, readAtRst={run.BytesReadAtRst}, "
                        + $"flushedAtRst={run.FlushedAtRst}, unconsumed={run.UnconsumedAtRst}, "
                        + $"timeout={run.ObservedTimeout}"
                );
            }

            run.Persisted.ShouldBeGreaterThan(run.BytesReadAtRst - 1);
            run.Persisted.ShouldBeGreaterThanOrEqualTo(run.UnconsumedAtRst);
            run.PersistedBytes.ShouldBe(payload.Take((int)run.Persisted).ToArray());
        }

        private void AssertCompleteUpload(DisconnectRun run, byte[] payload)
        {
            run.RecordedException.ShouldBeNull();
            _harness.Errors.ShouldBeEmpty();
            run.ResponseStatusCode.ShouldBe(204);
            run.ResponseUploadOffset.ShouldBe(payload.Length.ToString());
            run.Persisted.ShouldBe(payload.Length);
            run.Persisted.ShouldBe(run.Received);
            run.PersistedBytes.ShouldBe(payload);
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
