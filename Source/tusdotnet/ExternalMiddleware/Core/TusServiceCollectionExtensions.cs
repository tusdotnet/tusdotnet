#if NETCOREAPP3_1_OR_GREATER
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using tusdotnet.Interfaces;
using tusdotnet.Models;

// ReSharper disable once CheckNamespace
namespace tusdotnet
{
    /// <summary>
    /// Extension methods for registering tusdotnet services in an <see cref="IServiceCollection"/>.
    /// </summary>
    public static class TusServiceCollectionExtensions
    {
        /// <summary>
        /// Registers <see cref="ITusProtocolHandler"/> so that tus requests can be handled directly
        /// from e.g. an MVC controller or a minimal API endpoint.
        /// <para>
        /// Use <see cref="TusServiceCollectionBuilder.WithConfiguration(Func{IServiceProvider, Task{DefaultTusConfiguration}})"/>
        /// on the returned builder to register the <see cref="DefaultTusConfiguration"/> to use.
        /// The configuration is created once per scope (one per request in ASP.NET Core) by the
        /// registered factory, which can be sync or async, so that scoped dependencies can be
        /// resolved when it is created.
        /// </para>
        /// </summary>
        /// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
        /// <returns>A builder that can be used to further configure tusdotnet.</returns>
        /// <example>
        /// <code>
        /// services
        ///     .AddTus()
        ///     .WithConfiguration(provider => new DefaultTusConfiguration
        ///     {
        ///         Store = provider.GetRequiredService&lt;ITusStore&gt;(),
        ///     });
        /// </code>
        /// </example>
        public static TusServiceCollectionBuilder AddTus(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.TryAddScoped<ITusProtocolHandler>(provider => new TusProtocolHandler(
                ResolveConfigurationFactory(provider)
            ));

            return new TusServiceCollectionBuilder(services);
        }

        private static TusConfigurationFactory ResolveConfigurationFactory(
            IServiceProvider provider
        )
        {
            return provider.GetService<TusConfigurationFactory>()
                ?? throw new TusConfigurationException(
                    $"No configuration has been registered. Register one using "
                        + $"{nameof(TusServiceCollectionBuilder.WithConfiguration)} on the builder returned by "
                        + $"{nameof(AddTus)}."
                );
        }
    }

    /// <summary>
    /// Builder returned by <see cref="TusServiceCollectionExtensions.AddTus"/> used to
    /// configure tusdotnet services.
    /// </summary>
    public sealed class TusServiceCollectionBuilder
    {
        private readonly IServiceCollection _services;

        internal TusServiceCollectionBuilder(IServiceCollection services)
        {
            _services = services;
        }

        /// <summary>
        /// Registers the <see cref="DefaultTusConfiguration"/> to use for tus requests.
        /// The configuration is created once per scope (one per request in ASP.NET Core) by the
        /// provided async factory.
        /// </summary>
        /// <param name="configurationFactory">
        /// Async factory used to create the configuration. Scoped services can be resolved from the
        /// provided <see cref="IServiceProvider"/>.
        /// </param>
        /// <returns>The same builder instance so that calls can be chained.</returns>
        public TusServiceCollectionBuilder WithConfiguration(
            Func<IServiceProvider, Task<DefaultTusConfiguration>> configurationFactory
        )
        {
            if (configurationFactory is null)
            {
                throw new ArgumentNullException(nameof(configurationFactory));
            }

            _services.AddScoped(provider => new TusConfigurationFactory(
                configurationFactory,
                provider
            ));

            return this;
        }

        /// <summary>
        /// Registers the <see cref="DefaultTusConfiguration"/> to use for tus requests.
        /// The configuration is created once per scope (one per request in ASP.NET Core) by the
        /// provided factory.
        /// </summary>
        /// <param name="configurationFactory">
        /// Factory used to create the configuration. Scoped services can be resolved from the
        /// provided <see cref="IServiceProvider"/>.
        /// </param>
        /// <returns>The same builder instance so that calls can be chained.</returns>
        public TusServiceCollectionBuilder WithConfiguration(
            Func<IServiceProvider, DefaultTusConfiguration> configurationFactory
        )
        {
            if (configurationFactory is null)
            {
                throw new ArgumentNullException(nameof(configurationFactory));
            }

            return WithConfiguration(provider => Task.FromResult(configurationFactory(provider)));
        }
    }
}
#endif
