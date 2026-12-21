using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using tusdotnet.Adapters;
using tusdotnet.Helpers;
using tusdotnet.Models;

namespace tusdotnet.Extensions.Internal
{
    /// <summary>
    /// Writes the outcome of a tus request to an ASP.NET Core response. This is the single place
    /// where a tus response is written, shared by the middleware, endpoint routing and the
    /// MVC/minimal API result conversions used with <c>ITusProtocolHandler</c>.
    /// </summary>
    internal static class TusResponseWriter
    {
        internal static Task WriteAsync(ContextAdapter context, HttpContext httpContext)
        {
            return WriteAsync(
                httpContext,
                context.Response.Status,
                context.Response.Headers,
                context.Response.Message
            );
        }

#if NETCOREAPP3_1_OR_GREATER
        internal static Task WriteAsync(TusHandleRequestResult result, HttpContext httpContext)
        {
            if (!result.IsHandled)
            {
                return WriteAsync(
                    httpContext,
                    HttpStatusCode.NotFound,
                    headers: null,
                    message: null
                );
            }

            return WriteAsync(httpContext, result.StatusCode, result.Headers, result.Message);
        }
#endif

        private static Task WriteAsync(
            HttpContext httpContext,
            HttpStatusCode statusCode,
            IEnumerable<KeyValuePair<string, string>> headers,
            string message
        )
        {
            if (httpContext.RequestAborted.IsCancellationRequested)
            {
                httpContext.Abort();
                return TaskHelper.Completed;
            }

            httpContext.Response.StatusCode = (int)statusCode;

            if (headers is not null)
            {
                foreach (var item in headers)
                {
                    httpContext.Response.Headers[item.Key] = item.Value;
                }
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                return TaskHelper.Completed;
            }

            httpContext.Response.ContentType = "text/plain";
            return httpContext.Response.Body.WriteString(message);
        }
    }
}
