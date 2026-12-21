#if NETCOREAPP3_1_OR_GREATER

using Microsoft.AspNetCore.Http;
using Shouldly;
using tusdotnet.Adapters;
using Xunit;

namespace tusdotnet.test.Tests.AdapterTests
{
    public class EndpointUrlHelperTests
    {
        [Fact]
        public void Matches_FileId_Url_When_The_FileId_Route_Value_Is_Present()
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.RouteValues[EndpointRouteConstants.FileId] = "file1";

            var context = UrlHelperTestContext.Create(
                "https://localhost/files/file1",
                "/files",
                EndpointUrlHelper.Instance,
                httpContext: httpContext
            );

            EndpointUrlHelper.Instance.UrlMatchesFileIdUrl(context).ShouldBeTrue();
            EndpointUrlHelper.Instance.UrlMatchesUrlPath(context).ShouldBeFalse();
            EndpointUrlHelper.Instance.ParseFileId(context).ShouldBe("file1");
        }

        [Fact]
        public void Matches_UrlPath_When_The_FileId_Route_Value_Is_Missing()
        {
            var context = UrlHelperTestContext.Create(
                "https://localhost/files",
                "/files",
                EndpointUrlHelper.Instance,
                httpContext: new DefaultHttpContext()
            );

            EndpointUrlHelper.Instance.UrlMatchesUrlPath(context).ShouldBeTrue();
            EndpointUrlHelper.Instance.UrlMatchesFileIdUrl(context).ShouldBeFalse();
            EndpointUrlHelper.Instance.ParseFileId(context).ShouldBe(null);
        }
    }
}

#endif
