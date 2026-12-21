using Shouldly;
using tusdotnet.Adapters;
using Xunit;

namespace tusdotnet.test.Tests.AdapterTests
{
    public class ContextAdapterTests
    {
        [Theory]
        [InlineData("/files", null, "/files")]
        [InlineData("/files/", null, "/files")]
        [InlineData("/files", "", "/files")]
        [InlineData("/files", "/", "/files")]
        [InlineData("/files", "/mybase", "/mybase/files")]
        [InlineData("/files/", "/mybase/", "/mybase/files")]
        [InlineData("/", "/mybase", "/mybase")]
        [InlineData("", "/mybase", "/mybase")]
        public void ResolveEndpointUrlWithoutTrailingSlash_Combines_UrlPath_And_PathBase(
            string configUrlPath,
            string requestPathBase,
            string expected
        )
        {
            var context = UrlHelperTestContext.Create(
                "https://localhost/files",
                configUrlPath,
                MiddlewareUrlHelper.Instance,
                requestPathBase
            );

            context.ResolveEndpointUrlWithoutTrailingSlash().ShouldBe(expected);
        }

        [Theory]
        [InlineData("/files", null, "/files/file1")]
        [InlineData("/files", "/mybase", "/mybase/files/file1")]
        [InlineData("/", "/mybase", "/mybase/file1")]
        public void CreateFileLocation_Includes_PathBase_And_Appends_FileId(
            string configUrlPath,
            string requestPathBase,
            string expected
        )
        {
            var context = UrlHelperTestContext.Create(
                "https://localhost/files",
                configUrlPath,
                MiddlewareUrlHelper.Instance,
                requestPathBase
            );

            context.CreateFileLocation("file1").ShouldBe(expected);
        }
    }
}
