#if NETCOREAPP3_1_OR_GREATER
using System;

namespace tusdotnet.Adapters
{
    /// <summary>
    /// Url helper used when tus requests are handled directly from an HTTP endpoint,
    /// e.g. by a controller or a minimal API endpoint. The endpoint is considered to be
    /// mounted at <see cref="ContextAdapter.ConfigUrlPath"/> relative to the request path base
    /// and the file id is whatever follows that path.
    /// </summary>
    internal class ProtocolHandlerUrlHelper : IUrlHelper
    {
        public static ProtocolHandlerUrlHelper Instance { get; } = new();

        private ProtocolHandlerUrlHelper() { }

        public string ParseFileId(ContextAdapter context)
        {
            var localPath = context.Request.RequestUri.LocalPath;
            var endpointUrl = context.ResolveEndpointUrlWithoutTrailingSlash();

            if (localPath.Length <= endpointUrl.Length)
            {
                return string.Empty;
            }

            return localPath.AsSpan(endpointUrl.Length).Trim('/').ToString();
        }

        public bool UrlMatchesFileIdUrl(ContextAdapter context)
        {
            if (UrlMatchesUrlPath(context))
            {
                return false;
            }

            var localPath = context.Request.RequestUri.LocalPath;
            var endpointUrl = context.ResolveEndpointUrlWithoutTrailingSlash();

            if (endpointUrl.Length == 0)
            {
                return localPath.Length > 1;
            }

            if (localPath.Length <= endpointUrl.Length)
            {
                return false;
            }

            return localPath.AsSpan().StartsWith(
                    endpointUrl.AsSpan(),
                    StringComparison.OrdinalIgnoreCase
                )
                && localPath[endpointUrl.Length] == '/';
        }

        public bool UrlMatchesUrlPath(ContextAdapter context)
        {
            var localPath = context.Request.RequestUri.LocalPath.AsSpan().TrimEnd('/');
            var endpointUrl = context.ResolveEndpointUrlWithoutTrailingSlash().AsSpan();

            return localPath.Equals(endpointUrl, StringComparison.OrdinalIgnoreCase);
        }
    }
}
#endif
