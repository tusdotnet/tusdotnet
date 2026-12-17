using System.Net;
using tusdotnet.Adapters;
using tusdotnet.Constants;

namespace tusdotnet.Extensions
{
    internal static class ResponseAdapterExtensions
    {
        internal static void NotFound(this ResponseAdapter response)
        {
            response.SetHeader(HeaderConstants.TusResumable, HeaderConstants.TusResumableValue);
            response.SetHeader(HeaderConstants.CacheControl, HeaderConstants.NoStore);
            response.SetResponse(HttpStatusCode.NotFound);
        }

        internal static void Locked(this ResponseAdapter response)
        {
            // HttpStatusCode.Locked is not available on netstandard nor net452.
            const HttpStatusCode RESOURCE_LOCKED = (HttpStatusCode)423;
            response.Error(
                RESOURCE_LOCKED,
                "File is currently being updated. Please try again later"
            );
        }

        internal static void UploadConflict(this ResponseAdapter response, string message)
        {
            // The tus protocol answers a stale Upload-Offset with 409. When another request changed the upload,
            // this client's offset is stale too, and a client resumes with HEAD after a 409.
            response.Error(HttpStatusCode.Conflict, message);
        }

        internal static void Error(
            this ResponseAdapter response,
            HttpStatusCode statusCode,
            string message,
            bool includeTusResumableHeader = true
        )
        {
            if (includeTusResumableHeader)
            {
                response.SetHeader(HeaderConstants.TusResumable, HeaderConstants.TusResumableValue);
            }

            response.SetResponse(statusCode, message);
        }
    }
}
