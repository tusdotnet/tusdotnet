using System.IO;
using System.Threading;
using System.Threading.Tasks;
using tusdotnet.Models;

namespace tusdotnet.test.Helpers.Streams
{
    /// <summary>
    /// A request body whose client has stopped sending: a read completes only when it is
    /// cancelled.
    /// </summary>
    internal sealed class NeverEndingReadStream : ReadOnlyStream
    {
        public NeverEndingReadStream()
            : base(Null) { }

        public override async Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        )
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}
