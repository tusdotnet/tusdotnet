#if pipelines

using Shouldly;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tusdotnet.Helpers;
using tusdotnet.Models;
using tusdotnet.Models.PipeReaders;
using tusdotnet.test.Data;
using Xunit;

namespace tusdotnet.test.Tests.ModelTests
{
    public class ClientDisconnectGuardedPipeReaderTests
    {
        // In production, Context.CancellationToken == ClientDisconnectGuard.GuardedToken
        // (see ContextAdapter.cs: CancellationToken => ClientDisconnectGuard.GuardedToken).
        // The store always calls ReadAsync(Context.CancellationToken), so the guarded token
        // is what gets passed to the backing PipeReader.
        //
        // On a real Kestrel disconnect, two things happen concurrently:
        //   1. HttpContext.RequestAborted is cancelled (sets IsCancellationRequested = true)
        //   2. Kestrel calls Writer.Complete(exception) to signal EOF on the transport
        //
        // Both are needed to trigger Pipe.CompletePipe(), which is what actually returns the
        // pooled memory segments back to the MemoryPool:
        //   https://source.dot.net/#System.IO.Pipelines/System/IO/Pipelines/Pipe.cs,983
        //
        // Tests therefore always do both: cts.Cancel() + Writer.CompleteAsync().
        private static (
            ClientDisconnectGuardedPipeReader guardedReader,
            CancellationTokenSource cts
        ) CreateGuardedReader(PipeReader backingReader)
        {
            var cts = new CancellationTokenSource();
            var guard = new ClientDisconnectGuardWithTimeout(TimeSpan.FromSeconds(60), cts.Token);
            var guardedReader = new ClientDisconnectGuardedPipeReader(backingReader, guard);
            return (guardedReader, cts);
        }

        private static async Task<ReadResult> NextReadAsync(
            ClientDisconnectGuardedPipeReader reader,
            bool useTryRead,
            CancellationToken ct
        )
        {
            if (!useTryRead)
            {
                return await reader.ReadAsync(ct);
            }

            reader.TryRead(out var result).ShouldBeTrue();
            return result;
        }

        private static byte[] ReadAll(ReadOnlySequence<byte> sequence)
        {
            var bytes = new List<byte>();
            foreach (var memory in sequence)
            {
                bytes.AddRange(memory.ToArray());
            }

            return bytes.ToArray();
        }

        [Fact]
        public async Task ReadAsync_Returns_Unconsumed_Buffer_On_Disconnect_After_AdvanceToStartEnd()
        {
            var pipe = new Pipe();
            var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

            var originalData = Encoding.UTF8.GetBytes("ABCDEF");
            await pipe.Writer.WriteAsync(originalData);

            // First read — get data but do NOT consume any of it (simulate examine-only pattern)
            var firstResult = await guardedReader.ReadAsync(cts.Token);
            firstResult.Buffer.Length.ShouldBe(originalData.Length);
            guardedReader.AdvanceTo(firstResult.Buffer.Start, firstResult.Buffer.End);

            // Simulate Kestrel disconnect: cancel the request token and complete the writer with
            // an exception. The guard detects disconnect via either a cancelled token or a
            // connection-reset exception thrown by the backing reader.
            cts.Cancel();
            await pipe.Writer.CompleteAsync(new System.IO.IOException("Connection reset by peer"));

            // Act
            var fallbackResult = await guardedReader.ReadAsync(cts.Token);

            // Assert
            fallbackResult.IsCanceled.ShouldBeTrue();
            fallbackResult.Buffer.ToArray().ShouldBe(originalData);
        }

        [Fact]
        public async Task ReadAsync_Fallback_Buffer_Excludes_Consumed_Bytes()
        {
            var pipe = new Pipe();
            var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

            var originalData = Encoding.UTF8.GetBytes("ABCDEFGH");
            await pipe.Writer.WriteAsync(originalData);

            // First read — consume 3 bytes, examine all
            var firstResult = await guardedReader.ReadAsync(cts.Token);
            guardedReader.AdvanceTo(firstResult.Buffer.GetPosition(3), firstResult.Buffer.End);

            // Simulate disconnect
            cts.Cancel();
            await pipe.Writer.CompleteAsync(new System.IO.IOException("Connection reset by peer"));

            // Act
            var fallbackResult = await guardedReader.ReadAsync(cts.Token);

            // Assert — only the 5 unconsumed bytes should be returned
            fallbackResult.IsCanceled.ShouldBeTrue();
            fallbackResult.Buffer.ToArray().ShouldBe(Encoding.UTF8.GetBytes("DEFGH"));
        }

        [Fact]
        public async Task ReadAsync_Does_Not_Expose_Corrupted_Data_With_Pool_Churn_When_Disconnected()
        {
            var poisoningPool = new PoisoningMemoryPool();
            var pipe = new Pipe(new PipeOptions(pool: poisoningPool));
            var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

            var originalData = Encoding.UTF8.GetBytes("ORIGINAL_DATA");
            await pipe.Writer.WriteAsync(originalData);

            // Read but do not consume anything (examine-only)
            var firstResult = await guardedReader.ReadAsync(cts.Token);
            guardedReader.AdvanceTo(firstResult.Buffer.Start, firstResult.Buffer.End);

            // Simulate disconnect — Writer.Complete() triggers Pipe.CompletePipe() once the
            // reader is also completed, which is what actually returns segments to the pool.
            // If our code incorrectly called Reader.Complete() here, the memory would be
            // returned immediately and the churn below would overwrite it with 0xDE.
            cts.Cancel();
            await pipe.Writer.CompleteAsync(new System.IO.IOException("Connection reset by peer"));

            // Get the fallback buffer, then churn the pool aggressively with many other
            // pipes using the same poisoning pool. If memory was returned prematurely, the
            // churn pipes will rent the same blocks and overwrite them with 0xDE.
            var fallbackResult = await guardedReader.ReadAsync(cts.Token);

            var churnTasks = Enumerable
                .Range(0, 20)
                .Select(async _ =>
                {
                    var churnPipe = new Pipe(new PipeOptions(pool: poisoningPool));
                    var payload = new byte[originalData.Length * 4];
                    Array.Fill(payload, (byte)0xFF);
                    await churnPipe.Writer.WriteAsync(payload);
                    var result = await churnPipe.Reader.ReadAsync();
                    churnPipe.Reader.AdvanceTo(result.Buffer.End);
                    await churnPipe.Reader.CompleteAsync();
                    await churnPipe.Writer.CompleteAsync();
                });
            await Task.WhenAll(churnTasks);

            var bufferArray = fallbackResult.Buffer.ToArray();

            bufferArray.ShouldBe(originalData);
            bufferArray.ShouldNotContain((byte)0xDE);
            bufferArray.ShouldNotContain((byte)0xFF);
        }

        [Fact]
        public async Task Parallel_Flows_Do_Not_Corrupt_Fallback_Buffers()
        {
            // Each flow is independent (separate PipeReader per flow — PipeReader is not thread safe).
            // We verify that N concurrent flows each get exactly their own payload back after disconnect.
            const int flowCount = 10;

            var tasks = Enumerable
                .Range(0, flowCount)
                .Select(async i =>
                {
                    var poisoningPool = new PoisoningMemoryPool();
                    var pipe = new Pipe(new PipeOptions(pool: poisoningPool));
                    var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

                    var expectedData = Enumerable.Range(0, 16).Select(_ => (byte)(i + 1)).ToArray();
                    await pipe.Writer.WriteAsync(expectedData);

                    // Read, examine-only
                    var firstResult = await guardedReader.ReadAsync(cts.Token);
                    guardedReader.AdvanceTo(firstResult.Buffer.Start, firstResult.Buffer.End);

                    // Simulate disconnect
                    cts.Cancel();
                    await pipe.Writer.CompleteAsync(
                        new System.IO.IOException("Connection reset by peer")
                    );
                    var fallbackResult = await guardedReader.ReadAsync(cts.Token);

                    return (expected: expectedData, actual: fallbackResult.Buffer.ToArray());
                });

            var results = await Task.WhenAll(tasks);

            foreach (var (expected, actual) in results)
            {
                actual.ShouldBe(expected);
            }
        }

        [Fact]
        public async Task TryRead_Returns_Unconsumed_Buffer_On_Disconnect()
        {
            var pipe = new Pipe();
            var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

            var originalData = Encoding.UTF8.GetBytes("ABCDEF");
            await pipe.Writer.WriteAsync(originalData);

            guardedReader.TryRead(out var firstResult).ShouldBeTrue();
            firstResult.Buffer.Length.ShouldBe(originalData.Length);
            guardedReader.AdvanceTo(firstResult.Buffer.Start, firstResult.Buffer.End);

            cts.Cancel();
            await pipe.Writer.CompleteAsync(new System.IO.IOException("Connection reset by peer"));

            guardedReader.TryRead(out var fallbackResult).ShouldBeTrue();

            fallbackResult.IsCanceled.ShouldBeTrue();
            fallbackResult.Buffer.ToArray().ShouldBe(originalData);
        }

        [Fact]
        public async Task TryRead_Returns_False_When_No_Data_And_Not_Disconnected()
        {
            var pipe = new Pipe();
            var (guardedReader, _) = CreateGuardedReader(pipe.Reader);

            var hasData = guardedReader.TryRead(out var result);

            hasData.ShouldBeFalse();
            result.ShouldBe(default);

            await pipe.Writer.CompleteAsync();
            await guardedReader.CompleteAsync();
        }

        [Fact]
        public async Task ReadAsync_Fallback_Buffer_Tracks_Multiple_Partial_Consumes_Before_Disconnect()
        {
            var pipe = new Pipe();
            var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

            var originalData = Encoding.UTF8.GetBytes("ABCDEFGHIJKL");
            await pipe.Writer.WriteAsync(originalData);

            // First read: all 12 bytes arrive, consume 4 (ABCD), examine all
            var r1 = await guardedReader.ReadAsync(cts.Token);
            r1.Buffer.Length.ShouldBe(12);
            guardedReader.AdvanceTo(r1.Buffer.GetPosition(4), r1.Buffer.End);

            // Write more data to unblock the second ReadAsync
            await pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes("MNOP"));

            // Second read: 8 unconsumed + 4 new = 12 bytes, consume 4 (EFGH), examine all
            var r2 = await guardedReader.ReadAsync(cts.Token);
            r2.Buffer.Length.ShouldBe(12);
            guardedReader.AdvanceTo(r2.Buffer.GetPosition(4), r2.Buffer.End);

            // Disconnect with 8 bytes unconsumed (IJKLMNOP)
            cts.Cancel();
            await pipe.Writer.CompleteAsync(new System.IO.IOException("Connection reset by peer"));

            var fallbackResult = await guardedReader.ReadAsync(cts.Token);

            fallbackResult.IsCanceled.ShouldBeTrue();
            fallbackResult.Buffer.ToArray().ShouldBe(Encoding.UTF8.GetBytes("IJKLMNOP"));
        }

        [Fact]
        public async Task ReadAsync_Passes_Through_IsCompleted_On_Normal_EndOfStream()
        {
            var pipe = new Pipe();
            var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

            var originalData = Encoding.UTF8.GetBytes("HELLO");
            await pipe.Writer.WriteAsync(originalData);
            await pipe.Writer.CompleteAsync();

            var r1 = await guardedReader.ReadAsync(cts.Token);
            r1.IsCanceled.ShouldBeFalse();
            r1.Buffer.ToArray().ShouldBe(originalData);
            guardedReader.AdvanceTo(r1.Buffer.End);

            if (!r1.IsCompleted)
            {
                // Some runtimes defer IsCompleted to the next read
                var r2 = await guardedReader.ReadAsync(cts.Token);
                r2.IsCompleted.ShouldBeTrue();
                r2.IsCanceled.ShouldBeFalse();
                r2.Buffer.IsEmpty.ShouldBeTrue();
            }

            await guardedReader.CompleteAsync();
        }

        [Fact]
        public async Task Complete_Clears_UnconsumedBuffer_And_Does_Not_Throw_After_Disconnect()
        {
            var pipe = new Pipe();
            var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

            var originalData = Encoding.UTF8.GetBytes("ABCDEF");
            await pipe.Writer.WriteAsync(originalData);

            var firstResult = await guardedReader.ReadAsync(cts.Token);
            guardedReader.AdvanceTo(firstResult.Buffer.Start, firstResult.Buffer.End);

            cts.Cancel();
            await pipe.Writer.CompleteAsync(new System.IO.IOException("Connection reset by peer"));

            var fallbackResult = await guardedReader.ReadAsync(cts.Token);
            fallbackResult.IsCanceled.ShouldBeTrue();
            fallbackResult.Buffer.IsEmpty.ShouldBeFalse();

            await guardedReader.CompleteAsync();
        }

        [Theory]
        [InlineData(ClientDisconnectKind.IOException)]
        [InlineData(ClientDisconnectKind.DerivedIOException)]
        public async Task ReadAsync_Treats_Transport_Errors_As_Disconnect_Without_A_Cancelled_Token(
            ClientDisconnectKind kind
        )
        {
            var (guardedReader, cts) = CreateGuardedReader(
                new ThrowingPipeReader(
                    readException: ClientDisconnectTestHelpers.CreateException(kind)
                )
            );

            var result = await guardedReader.ReadAsync(cts.Token);

            result.IsCanceled.ShouldBeTrue();
        }

        [Theory]
        [InlineData(ClientDisconnectKind.IOException)]
        [InlineData(ClientDisconnectKind.DerivedIOException)]
        public void TryRead_Treats_Transport_Errors_As_Disconnect_Without_A_Cancelled_Token(
            ClientDisconnectKind kind
        )
        {
            var backingReader = new ThrowingPipeReader(
                tryReadException: ClientDisconnectTestHelpers.CreateException(kind)
            );
            var (guardedReader, _) = CreateGuardedReader(backingReader);

            guardedReader.TryRead(out ReadResult result).ShouldBeTrue();

            result.IsCanceled.ShouldBeTrue();
        }

        [Theory]
        [InlineData(ClientDisconnectKind.IOException)]
        [InlineData(ClientDisconnectKind.DerivedIOException)]
        public void Complete_Does_Not_Throw_When_The_Backing_Reader_Throws_A_Transport_Exception(
            ClientDisconnectKind kind
        )
        {
            // This is teardown: the body is finished and the client is already gone. There is no
            // data to rescue and nobody to report to, so the exception must not become an
            // application error nor bubble out of the store's AppendDataAsync.
            var backingReader = new ThrowingPipeReader(
                completeException: ClientDisconnectTestHelpers.CreateException(kind)
            );
            var (guardedReader, _) = CreateGuardedReader(backingReader);

            guardedReader.Complete();
        }

        [Theory]
        [InlineData(false, 4, "EF")]
        [InlineData(true, 2, "CDEF")]
        [InlineData(false, 6, "")]
        public async Task Fallback_Buffer_Survives_A_Recycled_Segment(
            bool useTryRead,
            int consumed,
            string expected
        )
        {
            var data = Encoding.UTF8.GetBytes("ABCDEF");
            var segment = new RecyclableSegment(data);
            var buffer = new ReadOnlySequence<byte>(segment, 0, segment, data.Length);
            var (reader, cts) = CreateGuardedReader(new ScriptedPipeReader(buffer));

            var first = await NextReadAsync(reader, useTryRead, cts.Token);
            reader.AdvanceTo(first.Buffer.GetPosition(consumed), first.Buffer.End);

            segment.Recycle();
            cts.Cancel();

            var fallback = await NextReadAsync(reader, useTryRead, cts.Token);

            fallback.IsCanceled.ShouldBeTrue();
            ReadAll(fallback.Buffer).ShouldBe(Encoding.UTF8.GetBytes(expected));
        }

        [Fact]
        public async Task ReadAsync_Fallback_Buffer_Does_Not_Reference_A_Recycled_Kestrel_Pipe_Segment()
        {
            // Same scenario, but using a real Pipe that is completed the way Kestrel completes
            // the request-body pipe on disconnect.
            var pipe = new Pipe();
            var (guardedReader, cts) = CreateGuardedReader(pipe.Reader);

            var data = Encoding.UTF8.GetBytes("ABCDEF");
            await pipe.Writer.WriteAsync(data);

            var firstResult = await guardedReader.ReadAsync(cts.Token);
            firstResult.Buffer.Length.ShouldBe(data.Length);

            // Leave the last two bytes unconsumed, like the store does when a buffer does not
            // cross its write-buffer threshold: AdvanceTo(start, end).
            guardedReader.AdvanceTo(firstResult.Buffer.GetPosition(4), firstResult.Buffer.End);

            // Kestrel owns the pipe: on disconnect it completes both sides and the pipe returns
            // its segments to the pool, resetting their memory.
            await pipe.Writer.CompleteAsync(
                new IOException("The client reset the request stream.")
            );
            pipe.Reader.Complete();

            cts.Cancel();

            var fallbackResult = await guardedReader.ReadAsync(cts.Token);

            fallbackResult.IsCanceled.ShouldBeTrue();

            fallbackResult.Buffer.ToArray().ShouldBe(Encoding.UTF8.GetBytes("EF"));
        }

        /// <summary>
        /// A pipe reader that throws a configurable exception from ReadAsync, TryRead and/or
        /// Complete. It is used instead of NSubstitute as ValueTask-returning members are awkward
        /// to fake and because a real class makes the intent of each test explicit.
        /// </summary>
        private sealed class ThrowingPipeReader : PipeReader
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
                    return new ValueTask<ReadResult>(
                        Task.FromException<ReadResult>(_readException)
                    );
                }

                return new ValueTask<ReadResult>(
                    new ReadResult(
                        ReadOnlySequence<byte>.Empty,
                        isCanceled: false,
                        isCompleted: true
                    )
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

        /// <summary>
        /// Serves the given buffer on the first read, then throws a reset IOException on every
        /// following read. AdvanceTo is accepted but does nothing so the test controls the
        /// buffer's lifetime explicitly.
        /// </summary>
        private sealed class ScriptedPipeReader : PipeReader
        {
            private readonly ReadOnlySequence<byte> _buffer;
            private int _readCount;

            internal ScriptedPipeReader(ReadOnlySequence<byte> buffer)
            {
                _buffer = buffer;
            }

            public override ValueTask<ReadResult> ReadAsync(
                CancellationToken cancellationToken = default
            )
            {
                _readCount++;

                if (_readCount == 1)
                {
                    return new ValueTask<ReadResult>(
                        new ReadResult(_buffer, isCanceled: false, isCompleted: false)
                    );
                }

                return new ValueTask<ReadResult>(
                    Task.FromException<ReadResult>(
                        new IOException("The client reset the request stream.")
                    )
                );
            }

            public override bool TryRead(out ReadResult result)
            {
                _readCount++;

                if (_readCount == 1)
                {
                    result = new ReadResult(_buffer, isCanceled: false, isCompleted: false);
                    return true;
                }

                throw new IOException("The client reset the request stream.");
            }

            public override void AdvanceTo(SequencePosition consumed) { }

            public override void AdvanceTo(SequencePosition consumed, SequencePosition examined) { }

            public override void CancelPendingRead() { }

            public override void Complete(Exception exception = null) { }
        }

        /// <summary>
        /// Stands in for a pooled pipe segment that Kestrel resets when it completes the pipe.
        /// </summary>
        private sealed class RecyclableSegment : ReadOnlySequenceSegment<byte>
        {
            internal RecyclableSegment(byte[] data)
            {
                Memory = data;
            }

            internal void Recycle()
            {
                Memory = ReadOnlyMemory<byte>.Empty;
            }
        }

        /// <summary>
        /// A MemoryPool wrapper that fills returned memory with 0xDE before handing it back
        /// to the inner pool. If the Pipe incorrectly returns memory to the pool while our
        /// ReadOnlySequence still holds a reference to it, any subsequent read from the
        /// sequence will reveal the poison bytes.
        /// </summary>
        private sealed class PoisoningMemoryPool : MemoryPool<byte>
        {
            private readonly MemoryPool<byte> _inner = MemoryPool<byte>.Shared;

            public override int MaxBufferSize => _inner.MaxBufferSize;

            public override IMemoryOwner<byte> Rent(int minBufferSize = -1) =>
                new PoisoningMemoryOwner(_inner.Rent(minBufferSize));

            protected override void Dispose(bool disposing)
            {
                // Intentionally empty; _inner is MemoryPool<byte>.Shared (a singleton that must not be disposed).
            }

            private sealed class PoisoningMemoryOwner : IMemoryOwner<byte>
            {
                private readonly IMemoryOwner<byte> _inner;

                public PoisoningMemoryOwner(IMemoryOwner<byte> inner) => _inner = inner;

                public Memory<byte> Memory => _inner.Memory;

                public void Dispose()
                {
                    // Poison the memory before returning it to the pool.
                    // If anyone still holds a reference to this memory, they will see 0xDE bytes.
                    _inner.Memory.Span.Fill(0xDE);
                    _inner.Dispose();
                }
            }
        }
    }
}

#endif
