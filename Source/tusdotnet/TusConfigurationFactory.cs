#if NETCOREAPP3_1_OR_GREATER
using System;
using System.Threading.Tasks;
using tusdotnet.Models;

namespace tusdotnet
{
    /// <summary>
    /// Resolves the <see cref="DefaultTusConfiguration"/> for the current scope.
    /// The configuration factory is invoked at most once per scope and can be async.
    /// </summary>
    internal sealed class TusConfigurationFactory
    {
        private readonly Func<
            IServiceProvider,
            Task<DefaultTusConfiguration>
        > _configurationFactory;

        private readonly IServiceProvider _serviceProvider;

        private Task<DefaultTusConfiguration> _configurationTask;

        internal TusConfigurationFactory(
            Func<IServiceProvider, Task<DefaultTusConfiguration>> configurationFactory,
            IServiceProvider serviceProvider
        )
        {
            _configurationFactory = configurationFactory;
            _serviceProvider = serviceProvider;
        }

        internal Task<DefaultTusConfiguration> GetConfigurationAsync()
        {
            return _configurationTask ??= CreateConfigurationAsync();
        }

        private async Task<DefaultTusConfiguration> CreateConfigurationAsync()
        {
            var configuration = await _configurationFactory(_serviceProvider);

            if (configuration is null)
            {
                throw new TusConfigurationException(
                    $"The configuration factory provided to {nameof(TusServiceCollectionBuilder.WithConfiguration)} returned null."
                );
            }

            return configuration;
        }
    }
}
#endif
