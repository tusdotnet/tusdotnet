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
    /// and signals the shared <see cref="DisconnectRun"/> so the raw TCP client can RST at the
    /// right moment.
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

        public Task<string> CreateFileAsync(long uploadLength, string metadata, CancellationToken ct)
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
                    if (read == 0)
                    {
                        break;
                    }

                    state.Append(new ReadOnlySequence<byte>(buffer, 0, read));
                    total += read;
                    if (Signal(state, total, unconsumed: 0))
                    {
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

        public async Task<long> AppendDataAsync(string fileId, PipeReader reader, CancellationToken ct)
        {
            var state = GetState(fileId);
            state.Run.UsedPipeline = true;
            var persisted = 0L;
            var latestFlushed = false;
            ReadResult result = default;

            try
            {
                while (!(ct.IsCancellationRequested || result.IsCanceled || result.IsCompleted))
                {
                    result = await reader.ReadAsync(ct);

                    // Check the threshold BEFORE consuming anything. Otherwise a single large
                    // read could consume the whole buffer and the RST would arrive with nothing
                    // unconsumed, letting the test pass for the wrong reason.
                    if (
                        !state.Run.DataBuffered.Task.IsCompleted
                        && persisted + result.Buffer.Length >= state.Run.RstAfterBytes
                    )
                    {
                        Signal(state, persisted + result.Buffer.Length, result.Buffer.Length);

                        // Examine but do not consume: exactly the state TusDiskStore is in below
                        // its 50 KB write buffer. The data stays in the buffer when the RST hits.
                        reader.AdvanceTo(result.Buffer.Start, result.Buffer.End);
                        latestFlushed = false;

                        await WaitForDisconnectAsync(state.Run, ct);

                        // Kestrel has aborted the connection. The real store is normally already
                        // inside ReadAsync when this happens; probe the transport once with an
                        // un-cancelled token to surface the reset the same way it does before
                        // RequestAborted has propagated to the caller.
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

                if (!latestFlushed && result.Buffer.Length > 0)
                {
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
        /// client can reset the connection. Returns true if this call reached the threshold.
        /// </summary>
        private static bool Signal(FileState state, long readTotal, long unconsumed)
        {
            var run = state.Run;

            if (run.DataBuffered.Task.IsCompleted || readTotal < run.RstAfterBytes)
            {
                return false;
            }

            run.BytesReadAtRst = readTotal;
            run.UnconsumedAtRst = unconsumed;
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
                run.ObservedCancel = true;
            }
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
