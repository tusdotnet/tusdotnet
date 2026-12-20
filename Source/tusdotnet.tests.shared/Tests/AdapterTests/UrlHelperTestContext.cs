using System;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using tusdotnet.Adapters;
using tusdotnet.Interfaces;
using tusdotnet.Models;

namespace tusdotnet.test.Tests.AdapterTests
{
    internal static class UrlHelperTestContext
    {
        public static ContextAdapter Create(
            string requestUrl,
            string configUrlPath,
            IUrlHelper urlHelper,
            string requestPathBase = null,
            HttpContext httpContext = null
        )
        {
            var request = new RequestAdapter
            {
                Method = "HEAD",
                RequestUri = new Uri(requestUrl, UriKind.Absolute),
                Headers = new RequestHeaders(),
            };

            var config = new DefaultTusConfiguration
            {
                Store = Substitute.For<ITusStore>(),
                UrlPath = configUrlPath,
            };

            return new ContextAdapter(
                configUrlPath,
                requestPathBase,
                urlHelper,
                request,
                config,
                httpContext ?? new DefaultHttpContext()
            );
        }
    }
}
