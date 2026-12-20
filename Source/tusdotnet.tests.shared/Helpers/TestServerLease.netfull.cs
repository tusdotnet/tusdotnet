#if netfull

using System;
using System.Collections.Generic;
using System.Net.Http;
using Microsoft.Owin.Testing;

namespace tusdotnet.test.Helpers
{
    /// <summary>
    /// Wraps the OWIN <see cref="TestServer"/> so that tests can use the same server
    /// abstraction on .NET Framework and ASP.NET Core.
    /// </summary>
    public sealed class TestServerLease : IDisposable
    {
        private readonly TestServer _server;
        private readonly List<HttpClient> _clients = [];
        private bool _disposed;

        public TestServerLease(TestServer server)
        {
            _server = server ?? throw new ArgumentNullException(nameof(server));
        }

        public TestServer Server => _server;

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

            var client = _server.HttpClient;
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

            _server.Dispose();
        }
    }
}

#endif
