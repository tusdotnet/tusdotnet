using System;
using System.Buffers;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace tusdotnet.Extensions.Internal
{
    internal static class StreamExtensions
    {
        private static readonly Encoding _utf8Encoding = new UTF8Encoding(false);

        internal static async Task WriteString(this Stream stream, string message)
        {
            var bytes = ArrayPool<byte>.Shared.Rent(_utf8Encoding.GetByteCount(message));

            try
            {
                var byteCount = _utf8Encoding.GetBytes(message, 0, message.Length, bytes, 0);

#if NETCOREAPP3_1_OR_GREATER

#pragma warning disable CA1835 // Prefer the 'Memory'-based overloads for 'ReadAsync' and 'WriteAsync' - Ignored as the Memory-based overload provides no performance benefit for this use case and this keeps the code consistent across all target frameworks.

                await stream.WriteAsync(bytes, 0, byteCount);

#pragma warning restore CA1835 // Prefer the 'Memory'-based overloads for 'ReadAsync' and 'WriteAsync'

#else
                using var ms = new MemoryStream(bytes, 0, byteCount);
                await ms.CopyToAsync(stream);
#endif
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(bytes);
            }
        }
    }
}
