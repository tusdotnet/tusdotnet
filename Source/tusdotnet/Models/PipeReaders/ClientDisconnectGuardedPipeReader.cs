#if pipelines

using System;
using System.Buffers;
using System.IO.Pipelines;
using System.Threading;
using System.Threading.Tasks;
using tusdotnet.Helpers;

namespace tusdotnet.Models.PipeReaders
{
    internal class ClientDisconnectGuardedPipeReader : PipeReader, IDecorator<PipeReader>
    {
        // _unconsumedBuffer tracks the portion of the last ReadAsync buffer that the caller has not yet consumed
        // (i.e. not yet passed as the `consumed` argument to AdvanceTo).
        //
        // This is needed because if the client disconnects while the caller is in the middle of
        // a read loop using the AdvanceTo(consumed: start, examined: end) pattern, the next
        // ReadAsync will throw and the backing PipeReader will never return the already-buffered
        // data. We therefore serve that data from here instead of returning an empty sequence.
        //
        // Disconnect handling:
        // The buffer is a slice into the Pipe's MemoryPool<byte> segments. On disconnect the
        // backing reader can hand back an empty slice (start == end) whose positions still point
        // into a segment that has since been consumed/recycled. Such a slice is IsEmpty, but
        // enumerating or advancing it throws ArgumentOutOfRangeException because the positions
        // are stale. UnconsumedOrEmpty normalizes that case to the canonical
        // ReadOnlySequence<byte>.Empty so callers can enumerate it safely.
        //
        // _unconsumedBuffer is a struct (ReadOnlySequence<byte>) that holds references into
        // Kestrel's pipe buffers. The wrapper does not need to call Complete() itself; there is no
        // memory leak from holding _unconsumedBuffer, as the struct is collected with this instance
        // and holds no finalizer or unmanaged resources.
        //
        // Relevant runtime source:
        //   Pipe.CompletePipe:  https://source.dot.net/#System.IO.Pipelines/System/IO/Pipelines/Pipe.cs,983
        //   Pipe.AdvanceReader: https://source.dot.net/#System.IO.Pipelines/System/IO/Pipelines/Pipe.cs,558

        private readonly PipeReader _backingReader;
        private readonly ClientDisconnectGuardWithTimeout _clientDisconnectGuard;
        private ReadOnlySequence<byte> _unconsumedBuffer = new();

        public ClientDisconnectGuardedPipeReader(
            PipeReader backingReader,
            ClientDisconnectGuardWithTimeout clientDisconnectGuard
        )
        {
            _backingReader = backingReader;
            _clientDisconnectGuard = clientDisconnectGuard;
        }

        PipeReader IDecorator<PipeReader>.Decorated => _backingReader;

        public override void AdvanceTo(SequencePosition consumed)
        {
            if (!_unconsumedBuffer.IsEmpty)
            {
                _unconsumedBuffer = _unconsumedBuffer.Slice(consumed);
            }

            _clientDisconnectGuard.Execute<(PipeReader reader, SequencePosition pos)>(
                state: (_backingReader, consumed),
                operation: static s => s.reader.AdvanceTo(s.pos),
                _clientDisconnectGuard.GuardedToken
            );
        }

        public override void AdvanceTo(SequencePosition consumed, SequencePosition examined)
        {
            if (!_unconsumedBuffer.IsEmpty)
            {
                _unconsumedBuffer = _unconsumedBuffer.Slice(consumed);
            }

            _clientDisconnectGuard.Execute<(
                PipeReader reader,
                SequencePosition consumed,
                SequencePosition examined
            )>(
                state: (_backingReader, consumed, examined),
                operation: static s => s.reader.AdvanceTo(s.consumed, s.examined),
                _clientDisconnectGuard.GuardedToken
            );
        }

        public override void CancelPendingRead()
        {
            _clientDisconnectGuard.Execute(
                state: _backingReader,
                operation: static reader => reader.CancelPendingRead(),
                _clientDisconnectGuard.GuardedToken
            );
        }

        public override void Complete(Exception exception = null)
        {
            _unconsumedBuffer = new();

            _clientDisconnectGuard.Execute(
                state: (reader: _backingReader, exception),
                operation: static s => s.reader.Complete(s.exception),
                _clientDisconnectGuard.GuardedToken
            );
        }

        public override async ValueTask<ReadResult> ReadAsync(
            CancellationToken cancellationToken = default
        )
        {
            var readResult = await _clientDisconnectGuard.ExecuteValueTask(
                state: this,
                operation: static (self, ct) => self._backingReader.ReadAsync(ct),
                getDefaultValue: static self => new ReadResult(
                    UnconsumedOrEmpty(self),
                    isCanceled: true,
                    isCompleted: false
                ),
                guardedToken: cancellationToken
            );

            _unconsumedBuffer = readResult.Buffer;

            return readResult;
        }

        public override bool TryRead(out ReadResult result)
        {
            var (disconnected, hasData, capturedResult) = _clientDisconnectGuard.Execute(
                state: _backingReader,
                operation: static reader =>
                {
                    var hasData = reader.TryRead(out var r);
                    return (disconnected: false, hasData, r);
                },
                getDefaultValue: static _ =>
                {
                    return (disconnected: true, hasData: false, default(ReadResult));
                },
                _clientDisconnectGuard.GuardedToken
            );

            if (disconnected)
            {
                result = new ReadResult(
                    UnconsumedOrEmpty(this),
                    isCanceled: true,
                    isCompleted: false
                );
                _unconsumedBuffer = result.Buffer;
                return true;
            }

            if (!hasData)
            {
                result = default;
                return false;
            }

            _unconsumedBuffer = capturedResult.Buffer;
            result = capturedResult;
            return true;
        }

        private static ReadOnlySequence<byte> UnconsumedOrEmpty(
            ClientDisconnectGuardedPipeReader self
        )
        {
            // On disconnect the backing reader can return an empty slice of a segment that has
            // already been consumed and recycled. The slice is IsEmpty but its positions are
            // stale, so enumerating or advancing it throws. Return the canonical empty sequence in
            // that case so callers can enumerate it safely.
            return self._unconsumedBuffer.IsEmpty
                ? ReadOnlySequence<byte>.Empty
                : self._unconsumedBuffer;
        }
    }
}

#endif
