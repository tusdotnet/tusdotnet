using System;
using System.Threading;
using System.Threading.Tasks;

namespace tusdotnet.integrationtests
{
    internal enum DisconnectKind
    {
        /// <summary>The client sends the whole body and the upload completes normally.</summary>
        None,

        /// <summary>The client resets the connection (RST) once the server has buffered data.</summary>
        Reset,

        /// <summary>The client half-closes the connection (FIN) after sending the payload.</summary>
        HalfClose,

        /// <summary>
        /// The client stops sending without closing the connection. ClientReadTimeout must end
        /// the read.
        /// </summary>
        Timeout,
    }

    /// <summary>
    /// One disconnect run. Created before the client starts so the store cannot race ahead.
    /// </summary>
    internal sealed class DisconnectRun
    {
        public TaskCompletionSource<bool> DataBuffered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<long> Drained { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public DisconnectKind Kind { get; set; }

        /// <summary>Number of bytes read when <see cref="DataBuffered"/> was signaled.</summary>
        public long RstAfterBytes { get; set; }

        public long BytesReadAtRst { get; set; }

        /// <summary>Bytes that were already persisted when the threshold was reached.</summary>
        public long FlushedAtRst { get; set; }

        /// <summary>Bytes that were still in the reader's unconsumed buffer at the threshold.</summary>
        public long UnconsumedAtRst { get; set; }

        /// <summary>
        /// Bytes the store read from the client, including data that was still unconsumed when it
        /// stopped reading. Must equal <see cref="Persisted"/>: nothing that was read may be
        /// dropped.
        /// </summary>
        public long Received { get; set; }

        public bool ObservedCancel { get; set; }

        /// <summary>True when the cancellation came from ClientReadTimeout, not a disconnect.</summary>
        public bool ObservedTimeout { get; set; }

        /// <summary>
        /// The request token as handed out before tusdotnet replaces it with the guarded token.
        /// Used to tell a read timeout from a Kestrel abort.
        /// </summary>
        public CancellationToken RequestAborted { get; set; }

        public bool UsePipelines { get; set; } = true;

        public TimeSpan ClientReadTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>True when the store was called through <c>ITusPipelineStore</c>.</summary>
        public bool UsedPipeline { get; set; }

        public Exception RecordedException { get; set; }

        public long Persisted { get; set; }

        public byte[] PersistedBytes { get; set; }

        /// <summary>Status code of the PATCH response, set by the normal-upload tests.</summary>
        public int? ResponseStatusCode { get; set; }

        /// <summary>Upload-Offset of the PATCH response, set by the normal-upload tests.</summary>
        public string ResponseUploadOffset { get; set; }
    }
}
