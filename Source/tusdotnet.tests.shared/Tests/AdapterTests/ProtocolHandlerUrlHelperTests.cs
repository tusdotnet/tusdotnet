#if NETCOREAPP3_1_OR_GREATER

using Shouldly;
using tusdotnet.Adapters;
using Xunit;

namespace tusdotnet.test.Tests.AdapterTests
{
    public class ProtocolHandlerUrlHelperTests
    {
        [Theory]
        [InlineData("https://localhost/files/file1", "/files", null, "file1")]
        [InlineData("https://localhost/files/file1/", "/files", null, "file1")]
        [InlineData("https://localhost/files/", "/files", null, "")]
        [InlineData("https://localhost/files", "/files", null, "")]
        [InlineData("https://localhost/FILES/File1", "/files", null, "File1")]
        [InlineData("https://localhost/mybase/files/file1", "/files", "/mybase", "file1")]
        [InlineData("https://localhost/file1", "/", null, "file1")]
        [InlineData("https://localhost/", "/", null, "")]
        public void ParseFileId_Returns_The_File_Id_From_The_Request_Url(
            string requestUrl,
            string configUrlPath,
            string requestPathBase,
            string expectedFileId
        )
        {
            var context = UrlHelperTestContext.Create(
                requestUrl,
                configUrlPath,
                ProtocolHandlerUrlHelper.Instance,
                requestPathBase
            );

            ProtocolHandlerUrlHelper.Instance.ParseFileId(context).ShouldBe(expectedFileId);
        }

        [Theory]
        [InlineData("https://localhost/files", "/files", null, true)]
        [InlineData("https://localhost/files/", "/files", null, true)]
        [InlineData("https://localhost/FILES", "/files", null, true)]
        [InlineData("https://localhost/files?query=1", "/files", null, true)]
        [InlineData("https://localhost/files/file1", "/files", null, false)]
        [InlineData("https://localhost/mybase/files", "/files", "/mybase", true)]
        [InlineData("https://localhost/mybase/files/", "/files", "/mybase/", true)]
        [InlineData("https://localhost/files", "/files", "/mybase", false)]
        [InlineData("https://localhost/mybase/files/file1", "/files", "/mybase", false)]
        [InlineData("https://localhost/", "/", null, true)]
        [InlineData("https://localhost/mybase", "/", "/mybase", true)]
        public void UrlMatchesUrlPath_Matches_The_Endpoint_Url(
            string requestUrl,
            string configUrlPath,
            string requestPathBase,
            bool expected
        )
        {
            var context = UrlHelperTestContext.Create(
                requestUrl,
                configUrlPath,
                ProtocolHandlerUrlHelper.Instance,
                requestPathBase
            );

            ProtocolHandlerUrlHelper.Instance.UrlMatchesUrlPath(context).ShouldBe(expected);
        }

        [Theory]
        [InlineData("https://localhost/files/file1", "/files", null, true)]
        [InlineData("https://localhost/files/file1/", "/files", null, true)]
        [InlineData("https://localhost/FILES/File1", "/files", null, true)]
        [InlineData("https://localhost/files", "/files", null, false)]
        [InlineData("https://localhost/files/", "/files", null, false)]
        [InlineData("https://localhost/files?query=1", "/files", null, false)]
        [InlineData("https://localhost/other/file1", "/files", null, false)]
        [InlineData("https://localhost/mybase/files/file1", "/files", "/mybase", true)]
        [InlineData("https://localhost/mybase/files", "/files", "/mybase", false)]
        [InlineData("https://localhost/files/file1", "/files", "/mybase", false)]
        [InlineData("https://localhost/file1", "/", null, true)]
        [InlineData("https://localhost/", "/", null, false)]
        [InlineData("https://localhost/mybase/file1", "/", "/mybase", true)]
        [InlineData("https://localhost/mybase", "/", "/mybase", false)]
        public void UrlMatchesFileIdUrl_Matches_Urls_With_A_File_Id(
            string requestUrl,
            string configUrlPath,
            string requestPathBase,
            bool expected
        )
        {
            var context = UrlHelperTestContext.Create(
                requestUrl,
                configUrlPath,
                ProtocolHandlerUrlHelper.Instance,
                requestPathBase
            );

            ProtocolHandlerUrlHelper.Instance.UrlMatchesFileIdUrl(context).ShouldBe(expected);
        }
    }
}

#endif
