#if pipelines

using System;
using System.Buffers;
using System.IO.Pipelines;
using System.Threading;
using System.Threading.Tasks;

namespace tusdotnet.test.Helpers.PipeReaders
{
    /// <summary>
    /// A pipe reader that throws a configurable exception from ReadAsync, TryRead and/or
    /// Complete. It is used instead of NSubstitute as ValueTask-returning members are awkward
    /// to fake and because a real class makes the intent of each test explicit.
    /// </summary>
    internal sealed class ThrowingPipeReader : PipeReader
    {
        private readonly Exception _readException;
        private readonly Exception _tryReadException;
        private readonly Exception _completeException;

        internal ThrowingPipeReader(
            Exception readException = null,
            Exception tryReadException = null,
            Exception completeException = null
        )
        {
            _readException = readException;
            _tryReadException = tryReadException;
            _completeException = completeException;
        }

        public override ValueTask<ReadResult> ReadAsync(
            CancellationToken cancellationToken = default
        )
        {
            if (_readException != null)
            {
                return new ValueTask<ReadResult>(Task.FromException<ReadResult>(_readException));
            }

            return new ValueTask<ReadResult>(
                new ReadResult(ReadOnlySequence<byte>.Empty, isCanceled: false, isCompleted: true)
            );
        }

        public override bool TryRead(out ReadResult result)
        {
            if (_tryReadException != null)
            {
                throw _tryReadException;
            }

            result = new ReadResult(
                ReadOnlySequence<byte>.Empty,
                isCanceled: false,
                isCompleted: true
            );
            return true;
        }

        public override void AdvanceTo(SequencePosition consumed) { }

        public override void AdvanceTo(SequencePosition consumed, SequencePosition examined) { }

        public override void CancelPendingRead() { }

        public override void Complete(Exception exception = null)
        {
            if (_completeException != null)
            {
                throw _completeException;
            }
        }
    }
}

#endif
