#if NET6_0_OR_GREATER

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;
using tusdotnet.Extensions;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.Models.Configuration;
using tusdotnet.Models.Expiration;
using tusdotnet.test.Helpers;

namespace tusdotnet.test
{
    /// <summary>
    /// Creates test servers that host tusdotnet using <see cref="ITusProtocolHandler"/>
    /// from a minimal API endpoint.
    /// </summary>
    public static class TestServerFactory
    {
        private const string FileIdRouteParameter = "fileId";

        // The methods used by the tus protocol. Other methods are not mapped.
        private static readonly string[] TusHttpMethods =
        {
            "POST",
            "PATCH",
            "HEAD",
            "DELETE",
            "OPTIONS",
        };

        public static TestServerLease Create(Action<IApplicationBuilder> startup)
        {
            var app = CreateBuilder().Build();

            startup(app);

            app.Start();
            return new TestServerLease(app.GetTestServer(), app);
        }

        public static TestServerLease Create(
            DefaultTusConfiguration config,
            Action<IApplicationBuilder> configureBeforeTus,
            bool mapNonTusMethods = false
        )
        {
            // The shared tests describe the url of the tus endpoint using DefaultTusConfiguration.UrlPath.
            // ITusProtocolHandler ignores that property and uses TusEndpointConfiguration.UrlPath instead,
            // so the test host maps the url path to both the route and the endpoint configuration.
            var urlPath = config.UrlPath ?? "/files";
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();

            return CreateServer(
                _ => Task.FromResult(config),
                urlPath,
                configureBeforeTus,
                mapNonTusMethods
            );
        }

        public static TestServerLease Create(DefaultTusConfiguration config, string pathBase)
        {
            var urlPath = config.UrlPath ?? "/files";
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();

            return CreateServer(
                _ => Task.FromResult(config),
                urlPath,
                app => app.UsePathBase(pathBase),
                mapNonTusMethods: false
            );
        }

        public static TestServerLease CreateWithFactory(
            Func<HttpContext, Task<DefaultTusConfiguration>> configurationFactory,
            string urlPath
        )
        {
            return CreateServer(
                configurationFactory,
                urlPath,
                configureBeforeTus: null,
                mapNonTusMethods: false
            );
        }

        public static TestServerLease Create(
            DefaultTusConfiguration config,
            bool mapNonTusMethods = false
        )
        {
            return Create(
                config,
                configureBeforeTus: null,
                mapNonTusMethods: mapNonTusMethods
            );
        }

        public static TestServerLease Create(
            ITusStore store,
            Events events = null,
            MetadataParsingStrategy metadataParsingStrategy =
                MetadataParsingStrategy.AllowEmptyValues,
            TusExtensions allowedExtensions = null,
            bool usePipelinesIfAvailable = false,
            ExpirationBase expiration = null,
            bool mapNonTusMethods = false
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
                },
                mapNonTusMethods
            );
        }

        private static TestServerLease CreateServer(
            Func<HttpContext, Task<DefaultTusConfiguration>> configurationFactory,
            string urlPath,
            Action<IApplicationBuilder> configureBeforeTus,
            bool mapNonTusMethods
        )
        {
            var builder = CreateBuilder();

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddSingleton(new TusEndpointConfiguration(urlPath));

            builder
                .Services.AddTus()
                .WithConfiguration(async provider =>
                {
                    var httpContext = provider
                        .GetRequiredService<IHttpContextAccessor>()
                        .HttpContext;

                    return await configurationFactory(httpContext);
                });

            var app = builder.Build();

            configureBeforeTus?.Invoke(app);

            app.UseRouting();

            var httpMethods = mapNonTusMethods
                ? new[] { "POST", "PATCH", "HEAD", "DELETE", "OPTIONS", "GET", "PUT" }
                : TusHttpMethods;

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapMethods(
                    GetRoutePattern(urlPath),
                    httpMethods,
                    async (
                        HttpContext httpContext,
                        ITusProtocolHandler tusProtocolHandler,
                        TusEndpointConfiguration tusEndpointConfiguration
                    ) =>
                    {
                        var result = await tusProtocolHandler.HandleAsync(
                            httpContext,
                            tusEndpointConfiguration
                        );

                        return result.ToResult();
                    }
                );
            });

            app.Start();
            return new TestServerLease(app.GetTestServer(), app);
        }

        private static WebApplicationBuilder CreateBuilder()
        {
            var builder = WebApplication.CreateBuilder();

            builder.Logging.ClearProviders();
            builder.WebHost.UseTestServer();

            return builder;
        }

        private static string GetRoutePattern(string urlPath)
        {
            var trimmedUrlPath = urlPath.Trim('/');

            return trimmedUrlPath.Length == 0
                ? $"{{{FileIdRouteParameter}?}}"
                : $"{trimmedUrlPath}/{{{FileIdRouteParameter}?}}";
        }
    }
}

#endif
