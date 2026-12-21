using System.IO;
using System.Threading;
using System.Threading.Tasks;
using tusdotnet.Models;

namespace tusdotnet.test.Helpers.Streams
{
    /// <summary>
    /// A read that only completes when <see cref="Fail"/> is called, so tests can cancel both
    /// tokens while the read is pending and then have the operation throw with both already
    /// cancelled.
    /// </summary>
    internal sealed class ControlledReadStream : ReadOnlyStream
    {
        private readonly TaskCompletionSource<bool> _readStarted = new();
        private readonly TaskCompletionSource<bool> _fail = new();

        public ControlledReadStream()
            : base(Null) { }

        public Task WaitForReadAsync() => _readStarted.Task;

        public void Fail() => _fail.TrySetResult(true);

        public override async Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        )
        {
            _readStarted.TrySetResult(true);
            await _fail.Task;
            cancellationToken.ThrowIfCancellationRequested();
            return 0;
        }
    }
}
