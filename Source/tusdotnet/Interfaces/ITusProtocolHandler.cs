#if NETCOREAPP3_1_OR_GREATER
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using tusdotnet.Models;

namespace tusdotnet.Interfaces
{
    /// <summary>
    /// Handles tus protocol requests directly from an HTTP endpoint, e.g. an MVC controller
    /// or a minimal API endpoint.
    /// Register the handler using <c>services.AddTus().WithConfiguration(...)</c>.
    /// </summary>
    public interface ITusProtocolHandler
    {
        /// <summary>
        /// Processes the incoming tus request and returns the response to send to the client.
        /// The returned result is written to the response using the <c>ToActionResult</c> extension
        /// method (MVC) or the <c>ToResult</c> extension method (minimal APIs).
        /// <para>
        /// Requests that are not valid tus requests for the specified endpoint are returned with
        /// <see cref="TusHandleRequestResult.IsHandled"/> set to <c>false</c>. When written to the
        /// response these are answered with 404 Not Found.
        /// </para>
        /// </summary>
        /// <param name="context">The current <see cref="HttpContext"/>.</param>
        /// <param name="endpoint">The configuration of the tus endpoint that received the request.</param>
        /// <returns>A task that completes with the result of the tus request.</returns>
        Task<TusHandleRequestResult> HandleAsync(
            HttpContext context,
            TusEndpointConfiguration endpoint
        );
    }
}
#endif
