#if NETCOREAPP3_1_OR_GREATER
using System;
using Microsoft.AspNetCore.Http;
using Shouldly;
using tusdotnet.Models;
using Xunit;

namespace tusdotnet.test.Tests.ModelTests
{
    public class TusEndpointConfigurationTests
    {
        [Fact]
        public void Throws_If_UrlPath_Is_Null()
        {
            Should.Throw<ArgumentNullException>(() => new TusEndpointConfiguration(null));
        }

        [Theory]
        [InlineData("")]
        [InlineData(" ")]
        public void Throws_If_UrlPath_Is_Empty(string urlPath)
        {
            Should.Throw<ArgumentException>(() => new TusEndpointConfiguration(urlPath));
        }

        [Fact]
        public void Throws_If_PathString_UrlPath_Is_Empty()
        {
            Should.Throw<ArgumentException>(
                () => new TusEndpointConfiguration(PathString.Empty)
            );
        }

        [Theory]
        [InlineData("files")]
        [InlineData("///")]
        [InlineData("//files")]
        [InlineData("/files//other")]
        [InlineData("/files/./other")]
        [InlineData("/files/../other")]
        [InlineData("/files?query=1")]
        [InlineData("/files#fragment")]
        [InlineData("/files\\other")]
        [InlineData("/files /other")]
        public void Throws_If_UrlPath_Is_Not_A_Valid_Absolute_Path(string urlPath)
        {
            Should.Throw<ArgumentException>(() => new TusEndpointConfiguration(urlPath));
        }

        [Theory]
        [InlineData("/files", "/files")]
        [InlineData("/", "/")]
        [InlineData("/files/", "/files")]
        [InlineData("/files/uploads/", "/files/uploads")]
        public void Keeps_The_Provided_UrlPath_Without_Trailing_Slash(
            string urlPath,
            string expectedUrlPath
        )
        {
            new TusEndpointConfiguration(urlPath).UrlPath.Value.ShouldBe(expectedUrlPath);
            new TusEndpointConfiguration(new PathString(urlPath))
                .UrlPath.Value.ShouldBe(expectedUrlPath);
        }
    }
}
#endif
