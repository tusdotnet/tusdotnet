#if pipelines

using System;
using System.Buffers;
using System.IO;
using System.IO.Pipelines;
using System.Threading;
using System.Threading.Tasks;

namespace tusdotnet.test.Helpers.PipeReaders
{
    internal sealed class EmptySequenceThenThrowingPipeReader : PipeReader
    {
        private readonly ReadOnlySequence<byte> _firstBuffer;
        private int _readCount;

        internal EmptySequenceThenThrowingPipeReader(ReadOnlySequence<byte> firstBuffer) =>
            _firstBuffer = firstBuffer;

        public override ValueTask<ReadResult> ReadAsync(
            CancellationToken cancellationToken = default
        )
        {
            if (_readCount++ == 0)
            {
                return new ValueTask<ReadResult>(
                    new ReadResult(_firstBuffer, isCanceled: false, isCompleted: false)
                );
            }

            return new ValueTask<ReadResult>(
                Task.FromException<ReadResult>(new IOException("Connection reset by peer"))
            );
        }

        public override bool TryRead(out ReadResult result)
        {
            if (_readCount++ == 0)
            {
                result = new ReadResult(_firstBuffer, isCanceled: false, isCompleted: false);
                return true;
            }

            throw new IOException("Connection reset by peer");
        }

        public override void AdvanceTo(SequencePosition consumed) { }

        public override void AdvanceTo(SequencePosition consumed, SequencePosition examined) { }

        public override void CancelPendingRead() { }

        public override void Complete(Exception exception = null) { }
    }
}

#endif
