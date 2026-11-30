#if pipelines

using System;
using System.IO.Pipelines;
using System.Linq;
using System.Threading;
using Shouldly;
using tusdotnet.Extensions.Store;
using tusdotnet.Helpers;
using tusdotnet.Models;
using tusdotnet.Models.PipeReaders;
using Xunit;

namespace tusdotnet.test.Tests.ExtensionTests
{
    public class PipeReaderExtensionsTests
    {
        [Fact]
        public void GetFileLockLostToken_Returns_The_Token_Under_The_Checksum_Wrapper()
        {
            var (lockLostCts, guard) = CreateLockTokenSourceAndDisconnectGuard();
            PipeReader reader = new MaxReadSizeGuardedPipeReader(
                new ClientDisconnectGuardedPipeReader(new Pipe().Reader, guard),
                0,
                10,
                MaxReadSizeExceededException.SizeSourceType.UploadLength
            );
            reader = new FileLockLostGuardedPipeReader(reader, lockLostCts.Token);
            reader = new ChecksumAwarePipeReader(reader, new Checksum("sha1", new byte[20]));

            reader.GetFileLockLostToken().CanBeCanceled.ShouldBeTrue();
            reader.GetUploadChecksumInfo().Algorithm.ShouldBe("sha1");
        }

        [Fact]
        public void GetFileLockLostToken_Returns_The_Token_Regardless_Of_Decorator_Order()
        {
            var (lockLostCts, guard) = CreateLockTokenSourceAndDisconnectGuard();
            var checksum = new Checksum("sha1", new byte[20]);

            var random = new Random();
            var wrappers = new Func<PipeReader, PipeReader>[]
            {
                r => new ClientDisconnectGuardedPipeReader(r, guard),
                r => new MaxReadSizeGuardedPipeReader(
                    r,
                    0,
                    10,
                    MaxReadSizeExceededException.SizeSourceType.UploadLength
                ),
                r => new ChecksumAwarePipeReader(r, checksum),
                r => new FileLockLostGuardedPipeReader(r, lockLostCts.Token),
            };

            for (var i = 0; i < 100; i++)
            {
                var order = wrappers.OrderBy(_ => random.Next()).ToArray();
                PipeReader reader = new Pipe().Reader;
                foreach (var wrap in order)
                {
                    reader = wrap(reader);
                }

                reader.GetFileLockLostToken().ShouldNotBe(CancellationToken.None);
                reader.GetUploadChecksumInfo()?.Algorithm.ShouldBe("sha1");
            }
        }

        [Fact]
        public void GetFileLockLostToken_Returns_None_When_Reader_Is_Not_FileLockLost_Guarded()
        {
            new Pipe().Reader.GetFileLockLostToken().ShouldBe(CancellationToken.None);
        }

        [Fact]
        public void GetUploadChecksumInfo_Returns_Null_When_Reader_Is_Not_Checksum_Aware()
        {
            new Pipe().Reader.GetUploadChecksumInfo().ShouldBeNull();
        }

        private static Tuple<
            CancellationTokenSource,
            ClientDisconnectGuardWithTimeout
        > CreateLockTokenSourceAndDisconnectGuard()
        {
            var requestCts = new CancellationTokenSource();
            var lockLostCts = new CancellationTokenSource();
            var guard = new ClientDisconnectGuardWithTimeout(
                TimeSpan.FromSeconds(60),
                requestCts.Token
            )
            {
                FileLockLostToken = lockLostCts.Token,
            };

            return Tuple.Create(lockLostCts, guard);
        }
    }
}

#endif
