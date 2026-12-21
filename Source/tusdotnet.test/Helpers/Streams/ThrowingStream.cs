using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using tusdotnet.Models;

namespace tusdotnet.test.Helpers.Streams
{
    internal sealed class ThrowingStream : ReadOnlyStream
    {
        private readonly Exception _exception;

        internal ThrowingStream(Exception exception)
            : base(Stream.Null) => _exception = exception;

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) => throw _exception;
    }
}
