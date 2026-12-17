#if NET6_0_OR_GREATER

using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.Models.Configuration;
using tusdotnet.Models.Expiration;
using tusdotnet.test.Helpers;

namespace tusdotnet.test
{
    /// <summary>
    /// Creates test servers that host tusdotnet using <see cref="ITusProtocolHandler"/>
    /// from an MVC controller.
    /// </summary>
    public static class TestServerFactory
    {
        // TusController is routed at "/files" and the handler is given the same url path through
        // TusEndpointConfiguration. DefaultTusConfiguration.UrlPath is ignored by ITusProtocolHandler,
        // but the shared tests use it to describe the url they send requests to, so it is checked
        // against the route here to fail fast if a shared test uses another url path.
        private const string UrlPath = "/files";

        public static TestServer Create(Action<IApplicationBuilder> startup)
        {
            var builder = CreateBuilder();
            var app = builder.Build();

            startup(app);

            return Start(app);
        }

        public static TestServer Create(
            DefaultTusConfiguration config,
            Action<IApplicationBuilder> configureBeforeTus
        )
        {
            EnsureSupportedUrlPath(config.UrlPath);
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();

            return CreateServer(_ => Task.FromResult(config), configureBeforeTus);
        }

        public static TestServer Create(DefaultTusConfiguration config, string pathBase)
        {
            EnsureSupportedUrlPath(config.UrlPath);
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();

            return CreateServer(_ => Task.FromResult(config), app => app.UsePathBase(pathBase));
        }

        public static TestServer CreateWithFactory(
            Func<HttpContext, Task<DefaultTusConfiguration>> configurationFactory,
            string urlPath
        )
        {
            EnsureSupportedUrlPath(urlPath);

            return CreateServer(configurationFactory, configureBeforeTus: null);
        }

        public static TestServer Create(DefaultTusConfiguration config)
        {
            return Create(config, configureBeforeTus: null);
        }

        public static TestServer Create(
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
                    UrlPath = UrlPath,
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

        private static TestServer CreateServer(
            Func<HttpContext, Task<DefaultTusConfiguration>> configurationFactory,
            Action<IApplicationBuilder> configureBeforeTus
        )
        {
            var builder = CreateBuilder();

            builder.Services.AddControllers().AddApplicationPart(typeof(TusController).Assembly);

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddSingleton(new TusEndpointConfiguration(UrlPath));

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
            app.MapControllers();

            return Start(app);
        }

        private static WebApplicationBuilder CreateBuilder()
        {
            var builder = WebApplication.CreateBuilder();

            builder.Logging.ClearProviders();
            builder.WebHost.UseTestServer();

            return builder;
        }

        private static TestServer Start(WebApplication app)
        {
            app.StartAsync().GetAwaiter().GetResult();
            return app.GetTestServer();
        }

        private static void EnsureSupportedUrlPath(string urlPath)
        {
            if (
                urlPath is not null
                && !string.Equals(urlPath, UrlPath, StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new ArgumentException(
                    $"{nameof(TusController)} is routed at \"{UrlPath}\" so the url path of the endpoint must match it.",
                    nameof(urlPath)
                );
            }
        }
    }
}

#endif
