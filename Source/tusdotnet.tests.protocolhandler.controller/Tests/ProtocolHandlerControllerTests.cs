using System.Net;
using System.Threading.Tasks;
using Shouldly;
using tusdotnet.Interfaces;
using tusdotnet.test.Extensions;
using tusdotnet.test.Helpers;
using Xunit;

namespace tusdotnet.test.Tests
{
    public class ProtocolHandlerControllerTests
    {
        [Theory]
        [InlineData("GET")]
        [InlineData("PUT")]
        public async Task Request_Methods_Not_Used_By_The_Tus_Protocol_Are_Ignored(string method)
        {
            using var server = TestServerFactory.Create(
                MockStoreHelper.CreateWithExtensions<ITusCreationStore>()
            );

            // GET and PUT are routed to the controller action but are not tus requests.
            var response = await server
                .CreateTusResumableRequest("/files")
                .AddHeader("Upload-Length", "100")
                .SendAsync(method);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
    }
}
