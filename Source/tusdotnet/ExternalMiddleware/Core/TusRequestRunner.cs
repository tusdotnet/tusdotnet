using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using tusdotnet.Adapters;
using tusdotnet.ExternalMiddleware.Core;
using tusdotnet.Models;

namespace tusdotnet
{
    /// <summary>
    /// Runs the tus protocol for an ASP.NET Core request. This is the single place where a
    /// <see cref="ContextAdapter"/> is created, shared by <c>UseTus</c>, <c>MapTus</c> and
    /// <c>ITusProtocolHandler</c>. The caller decides what to do with the returned context,
    /// e.g. write it to the response or forward the request to the next middleware.
    /// </summary>
    internal static class TusRequestRunner
    {
        /// <returns>
        /// The context that handled the request or <c>null</c> if the request should be
        /// handled by someone else.
        /// </returns>
        internal static async Task<ContextAdapter> RunAsync(
            HttpContext httpContext,
            DefaultTusConfiguration configuration,
            string urlPath,
            string requestPathBase,
            IUrlHelper urlHelper
        )
        {
            var request = DotnetCoreAdapterFactory.CreateRequestAdapter(
                httpContext,
                DotnetCoreRequestUriFactory.GetRequestUri(httpContext)
            );

            var contextAdapter = new ContextAdapter(
                urlPath,
                requestPathBase,
                urlHelper,
                request,
                configuration,
                httpContext
            );

            var result = await TusV1EventRunner.Invoke(contextAdapter);

            return result == ResultType.ContinueExecution ? null : contextAdapter;
        }
    }
}
