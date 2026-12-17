#if NETCOREAPP3_1_OR_GREATER
using System;

namespace tusdotnet.Models
{
    /// <summary>
    /// Configuration for a single tus endpoint. Used when handling tus requests directly from
    /// e.g. an MVC controller or a minimal API endpoint through <see cref="Interfaces.ITusProtocolHandler"/>.
    /// </summary>
    public sealed class TusEndpointConfiguration
    {
        /// <summary>
        /// The base path of the tus endpoint, e.g. <c>/files</c>.
        /// This is the base address for all tus resources and not the full request path of a specific file.
        /// </summary>
        public string UrlPath { get; }

        /// <summary>
        /// Creates a new <see cref="TusEndpointConfiguration"/> for the given base path.
        /// </summary>
        /// <param name="urlPath">
        /// The base path of the tus endpoint, e.g. <c>/files</c>.
        /// This is the base address for all tus resources and not the full request path of a specific file.
        /// Use <c>/</c> to mount the endpoint at the root.
        /// </param>
        public TusEndpointConfiguration(string urlPath)
        {
            if (urlPath is null)
            {
                throw new ArgumentNullException(nameof(urlPath));
            }

            if (string.IsNullOrWhiteSpace(urlPath))
            {
                throw new ArgumentException($"{nameof(urlPath)} cannot be empty.", nameof(urlPath));
            }

            UrlPath = urlPath;
        }
    }
}
#endif
