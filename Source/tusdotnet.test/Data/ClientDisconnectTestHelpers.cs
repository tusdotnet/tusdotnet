using System;
using System.IO;

namespace tusdotnet.test.Data
{
    /// <summary>
    /// The shape of the transport error thrown while reading the request body.
    /// <para>
    /// The guard classifies by base type (<see cref="IOException"/>), not by the runtime-specific
    /// exception name, so the exact type Kestrel throws does not matter for these tests. That keeps
    /// the tests free of per-target-framework references (net452 uses
    /// <c>Microsoft.AspNetCore.Server.Kestrel.BadHttpRequestException</c>, 2.x uses
    /// <c>Microsoft.AspNetCore.Server.Kestrel.Core.BadHttpRequestException</c> and 3.0+ uses
    /// <c>Microsoft.AspNetCore.Http.BadHttpRequestException</c>).
    /// </para>
    /// </summary>
    public enum ClientDisconnectKind
    {
        /// <summary>
        /// A plain <see cref="IOException"/>, e.g. "The client reset the request stream.".
        /// </summary>
        IOException,

        /// <summary>
        /// An <see cref="IOException"/> subclass, standing in for the runtime-specific types Kestrel
        /// throws (<c>BadHttpRequestException</c>, <c>ConnectionResetException</c>) without depending
        /// on them. Proves that the guard matches the base type and not an exact exception name.
        /// </summary>
        DerivedIOException,
    }

    internal static class ClientDisconnectTestHelpers
    {
        internal static Exception CreateException(ClientDisconnectKind kind) =>
            kind == ClientDisconnectKind.DerivedIOException
                ? new DerivedTransportException("The client reset the request stream.")
                : new IOException("The client reset the request stream.");

        private sealed class DerivedTransportException : IOException
        {
            internal DerivedTransportException(string message)
                : base(message) { }
        }
    }
}
