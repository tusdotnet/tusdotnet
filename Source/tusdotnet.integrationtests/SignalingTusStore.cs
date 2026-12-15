using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Threading;
using System.Threading.Tasks;
using tusdotnet.Interfaces;

namespace tusdotnet.integrationtests
{
    /// <summary>
    /// In-memory store wired into the real tusdotnet middleware. It reads the request body the
    /// same way <c>TusDiskStore</c> does (examine-only below the write threshold, consume above)
    /// and signals the shared <see cref="DisconnectRun"/> so the raw TCP client can cut the
    /// connection at the right moment.
    /// <para>
    /// The store lives for the whole harness, because the tus configuration factory is invoked per
    /// request. State is kept per file id so a PATCH sees the upload length set by the POST.
    /// </para>
    /// </summary>
    internal sealed class SignalingTusStore : ITusPipelineStore, ITusCreationStore
    {
        private readonly Func<DisconnectRun> _runProvider;
        private readonly ConcurrentDictionary<string, FileState> _files = new();

        internal SignalingTusStore(Func<DisconnectRun> runProvider) => _runProvider = runProvider;

        private FileState GetState(string fileId)
        {
            if (!_files.TryGetValue(fileId, out var state))
            {
                throw new InvalidOperationException($"Unknown file {fileId}.");
            }

            return state;
        }

        public Task<string> CreateFileAsync(
            long uploadLength,
            string metadata,
            CancellationToken ct
        )
        {
            var fileId = Guid.NewGuid().ToString("N");
            _files[fileId] = new FileState(_runProvider(), uploadLength);
            return Task.FromResult(fileId);
        }

        public Task<string> GetUploadMetadataAsync(string fileId, CancellationToken ct) =>
            Task.FromResult<string>(null);

        public Task<bool> FileExistAsync(string fileId, CancellationToken ct) =>
            Task.FromResult(_files.ContainsKey(fileId));

        public Task<long?> GetUploadLengthAsync(string fileId, CancellationToken ct) =>
            Task.FromResult<long?>(GetState(fileId).UploadLength);

        public Task<long> GetUploadOffsetAsync(string fileId, CancellationToken ct) =>
            Task.FromResult(GetState(fileId).Persisted);

        public async Task<long> AppendDataAsync(string fileId, Stream stream, CancellationToken ct)
        {
            var state = GetState(fileId);
            var buffer = new byte[16 * 1024];
            var total = 0L;
            try
            {
                while (true)
                {
                    var read = await stream.ReadAsync(buffer, 0, buffer.Length, ct);

                    if (ct.IsCancellationRequested)
                    {
                        // Same detection as TusDiskStore: cancelled while the read was in flight.
                        MarkDisconnect(state.Run, guardedTokenCancelled: true);
                    }

                    if (read == 0)
                    {
                        // The body is declared ten times larger than what the client sends, so
                        // a zero read means the client stopped sending (or closed its side).
                        // The stream has no unconsumed buffer: everything it returned is already
                        // persisted, and the guard turns both a read timeout and an aborted
                        // transport into this zero read instead of throwing.
                        MarkDisconnect(
                            state.Run,
                            guardedTokenCancelled: ct.IsCancellationRequested
                        );
                        break;
                    }

                    state.Append(new ReadOnlySequence<byte>(buffer, 0, read));
                    total += read;
                    state.Run.Received = total;

                    if (
                        Signal(state, total, flushed: total)
                        && state.Run.Kind == DisconnectKind.Reset
                    )
                    {
                        // Same as the pipe reader below: stop consuming and wait for the RST so
                        // it cannot arrive after the upload has already completed.
                        await WaitForDisconnectAsync(state.Run, ct);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                state.Run.RecordedException ??= ex;
            }
            finally
            {
                Finish(state, total);
            }

            return total;
        }

        public async Task<long> AppendDataAsync(
            string fileId,
            PipeReader reader,
            CancellationToken ct
        )
        {
            var state = GetState(fileId);
            state.Run.UsedPipeline = true;
            var persisted = 0L;
            var latestFlushed = false;
            var holdBuffer = false;
            ReadResult result = default;

            try
            {
                while (!(ct.IsCancellationRequested || result.IsCanceled || result.IsCompleted))
                {
                    result = await reader.ReadAsync(ct);

                    // persisted + unconsumed is everything the client has sent so far. Tracked
                    // separately from what gets persisted so the tests can prove that no read
                    // data was dropped.
                    state.Run.Received = Math.Max(
                        state.Run.Received,
                        persisted + result.Buffer.Length
                    );

                    // Same detection as TusDiskStore: the token is cancelled once Kestrel aborts
                    // the request, and result.IsCanceled is set when the guard swallows a
                    // disconnect or its own read timeout.
                    if (ct.IsCancellationRequested || result.IsCanceled)
                    {
                        MarkDisconnect(
                            state.Run,
                            guardedTokenCancelled: ct.IsCancellationRequested
                        );
                    }

                    // Check the threshold BEFORE consuming anything. Otherwise a single large
                    // read could consume the whole buffer and the RST would arrive with nothing
                    // unconsumed, letting the test pass for the wrong reason.
                    if (
                        !state.Run.DataBuffered.Task.IsCompleted
                        && persisted + result.Buffer.Length >= state.Run.RstAfterBytes
                    )
                    {
                        Signal(state, persisted + result.Buffer.Length, persisted);

                        // Examine but do not consume: exactly the state TusDiskStore is in below
                        // its 50 KB write buffer. The data stays in the buffer when the client
                        // goes away.
                        reader.AdvanceTo(result.Buffer.Start, result.Buffer.End);
                        latestFlushed = false;

                        if (state.Run.Kind != DisconnectKind.Reset)
                        {
                            // Timeout and half-close keep reading. The client either goes silent
                            // until ClientReadTimeout fires or closes its side, and the guard
                            // hands the still-unconsumed buffer back as a canceled read.
                            // A timeout must find data in that buffer, so the store stays
                            // examine-only from here on: what the guard returns is then exactly
                            // what gets persisted, which is the behavior under test.
                            holdBuffer = state.Run.Kind == DisconnectKind.Timeout;
                            continue;
                        }

                        await WaitForDisconnectAsync(state.Run, ct);

                        // Kestrel has aborted the connection. The real store is normally
                        // already inside ReadAsync when this happens; probe the transport once
                        // with an un-cancelled token to surface the reset the same way it does
                        // before RequestAborted has propagated to the caller.
                        try
                        {
                            var probe = await reader.ReadAsync(CancellationToken.None);
                            if (!probe.Buffer.IsEmpty)
                            {
                                result = probe;
                            }
                        }
                        catch (Exception ex)
                        {
                            state.Run.RecordedException ??= ex;
                        }

                        break;
                    }

                    if (holdBuffer)
                    {
                        // Stay examine-only so the data is still unconsumed when the read times
                        // out.
                        reader.AdvanceTo(result.Buffer.Start, result.Buffer.End);
                        latestFlushed = false;
                        continue;
                    }

                    // Advance like TusDiskStore does: above the write threshold the data is
                    // consumed, below it it is only examined and stays in the buffer.
                    if (result.Buffer.Length >= DisconnectHarness.WriteThreshold)
                    {
                        state.Append(result.Buffer);
                        persisted += result.Buffer.Length;
                        reader.AdvanceTo(result.Buffer.End);
                        latestFlushed = true;
                    }
                    else
                    {
                        reader.AdvanceTo(result.Buffer.Start, result.Buffer.End);
                        latestFlushed = false;
                    }
                }

                if (ct.IsCancellationRequested)
                {
                    // The request can abort between two reads, in which case the loop above ends
                    // before it can observe it.
                    MarkDisconnect(state.Run, guardedTokenCancelled: true);
                }

                if (!latestFlushed && result.Buffer.Length > 0)
                {
                    // Whatever the guard handed back is still owned by us, so it must be
                    // persisted instead of dropped. This is the data _unconsumedBuffer protects.
                    state.Append(result.Buffer);
                    persisted += result.Buffer.Length;
                }

                // Same as TusDiskStore.AppendDataAsync: the store completes the reader it was given.
                await reader.CompleteAsync();
            }
            catch (Exception ex)
            {
                state.Run.RecordedException ??= ex;
            }
            finally
            {
                Finish(state, persisted);
            }

            return persisted;
        }

        /// <summary>
        /// Signals <see cref="DisconnectRun.DataBuffered"/> once the threshold is reached so the
        /// client can cut the connection. Returns true if this call reached the threshold.
        /// </summary>
        private static bool Signal(FileState state, long readTotal, long flushed)
        {
            var run = state.Run;

            if (run.DataBuffered.Task.IsCompleted || readTotal < run.RstAfterBytes)
            {
                return false;
            }

            run.BytesReadAtRst = readTotal;
            run.FlushedAtRst = flushed;
            run.UnconsumedAtRst = readTotal - flushed;
            run.DataBuffered.TrySetResult(true);
            return true;
        }

        private static async Task WaitForDisconnectAsync(DisconnectRun run, CancellationToken ct)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                // The guarded token is linked to RequestAborted, so this wait can only be
                // cancelled by the client going away.
                MarkDisconnect(run, guardedTokenCancelled: true);
            }
        }

        /// <summary>
        /// Records that the store stopped reading before the whole body arrived.
        /// <para>
        /// The guard cancels its token both when ClientReadTimeout fires and when Kestrel aborts
        /// the request. Kestrel's abort also cancels RequestAborted, so a cancelled guarded
        /// token combined with a live RequestAborted is what identifies a read timeout.
        /// </para>
        /// </summary>
        private static void MarkDisconnect(DisconnectRun run, bool guardedTokenCancelled)
        {
            if (run.Kind == DisconnectKind.None)
            {
                // Normal end of body: the client sent exactly Content-Length bytes.
                return;
            }

            run.ObservedCancel = true;
            run.ObservedTimeout =
                guardedTokenCancelled && !run.RequestAborted.IsCancellationRequested;
        }

        private static void Finish(FileState state, long total)
        {
            state.Persisted = total;
            state.Run.Persisted = total;
            state.Run.PersistedBytes = state.Bytes.ToArray();
            state.Run.Drained.TrySetResult(total);
        }

        private sealed class FileState
        {
            internal FileState(DisconnectRun run, long uploadLength)
            {
                Run = run;
                UploadLength = uploadLength;
            }

            internal DisconnectRun Run { get; }

            internal long UploadLength { get; }

            internal long Persisted { get; set; }

            internal List<byte> Bytes { get; } = new();

            internal void Append(ReadOnlySequence<byte> sequence)
            {
                foreach (var segment in sequence)
                {
                    Bytes.AddRange(segment.ToArray());
                }
            }
        }
    }
}
