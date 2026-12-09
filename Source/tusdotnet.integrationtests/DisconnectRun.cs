using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using tusdotnet.Helpers;
using tusdotnet.Models.PipeReaders;

namespace tusdotnet.integrationtests
{
    /// <summary>
    /// One disconnect run. Created before the client starts so the endpoint cannot race ahead.
    /// </summary>
    internal sealed class DisconnectRun
    {
        public string RunId { get; set; }

        public TaskCompletionSource<bool> DataBuffered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<long> Drained { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public long RstAfterBytes { get; set; }

        public long BytesReadAtRst { get; set; }

        public long UnconsumedAtRst { get; set; }

        public bool ObservedCancel { get; set; }

        /// <summary>True when the store was called through <c>ITusPipelineStore</c>.</summary>
        public bool UsedPipeline { get; set; }

        public Exception RecordedException { get; set; }

        public long Persisted { get; set; }

        public byte[] PersistedBytes { get; set; }

        private readonly MemoryStream _buffer = new();

        public void Write(System.Buffers.ReadOnlySequence<byte> sequence)
        {
            foreach (var segment in sequence)
            {
                _buffer.Write(segment.Span);
            }
        }

        public byte[] Snapshot() => _buffer.ToArray();
    }
}
