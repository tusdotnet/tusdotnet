using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using tusdotnet;
using tusdotnet.Models;

namespace tusdotnet.integrationtests
{
    /// <summary>
    /// A real Kestrel host with the tusdotnet middleware mounted on <c>/files</c>. Everything the
    /// tests observe goes through the middleware and its wrappers; there are no shortcuts around
    /// them.
    /// </summary>
    internal sealed class DisconnectHarness : IAsyncDisposable
    {
        /// <summary>
        /// The write threshold <c>TusDiskStore</c> uses. Below it the store only examines the
        /// buffer, above it it consumes the data.
        /// </summary>
        internal const int WriteThreshold = 50 * 1024;

        private readonly IHost _host;
        private readonly ConcurrentQueue<string> _errors;
        private readonly int _port;

        private DisconnectHarness(IHost host, int port, ConcurrentQueue<string> errors)
        {
            _host = host;
            _port = port;
            _errors = errors;
        }

        public IReadOnlyCollection<string> Errors => _errors.ToArray();

        public Uri BaseAddress => new($"http://127.0.0.1:{_port}");

        /// <summary>The run the next request belongs to. Set before the client starts.</summary>
        internal DisconnectRun TusRun { get; set; }

        public static async Task<DisconnectHarness> StartAsync()
        {
            var errors = new ConcurrentQueue<string>();
            DisconnectHarness harnessHolder = null;

            // Host.CreateDefaultBuilder instead of WebApplication so the harness also runs on
            // netcoreapp3.1, where Kestrel's teardown behaves differently.
            var host = Host.CreateDefaultBuilder()
                .ConfigureLogging(logging =>
                {
                    logging.ClearProviders();
                    logging.AddProvider(new CapturingProvider(errors));
                })
                .ConfigureWebHostDefaults(web =>
                {
                    web.UseKestrel().UseUrls("http://127.0.0.1:0");
                    web.Configure(app =>
                    {
                        // The configuration factory runs per request, so the store must outlive
                        // the request (the PATCH needs the upload length and offset created by
                        // the POST). It resolves the current run lazily to keep the state scoped
                        // to the run.
                        var tusStore = new SignalingTusStore(() => harnessHolder.TusRun);

                        app.UseTus(ctx =>
                        {
                            var run = harnessHolder.TusRun;
                            run.RequestAborted = ctx.RequestAborted;
                            return new DefaultTusConfiguration
                            {
                                UrlPath = "/files",
                                Store = tusStore,
                                UsePipelinesIfAvailable = run.UsePipelines,
                                ClientReadTimeout = run.ClientReadTimeout,
                            };
                        });
                    });
                })
                .Build();

            await host.StartAsync();

            var address = host
                .Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses.First();
            var port = new Uri(address).Port;

            var harness = new DisconnectHarness(host, port, errors);
            harnessHolder = harness;
            return harness;
        }

        public async ValueTask DisposeAsync()
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        private sealed class CapturingProvider : ILoggerProvider
        {
            private readonly ConcurrentQueue<string> _errors;

            internal CapturingProvider(ConcurrentQueue<string> errors) => _errors = errors;

            public ILogger CreateLogger(string categoryName) =>
                new CapturingLogger(categoryName, _errors);

            public void Dispose() { }
        }

        private sealed class CapturingLogger : ILogger
        {
            private readonly string _category;
            private readonly ConcurrentQueue<string> _errors;

            internal CapturingLogger(string category, ConcurrentQueue<string> errors)
            {
                _category = category;
                _errors = errors;
            }

            public IDisposable BeginScope<TState>(TState state) => NullScope.Instance;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception exception,
                Func<TState, Exception, string> formatter
            )
            {
                if (logLevel < LogLevel.Error || !_category.StartsWith("tusdotnet"))
                {
                    return;
                }

                _errors.Enqueue($"{_category}: {formatter(state, exception)}");
            }

            private sealed class NullScope : IDisposable
            {
                internal static readonly NullScope Instance = new();

                public void Dispose() { }
            }
        }
    }
}
