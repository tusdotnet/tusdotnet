#if netstandard
#pragma warning disable CA1513 // Use ObjectDisposedException throw helper

using System;
using System.Collections.Generic;
using System.Net.Http;
using Microsoft.AspNetCore.TestHost;

namespace tusdotnet.test.Helpers
{
    /// <summary>
    /// Disposes both the <see cref="TestServer"/> and the owning host (for example a
    /// <see cref="Microsoft.AspNetCore.Builder.WebApplication"/>). Disposing a TestServer
    /// created through <c>UseTestServer</c> does not dispose the owning host.
    /// </summary>
    public sealed class TestServerLease : IDisposable
    {
        private readonly TestServer _server;
        private readonly IDisposable _host;
        private readonly List<HttpClient> _clients = [];
        private bool _disposed;

        public TestServerLease(TestServer server, IDisposable host = null)
        {
            _server = server ?? throw new ArgumentNullException(nameof(server));
            _host = host;
        }

        public TestServer Server => _server;

#if NETCOREAPP3_0_OR_GREATER
        public IServiceProvider Services => _server.Services;
#endif

        public Uri BaseAddress => _server.BaseAddress;

        public RequestBuilder CreateRequest(string path)
        {
            return _server.CreateRequest(path);
        }

        public HttpClient CreateClient()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(TestServerLease));
            }

            var client = _server.CreateClient();
            _clients.Add(client);
            return client;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            foreach (var client in _clients)
            {
                client.Dispose();
            }

            _clients.Clear();

            try
            {
                _host?.Dispose();
            }
            finally
            {
                _server.Dispose();
            }
        }
    }
}

#endif
