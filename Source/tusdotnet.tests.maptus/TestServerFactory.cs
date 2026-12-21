#if NETCOREAPP3_1_OR_GREATER

using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.Models.Configuration;
using tusdotnet.Models.Expiration;
using tusdotnet.test.Helpers;

namespace tusdotnet.test
{
    /// <summary>
    /// Creates test servers that host tusdotnet using endpoint routing (MapTus).
    /// </summary>
    public static class TestServerFactory
    {
        public static TestServerLease Create(Action<IApplicationBuilder> startup)
        {
            return CreateServer(app =>
            {
                app.UseRouting();
                startup(app);
            });
        }

        public static TestServerLease CreateWithEndpoints(
            Action<IEndpointRouteBuilder> configureEndpoints
        )
        {
            return CreateServer(app =>
            {
                app.UseRouting();
                app.UseEndpoints(configureEndpoints);
            });
        }

        public static TestServerLease Create(
            DefaultTusConfiguration config,
            Action<IApplicationBuilder> configureBeforeTus
        )
        {
            var urlPath = PrepareConfig(config);

            return CreateServer(app =>
            {
                configureBeforeTus?.Invoke(app);
                app.UseRouting();
                app.UseEndpoints(endpoints =>
                    endpoints.MapTus(urlPath, _ => Task.FromResult(config))
                );
            });
        }

        public static TestServerLease Create(DefaultTusConfiguration config, string pathBase)
        {
            var urlPath = PrepareConfig(config);

            return CreateServer(app =>
            {
                app.UsePathBase(pathBase);
                app.UseRouting();
                app.UseEndpoints(endpoints =>
                    endpoints.MapTus(urlPath, _ => Task.FromResult(config))
                );
            });
        }

        public static TestServerLease CreateWithFactory(
            Func<HttpContext, Task<DefaultTusConfiguration>> configurationFactory,
            string urlPath
        )
        {
            return Create(app =>
                app.UseEndpoints(endpoints =>
                    endpoints.MapTus(urlPath, context =>
                        RemoveUrlPath(configurationFactory(context))
                    )
                )
            );
        }

        // Endpoint routing rejects DefaultTusConfiguration.UrlPath (throws if it is set). The
        // shared tests set it to describe the url of the endpoint, so clear it to be able to
        // use the same configuration regardless of integration.
        private static async Task<DefaultTusConfiguration> RemoveUrlPath(
            Task<DefaultTusConfiguration> configurationTask
        )
        {
            var config = await configurationTask;

            if (config is not null)
            {
                config.UrlPath = null;
            }

            return config;
        }

        public static TestServerLease Create(DefaultTusConfiguration config)
        {
            var urlPath = PrepareConfig(config);

            return Create(app =>
                app.UseEndpoints(endpoints =>
                    endpoints.MapTus(urlPath, _ => Task.FromResult(config))
                )
            );
        }

        public static TestServerLease Create(
            ITusStore store,
            Events events = null,
            MetadataParsingStrategy metadataParsingStrategy =
                MetadataParsingStrategy.AllowEmptyValues,
            TusExtensions allowedExtensions = null,
            bool usePipelinesIfAvailable = false,
            ExpirationBase expiration = null
        )
        {
            return Create(
                new DefaultTusConfiguration
                {
                    UrlPath = "/files",
                    Store = store,
                    Events = events,
                    MetadataParsingStrategy = metadataParsingStrategy
#if pipelines
                    ,
                    UsePipelinesIfAvailable = usePipelinesIfAvailable
#endif
                    ,
                    AllowedExtensions = allowedExtensions ?? TusExtensions.All,
                    Expiration = expiration,
                }
            );
        }

        // Endpoint routing rejects DefaultTusConfiguration.UrlPath (throws if it is set). The
        // shared tests use it to describe the url of the endpoint, so map that url and clear
        // the property to verify that MapTus does not use it.
        private static string PrepareConfig(DefaultTusConfiguration config)
        {
            var urlPath = config.UrlPath;
            config.UrlPath = null;
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();
            return urlPath;
        }

        private static TestServerLease CreateServer(Action<IApplicationBuilder> configure)
        {
#if NET6_0_OR_GREATER
            var builder = WebApplication.CreateBuilder();

            builder.Logging.ClearProviders();
            builder.WebHost.UseTestServer();

            var app = builder.Build();

            configure(app);

            app.Start();
            return new TestServerLease(app.GetTestServer(), app);
#else
            var builder = new WebHostBuilder()
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                })
                .ConfigureLogging(logging => logging.ClearProviders())
                .Configure(configure);

            return new TestServerLease(new TestServer(builder));
#endif
        }
    }
}

#endif
