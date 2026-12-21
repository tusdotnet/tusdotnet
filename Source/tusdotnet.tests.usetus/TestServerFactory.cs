#if netstandard
using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using tusdotnet.Helpers;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.Models.Configuration;
using tusdotnet.Models.Expiration;
using tusdotnet.test.Helpers;

#endif
#if netfull
using System;
using System.Threading.Tasks;
using Microsoft.Owin;
using Microsoft.Owin.Testing;
using Owin;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.Models.Configuration;
using tusdotnet.Models.Expiration;
using tusdotnet.test.Helpers;

#endif

namespace tusdotnet.test
{
    /// <summary>
    /// Creates test servers that host tusdotnet using the UseTus middleware.
    /// </summary>
    public static class TestServerFactory
    {
#if netstandard

        public static TestServerLease Create(Action<IApplicationBuilder> startup)
        {
#if NET6_0_OR_GREATER
            var builder = WebApplication.CreateBuilder();

            builder.Logging.ClearProviders();
            builder.WebHost.UseTestServer();

            var app = builder.Build();

            startup(app);

            app.Start();
            return new TestServerLease(app.GetTestServer(), app);
#else
            var builder = new WebHostBuilder()
                .ConfigureLogging(logging => logging.ClearProviders())
                .Configure(startup);

            return new TestServerLease(new TestServer(builder));
#endif
        }

        public static TestServerLease Create(
            DefaultTusConfiguration config,
            Action<IApplicationBuilder> configureBeforeTus
        )
        {
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();
            return Create(app =>
            {
                configureBeforeTus(app);
                app.UseTus(_ => config);
            });
        }

        public static TestServerLease Create(DefaultTusConfiguration config, string pathBase)
        {
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();
            // The middleware requires the path base to be included in UrlPath.
            config.UrlPath = CombineUrlPath(pathBase, config.UrlPath);

            return Create(app =>
            {
                app.UsePathBase(pathBase);
                app.UseTus(_ => config);
            });
        }

        public static TestServerLease CreateWithFactory(
            Func<HttpContext, Task<DefaultTusConfiguration>> configurationFactory,
            string urlPath
        )
        {
            return Create(app => app.UseTus(configurationFactory));
        }

        public static TestServerLease Create(DefaultTusConfiguration config)
        {
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();
            return Create(app => app.UseTus(_ => config));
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

        public static TestServerLease CreateWithForwarding(
            ITusStore store,
            Action onAuthorizeCalled,
            Action onForwarded,
            TusExtensions allowedExtensions = null
        )
        {
            return Create(app =>
            {
                app.UseTus(_ =>
                {
                    if (store == null)
                        return null;

                    return new DefaultTusConfiguration
                    {
                        Store = store,
                        UrlPath = "/files",
                        AllowedExtensions = allowedExtensions ?? TusExtensions.All,
                        Events = new Events
                        {
                            OnAuthorizeAsync = __ =>
                            {
                                onAuthorizeCalled();
                                return Task.FromResult(0);
                            },
                        },
                    };
                });

                app.Run(ctx =>
                {
                    onForwarded();
                    return TaskHelper.Completed;
                });
            });
        }

#endif

#if netfull

        public static TestServerLease Create(Action<IAppBuilder> startup)
        {
            return new TestServerLease(TestServer.Create(startup));
        }

        public static TestServerLease Create(DefaultTusConfiguration config)
        {
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();
            return Create(app => app.UseTus(_ => config));
        }

        public static TestServerLease Create(DefaultTusConfiguration config, string pathBase)
        {
            config.FileLockProvider ??= new TestServerInMemoryFileLockProvider();
            // The middleware requires the path base to be included in UrlPath.
            config.UrlPath = CombineUrlPath(pathBase, config.UrlPath);

            return Create(app =>
            {
                app.Use(
                    async (context, next) =>
                    {
                        var path = context.Request.Path.Value ?? string.Empty;

                        if (IsPathWithinPathBase(path, pathBase))
                        {
                            context.Request.PathBase = new PathString(pathBase);
                            context.Request.Path = new PathString(path.Substring(pathBase.Length));
                        }

                        await next();
                    }
                );

                app.UseTus(_ => config);
            });
        }

        private static bool IsPathWithinPathBase(string path, string pathBase)
        {
            return path.StartsWith(pathBase, StringComparison.OrdinalIgnoreCase)
                && (path.Length == pathBase.Length || path[pathBase.Length] == '/');
        }

        public static TestServerLease CreateWithForwarding(
            ITusStore store,
            Action onAuthorizeCalled,
            Action onForwarded,
            TusExtensions allowedExtensions = null
        )
        {
            return Create(app =>
            {
                app.UseTus(_ =>
                {
                    if (store == null)
                        return null;

                    return new DefaultTusConfiguration
                    {
                        Store = store,
                        UrlPath = "/files",
                        AllowedExtensions = allowedExtensions ?? TusExtensions.All,
                        Events = new Events
                        {
                            OnAuthorizeAsync = __ =>
                            {
                                onAuthorizeCalled();
                                return Task.FromResult(0);
                            },
                        },
                    };
                });

                app.Run(ctx =>
                {
                    onForwarded();
                    return Task.FromResult(0);
                });
            });
        }

        public static TestServerLease CreateWithFactory(
            Func<IOwinRequest, Task<DefaultTusConfiguration>> configurationFactory,
            string urlPath
        )
        {
            return Create(app => app.UseTus(configurationFactory));
        }

        public static TestServerLease Create(
            ITusStore store,
            Events events = null,
            MetadataParsingStrategy metadataParsingStrategy =
                MetadataParsingStrategy.AllowEmptyValues,
            TusExtensions allowedExtensions = null,
            ExpirationBase expiration = null
        )
        {
            return Create(
                new DefaultTusConfiguration
                {
                    UrlPath = "/files",
                    Store = store,
                    Events = events,
                    MetadataParsingStrategy = metadataParsingStrategy,
                    AllowedExtensions = allowedExtensions ?? TusExtensions.All,
                    Expiration = expiration,
                }
            );
        }
#endif

        private static string CombineUrlPath(string pathBase, string urlPath)
        {
            return string.Concat(pathBase.TrimEnd('/'), "/", urlPath.TrimStart('/'));
        }
    }
}
