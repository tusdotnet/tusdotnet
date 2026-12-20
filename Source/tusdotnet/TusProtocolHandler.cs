#if NETCOREAPP3_1_OR_GREATER
using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using tusdotnet.Adapters;
using tusdotnet.ExternalMiddleware.Core;
using tusdotnet.Interfaces;
using tusdotnet.Models;

namespace tusdotnet
{
    /// <summary>
    /// Default implementation of <see cref="ITusProtocolHandler"/>.
    /// </summary>
    internal sealed class TusProtocolHandler : ITusProtocolHandler
    {
        private readonly TusConfigurationFactory _configurationFactory;

        internal TusProtocolHandler(TusConfigurationFactory configurationFactory)
        {
            _configurationFactory = configurationFactory
                ?? throw new ArgumentNullException(nameof(configurationFactory));
        }

        /// <inheritdoc />
        public async Task<TusHandleRequestResult> HandleAsync(
            HttpContext context,
            TusEndpointConfiguration endpoint
        )
        {
            if (context is null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (endpoint is null)
            {
                throw new ArgumentNullException(nameof(endpoint));
            }

            var configuration = await _configurationFactory.GetConfigurationAsync();

            ProtocolHandlerConfigurationValidator.Instance.Validate(configuration);

            var pathBase = context.Request.PathBase.HasValue
                ? context.Request.PathBase.Value
                : null;

            var tusContext = await TusRequestRunner.RunAsync(
                context,
                configuration,
                endpoint.UrlPath.Value,
                pathBase,
                ProtocolHandlerUrlHelper.Instance,
                DotnetCoreRequestUriFactory.GetRequestUri(context)
            );

            if (tusContext is null)
            {
                return TusHandleRequestResult.NotHandled;
            }

            return TusHandleRequestResult.FromResponse(
                tusContext.Response,
                configuration.Store,
                tusContext.FileId,
                tusContext.IsFileComplete
            );
        }
    }
}
#endif
