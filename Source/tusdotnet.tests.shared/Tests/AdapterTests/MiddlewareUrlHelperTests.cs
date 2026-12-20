using Shouldly;
using tusdotnet.Adapters;
using Xunit;

namespace tusdotnet.test.Tests.AdapterTests
{
    public class MiddlewareUrlHelperTests
    {
        [Theory]
        [InlineData("https://localhost/files/file1", "/files", "file1")]
        [InlineData("https://localhost/files/file1/", "/files", "file1")]
        [InlineData("https://localhost/files/", "/files", "")]
        [InlineData("https://localhost/files", "/files", "")]
        [InlineData("https://localhost/FILES/File1", "/files", "File1")]
        [InlineData("https://localhost/mybase/files/file1", "/mybase/files", "file1")]
        [InlineData("https://localhost/file1", "/", "file1")]
        public void ParseFileId_Returns_The_File_Id_From_The_Request_Url(
            string requestUrl,
            string configUrlPath,
            string expectedFileId
        )
        {
            var context = UrlHelperTestContext.Create(
                requestUrl,
                configUrlPath,
                MiddlewareUrlHelper.Instance
            );

            MiddlewareUrlHelper.Instance.ParseFileId(context).ShouldBe(expectedFileId);
        }

        [Theory]
        [InlineData("https://localhost/files", "/files", true)]
        [InlineData("https://localhost/files/", "/files", true)]
        [InlineData("https://localhost/files", "/files/", true)]
        [InlineData("https://localhost/FILES", "/files", true)]
        [InlineData("https://localhost/files?query=1", "/files", true)]
        [InlineData("https://localhost/files/file1", "/files", false)]
        [InlineData("https://localhost/files2", "/files", false)]
        [InlineData("https://localhost/mybase/files", "/mybase/files", true)]
        [InlineData("https://localhost/file1", "/", false)]
        public void UrlMatchesUrlPath_Matches_The_Configured_Url_Path(
            string requestUrl,
            string configUrlPath,
            bool expected
        )
        {
            var context = UrlHelperTestContext.Create(
                requestUrl,
                configUrlPath,
                MiddlewareUrlHelper.Instance
            );

            MiddlewareUrlHelper.Instance.UrlMatchesUrlPath(context).ShouldBe(expected);
        }

        [Theory]
        [InlineData("https://localhost/files/file1", "/files", true)]
        [InlineData("https://localhost/files/file1/", "/files", true)]
        [InlineData("https://localhost/FILES/File1", "/files", true)]
        [InlineData("https://localhost/files", "/files", false)]
        [InlineData("https://localhost/files/", "/files", false)]
        [InlineData("https://localhost/files?query=1", "/files", false)]
        [InlineData("https://localhost/other/file1", "/files", false)]
        [InlineData("https://localhost/mybase/files/file1", "/mybase/files", true)]
        [InlineData("https://localhost/file1", "/", true)]
        [InlineData("https://localhost/", "/", false)]
        public void UrlMatchesFileIdUrl_Matches_Urls_With_A_File_Id(
            string requestUrl,
            string configUrlPath,
            bool expected
        )
        {
            var context = UrlHelperTestContext.Create(
                requestUrl,
                configUrlPath,
                MiddlewareUrlHelper.Instance
            );

            MiddlewareUrlHelper.Instance.UrlMatchesFileIdUrl(context).ShouldBe(expected);
        }
    }
}
