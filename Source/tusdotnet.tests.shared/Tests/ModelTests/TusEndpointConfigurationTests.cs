#if NETCOREAPP3_1_OR_GREATER
using System;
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

        [Theory]
        [InlineData("/files")]
        [InlineData("/")]
        public void Keeps_The_Provided_UrlPath(string urlPath)
        {
            new TusEndpointConfiguration(urlPath).UrlPath.ShouldBe(urlPath);
        }
    }
}
#endif
