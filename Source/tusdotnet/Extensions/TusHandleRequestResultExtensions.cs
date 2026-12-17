#if NETCOREAPP3_1_OR_GREATER
using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using tusdotnet.Extensions.Internal;
using tusdotnet.Models;

namespace tusdotnet.Extensions
{
    /// <summary>
    /// Extension methods that convert a <see cref="TusHandleRequestResult"/> into the response
    /// types used by ASP.NET Core MVC controllers and minimal API endpoints.
    /// </summary>
    public static class TusHandleRequestResultExtensions
    {
        /// <summary>
        /// Converts the <see cref="TusHandleRequestResult"/> into an <see cref="IActionResult"/>
        /// that writes the tus response to the response, for use in an MVC controller.
        /// </summary>
        /// <param name="result">The result returned from <see cref="Interfaces.ITusProtocolHandler.HandleAsync"/>.</param>
        /// <returns>An <see cref="IActionResult"/> that writes the tus response.</returns>
        /// <example>
        /// <code>
        /// public async Task&lt;IActionResult&gt; Handle(string fileId)
        /// {
        ///     var result = await _handler.HandleAsync(HttpContext, _endpoint);
        ///     return result.ToActionResult();
        /// }
        /// </code>
        /// </example>
        public static IActionResult ToActionResult(this TusHandleRequestResult result)
        {
            if (result is null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            return new TusActionResult(result);
        }

#if NET6_0_OR_GREATER
        /// <summary>
        /// Converts the <see cref="TusHandleRequestResult"/> into an <see cref="IResult"/>
        /// that writes the tus response to the response, for use in a minimal API endpoint.
        /// </summary>
        /// <param name="result">The result returned from <see cref="Interfaces.ITusProtocolHandler.HandleAsync"/>.</param>
        /// <returns>An <see cref="IResult"/> that writes the tus response.</returns>
        /// <example>
        /// <code>
        /// app.MapMethods("/files/{fileId?}", new[] { "POST", "PATCH", "HEAD", "DELETE", "OPTIONS" },
        ///     async (HttpContext context, ITusProtocolHandler handler, TusEndpointConfiguration endpoint) =>
        ///         (await handler.HandleAsync(context, endpoint)).ToResult());
        /// </code>
        /// </example>
        public static IResult ToResult(this TusHandleRequestResult result)
        {
            if (result is null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            return new TusMinimalApiResult(result);
        }
#endif
    }

    /// <summary>
    /// <see cref="IActionResult"/> that writes a <see cref="TusHandleRequestResult"/> to the response.
    /// </summary>
    internal sealed class TusActionResult : IActionResult
    {
        private readonly TusHandleRequestResult _result;

        internal TusActionResult(TusHandleRequestResult result)
        {
            _result = result;
        }

        public Task ExecuteResultAsync(ActionContext context)
        {
            return TusResponseWriter.WriteAsync(_result, context.HttpContext);
        }
    }

#if NET6_0_OR_GREATER
    /// <summary>
    /// <see cref="IResult"/> that writes a <see cref="TusHandleRequestResult"/> to the response.
    /// </summary>
    internal sealed class TusMinimalApiResult : IResult
    {
        private readonly TusHandleRequestResult _result;

        internal TusMinimalApiResult(TusHandleRequestResult result)
        {
            _result = result;
        }

        public Task ExecuteAsync(HttpContext httpContext)
        {
            return TusResponseWriter.WriteAsync(_result, httpContext);
        }
    }
#endif
}
#endif
