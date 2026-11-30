using System;
using System.IO;
using System.Linq;
using System.Threading;
using Shouldly;
using tusdotnet.Extensions.Store;
using tusdotnet.Helpers;
using tusdotnet.Models;
using tusdotnet.Models.Streams;
using Xunit;

namespace tusdotnet.test.Tests.ExtensionTests
{
    public class StreamExtensionsTests
    {
        [Fact]
        public void GetFileLockLostToken_Returns_The_Token_Under_The_Checksum_Wrapper()
        {
            var tuple = CreateLockTokenSourceAndDisconnectGuard();
            var lockLostCts = tuple.Item1;
            var guard = tuple.Item2;
            Stream stream = new MaxReadSizeGuardedReadOnlyStream(
                new ClientDisconnectGuardedReadOnlyStream(new MemoryStream(), guard),
                0,
                10,
                MaxReadSizeExceededException.SizeSourceType.UploadLength
            );
            stream = new FileLockLostGuardedReadOnlyStream(stream, lockLostCts.Token);
            stream = new ChecksumAwareStream(stream, new Checksum("sha1", new byte[20]));

            stream.GetFileLockLostToken().CanBeCanceled.ShouldBeTrue();
            stream.GetUploadChecksumInfo()?.Algorithm.ShouldBe("sha1");
        }

        [Fact]
        public void GetFileLockLostToken_Returns_The_Token_Regardless_Of_Decorator_Order()
        {
            var tuple = CreateLockTokenSourceAndDisconnectGuard();
            var lockLostCts = tuple.Item1;
            var guard = tuple.Item2;

            var checksum = new Checksum("sha1", new byte[20]);

            var random = new Random();
            var wrappers = new Func<Stream, Stream>[]
            {
                s => new ClientDisconnectGuardedReadOnlyStream(s, guard),
                s => new MaxReadSizeGuardedReadOnlyStream(
                    s,
                    0,
                    10,
                    MaxReadSizeExceededException.SizeSourceType.UploadLength
                ),
                s => new ChecksumAwareStream(s, checksum),
                s => new FileLockLostGuardedReadOnlyStream(s, lockLostCts.Token),
            };

            for (var i = 0; i < 100; i++)
            {
                var order = wrappers.OrderBy(_ => random.Next()).ToArray();
                Stream stream = new MemoryStream();
                foreach (var wrap in order)
                {
                    stream = wrap(stream);
                }

                stream.GetFileLockLostToken().CanBeCanceled.ShouldBeTrue();
                stream.GetUploadChecksumInfo().Algorithm.ShouldBe("sha1");
            }
        }

        [Fact]
        public void GetFileLockLostToken_Returns_None_When_Stream_Is_Not_FileLockLost_Guarded()
        {
            new MemoryStream().GetFileLockLostToken().ShouldBe(CancellationToken.None);
        }

        [Fact]
        public void GetUploadChecksumInfo_Returns_Null_When_Stream_Is_Not_Checksum_Aware()
        {
            new MemoryStream().GetUploadChecksumInfo().ShouldBeNull();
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
