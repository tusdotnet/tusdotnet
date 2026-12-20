#if NETCOREAPP3_1_OR_GREATER

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System;
using System.Net.Http;
using System.Threading.Tasks;
using tusdotnet.Adapters;
using tusdotnet.Extensions;
using tusdotnet.Extensions.Internal;
using tusdotnet.ExternalMiddleware.Core;
using tusdotnet.Models;

namespace tusdotnet
{
    internal class TusEndpointInvoker
    {
        private readonly Func<HttpContext, Task<DefaultTusConfiguration>> _endpointSpecificFactory;

        internal TusEndpointInvoker(Func<HttpContext, Task<DefaultTusConfiguration>> factory)
        {
            _endpointSpecificFactory = factory;
        }

        internal async Task Invoke(HttpContext context)
        {
            var config = await _endpointSpecificFactory.Invoke(context);
            if (config == null)
            {
                context.NotFound();
                return;
            }

            EndpointConfigurationValidator.Instance.Validate(config);

            var urlPath = GetUrlPath(context);
            var pathBase = context.Request.PathBase.HasValue
                ? context.Request.PathBase.Value
                : null;

            var tusContext = await TusRequestRunner.RunAsync(
                context,
                config,
                urlPath,
                pathBase,
                EndpointUrlHelper.Instance,
                DotnetCoreRequestUriFactory.GetRequestUri(context)
            );

            if (tusContext is null)
            {
                context.NotFound();
                return;
            }

            await TusResponseWriter.WriteAsync(tusContext, context);
        }

        private static string GetUrlPath(HttpContext httpContext)
        {
            var fileId = httpContext.GetRouteValue(EndpointRouteConstants.FileId) as string;

            if (string.IsNullOrEmpty(fileId))
                return httpContext.Request.Path;

            var path = httpContext.Request.Path.Value.AsSpan();
            return path[..(path.LastIndexOf('/') + 1)].ToString();
        }
    }
}

#endif
