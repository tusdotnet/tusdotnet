#if NETCOREAPP3_1_OR_GREATER
#pragma warning disable CA2208 // Instantiate argument exceptions correctly

using System;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http;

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
        /// Trailing slashes are removed, except for the root path <c>/</c>.
        /// </summary>
        public PathString UrlPath { get; }

        /// <summary>
        /// Creates a new <see cref="TusEndpointConfiguration"/> for the given base path.
        /// </summary>
        /// <param name="urlPath">
        /// The base path of the tus endpoint, e.g. <c>/files</c>.
        /// The path must start with <c>/</c>, must not contain query strings, fragments, backslashes,
        /// whitespace, empty segments or <c>.</c>/<c>..</c> segments. Trailing slashes are removed,
        /// except when using <c>/</c> to mount the endpoint at the root.
        /// This is the base address for all tus resources and not the full request path of a specific file.
        /// </param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="urlPath"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="urlPath"/> is empty or not a valid absolute path.</exception>
        public TusEndpointConfiguration(PathString urlPath)
        {
            if (urlPath.Value is null)
            {
                throw new ArgumentNullException(nameof(urlPath));
            }

            if (string.IsNullOrWhiteSpace(urlPath.Value))
            {
                throw new ArgumentException($"{nameof(urlPath)} cannot be empty.", nameof(urlPath));
            }

            UrlPath = CreateUrlPath(urlPath.Value);
        }

        private static PathString CreateUrlPath(string urlPath)
        {
            AssertNoInvalidCharacters(urlPath);

            var normalizedUrlPath = urlPath == "/" ? urlPath : urlPath.TrimEnd('/');
            AssertNotEmpty(normalizedUrlPath);

            if (normalizedUrlPath != "/")
            {
                AssertNoRelativeOrEmptySegments(normalizedUrlPath);
            }

            return new PathString(normalizedUrlPath);
        }

        private static void AssertNoRelativeOrEmptySegments(string normalizedUrlPath)
        {
            var segments = normalizedUrlPath.Split('/');

            // The first segment is empty as the path is guaranteed to start with '/'.
            for (var i = 1; i < segments.Length; i++)
            {
                var segment = segments[i];

                if (segment.Length == 0 || segment == "." || segment == "..")
                {
                    throw new ArgumentException(
                        $"urlPath must not contain empty or relative path segments.",
                        "urlPath"
                    );
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AssertNotEmpty(string normalizedUrlPath)
        {
            if (normalizedUrlPath.Length == 0)
            {
                throw new ArgumentException(
                    $"urlPath must contain a path, use '/' to mount the endpoint at the root.",
                    "urlPath"
                );
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AssertNoInvalidCharacters(string urlPath)
        {
            for (var i = 0; i < urlPath.Length; i++)
            {
                var character = urlPath[i];

                if (
                    character == '?'
                    || character == '#'
                    || character == '\\'
                    || char.IsWhiteSpace(character)
                    || char.IsControl(character)
                )
                {
                    throw new ArgumentException(
                        $"urlPath must be a path without query strings, fragments, backslashes or whitespace.",
                        nameof(urlPath)
                    );
                }
            }
        }
    }
}
#endif
