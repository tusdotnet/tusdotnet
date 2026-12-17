#if NETCOREAPP3_1_OR_GREATER
using System;
using tusdotnet.Models;

namespace tusdotnet.Adapters
{
    /// <summary>
    /// Validates the configuration used when tus requests are handled directly from an HTTP endpoint.
    /// <see cref="DefaultTusConfiguration.UrlPath"/> is ignored (endpoint routing requires it to be
    /// null), the url path is provided by <see cref="TusEndpointConfiguration.UrlPath"/> instead.
    /// </summary>
    internal class ProtocolHandlerConfigurationValidator : IConfigurationValidator
    {
        public static ProtocolHandlerConfigurationValidator Instance { get; } = new();

        private ProtocolHandlerConfigurationValidator() { }

        public void Validate(DefaultTusConfiguration configuration)
        {
            if (configuration.Store == null)
            {
                throw new TusConfigurationException(
                    $"{nameof(configuration.Store)} cannot be null."
                );
            }

            if (
                !Enum.IsDefined(
                    typeof(MetadataParsingStrategy),
                    configuration.MetadataParsingStrategy
                )
            )
            {
                throw new TusConfigurationException(
                    $"{nameof(MetadataParsingStrategy)} is not a valid value."
                );
            }
        }
    }
}
#endif
