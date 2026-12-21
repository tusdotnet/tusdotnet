#if pipelines

using System;
using System.Buffers;
using System.IO.Pipelines;
using System.Threading;
using System.Threading.Tasks;

namespace tusdotnet.test.Helpers.PipeReaders
{
    /// <summary>
    /// A read that only completes when <see cref="Fail"/> is called, so tests can cancel both
    /// tokens while the read is pending and then have the operation throw with both already
    /// cancelled.
    /// </summary>
    internal sealed class ControlledPipeReader : PipeReader
    {
        private readonly TaskCompletionSource<bool> _readStarted = new();
        private readonly TaskCompletionSource<bool> _fail = new();

        public Task WaitForReadAsync() => _readStarted.Task;

        public void Fail() => _fail.TrySetResult(true);

        public override async ValueTask<ReadResult> ReadAsync(
            CancellationToken cancellationToken = default
        )
        {
            _readStarted.TrySetResult(true);
            await _fail.Task;
            throw new OperationCanceledException(cancellationToken);
        }

        public override bool TryRead(out ReadResult result) => throw new NotSupportedException();

        public override void AdvanceTo(SequencePosition consumed) { }

        public override void AdvanceTo(SequencePosition consumed, SequencePosition examined) { }

        public override void CancelPendingRead() { }

        public override void Complete(Exception exception = null) { }
    }
}

#endif
