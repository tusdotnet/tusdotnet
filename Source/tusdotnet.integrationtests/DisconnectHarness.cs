using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using tusdotnet;
using tusdotnet.Helpers;
using tusdotnet.Models;
using tusdotnet.Models.PipeReaders;

namespace tusdotnet.integrationtests
{
    internal sealed class DisconnectHarness : IAsyncDisposable
    {
        internal const int WriteThreshold = 50 * 1024;

        private readonly IHost _host;
        private readonly ConcurrentDictionary<string, DisconnectRun> _runs = new();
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
                        // the POST). It resolves the current run lazily to keep RunState scoped
                        // to the run.
                        var tusStore = new SignalingTusStore(() => harnessHolder.TusRun);

                        app.UseTus(
                            _ =>
                                new DefaultTusConfiguration
                                {
                                    UrlPath = "/files",
                                    Store = tusStore,
                                    UsePipelinesIfAvailable = true,
                                }
                        );

                        app.UseRouting();
                        app.UseEndpoints(endpoints =>
                        {
                            endpoints.MapPost(
                                "/upload/{runId}",
                                ctx =>
                                    harnessHolder.HandleUploadAsync(ctx, GetRunId(ctx))
                            );
                            endpoints.MapPost(
                                "/upload-stream/{runId}",
                                ctx =>
                                    harnessHolder.HandleStreamUploadAsync(ctx, GetRunId(ctx))
                            );
                            endpoints.MapGet(
                                "/wait/{runId}",
                                ctx =>
                                    WithTimeoutAsync(
                                        harnessHolder.Get(GetRunId(ctx)).DataBuffered.Task,
                                        TimeSpan.FromSeconds(10)
                                    )
                            );
                            endpoints.MapGet(
                                "/drained/{runId}",
                                ctx =>
                                    WithTimeoutAsync(
                                        harnessHolder.Get(GetRunId(ctx)).Drained.Task,
                                        TimeSpan.FromSeconds(10)
                                    )
                            );
                        });
                    });
                })
                .Build();

            await host.StartAsync();

            var address = host.Services
                .GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses.First();
            var port = new Uri(address).Port;

            var harness = new DisconnectHarness(host, port, errors);
            harnessHolder = harness;
            return harness;
        }

        private static string GetRunId(HttpContext context) =>
            (string)context.Request.RouteValues["runId"];

        internal DisconnectRun Get(string runId) =>
            _runs.GetOrAdd(runId, _ => throw new InvalidOperationException($"Unknown run {runId}."));

        internal DisconnectRun CreateRun(long rstAfterBytes)
        {
            var run = new DisconnectRun
            {
                RunId = Guid.NewGuid().ToString("N"),
                RstAfterBytes = rstAfterBytes,
            };
            _runs[run.RunId] = run;
            return run;
        }

        private static async Task WithTimeoutAsync(Task task, TimeSpan timeout)
        {
            var completed = await Task.WhenAny(task, Task.Delay(timeout));
            if (completed != task)
            {
                throw new TimeoutException($"Timed out after {timeout} waiting for the server.");
            }

            await task;
        }

        private async Task HandleUploadAsync(HttpContext context, string runId)
        {
            var run = Get(runId);
            var guard = new ClientDisconnectGuardWithTimeout(
                TimeSpan.FromSeconds(30),
                context.RequestAborted
            );
            var reader = new ClientDisconnectGuardedPipeReader(context.Request.BodyReader, guard);

            var persisted = 0L;
            var latestFlushed = false;
            ReadResult result = default;

            try
            {
                while (
                    !(
                        guard.GuardedToken.IsCancellationRequested
                        || result.IsCanceled
                        || result.IsCompleted
                    )
                )
                {
                    result = await reader.ReadAsync(guard.GuardedToken);

                    if (context.RequestAborted.IsCancellationRequested || result.IsCanceled)
                    {
                        run.ObservedCancel = true;
                    }

                    if (
                        !run.DataBuffered.Task.IsCompleted
                        && persisted + result.Buffer.Length >= run.RstAfterBytes
                    )
                    {
                        run.BytesReadAtRst = persisted + result.Buffer.Length;
                        run.UnconsumedAtRst = result.Buffer.Length;
                        run.DataBuffered.TrySetResult(true);
                    }

                    if (result.Buffer.Length >= WriteThreshold)
                    {
                        run.Write(result.Buffer);
                        persisted += result.Buffer.Length;
                        reader.AdvanceTo(result.Buffer.End);
                        latestFlushed = true;
                    }
                    else
                    {
                        reader.AdvanceTo(result.Buffer.Start, result.Buffer.End);
                        latestFlushed = false;
                    }
                }

                if (!latestFlushed && result.Buffer.Length > 0)
                {
                    run.Write(result.Buffer);
                    persisted += result.Buffer.Length;
                }

                await reader.CompleteAsync();
            }
            catch (Exception ex)
            {
                run.RecordedException = ex;
            }
            finally
            {
                run.Persisted = persisted;
                run.PersistedBytes = run.Snapshot();
                run.Drained.TrySetResult(persisted);
            }
        }

        private async Task HandleStreamUploadAsync(HttpContext context, string runId)
        {
            var run = Get(runId);
            var guard = new ClientDisconnectGuardWithTimeout(
                TimeSpan.FromSeconds(30),
                context.RequestAborted
            );
            var reader = new ClientDisconnectGuardedReadOnlyStream(context.Request.Body, guard);
            var buffer = new byte[16 * 1024];
            var total = 0L;

            try
            {
                while (true)
                {
                    var read = await reader.ReadAsync(buffer, 0, buffer.Length, guard.GuardedToken);
                    if (read == 0)
                    {
                        run.ObservedCancel =
                            run.DataBuffered.Task.IsCompleted
                            || context.RequestAborted.IsCancellationRequested;
                        break;
                    }

                    run.Write(new ReadOnlySequence<byte>(buffer, 0, read));
                    total += read;

                    if (!run.DataBuffered.Task.IsCompleted && total >= run.RstAfterBytes)
                    {
                        run.BytesReadAtRst = total;
                        run.UnconsumedAtRst = 0;
                        run.DataBuffered.TrySetResult(true);
                    }
                }
            }
            catch (Exception ex)
            {
                run.RecordedException = ex;
            }
            finally
            {
                run.Persisted = total;
                run.PersistedBytes = run.Snapshot();
                run.Drained.TrySetResult(total);
            }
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

            public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _errors);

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
