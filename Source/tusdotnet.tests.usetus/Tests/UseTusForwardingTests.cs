using System.Threading.Tasks;
using NSubstitute;
using Shouldly;
using tusdotnet.Helpers;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.Models.Configuration;
using tusdotnet.test.Data;
using tusdotnet.test.Extensions;
using Xunit;
#if netfull
using Owin;
#endif
#if netstandard
using Microsoft.AspNetCore.Builder;
#endif

namespace tusdotnet.test.Tests
{
    /// <summary>
    /// Tests that are specific to the UseTus middleware: requests that tusdotnet does not handle
    /// must be forwarded to the next middleware in the pipeline.
    /// </summary>
    public class UseTusForwardingTests
    {
        private bool _callForwarded;
        private bool _onAuthorizeWasCalled;

        [Fact]
        public async Task Creation_Ignores_Request_If_Url_Does_Not_Match()
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore, ITusCreationStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server.CreateRequest("/files").AddTusResumableHeader().SendAsync("POST");

            AssertAndResetForwardCall(false);

            await server
                .CreateRequest("/otherfiles")
                .AddHeader("Tus-Resumable", "1.0.0")
                .SendAsync("POST");

            AssertAndResetForwardCall(true);

            await server
                .CreateRequest("/files/testfile")
                .AddHeader("Tus-Resumable", "1.0.0")
                .SendAsync("POST");

            AssertAndResetForwardCall(true);
        }

        [Fact]
        public async Task Creation_Forwards_Calls_If_The_Store_Does_Not_Support_Creation()
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server.CreateRequest("/files").PostAsync();
            AssertAndResetForwardCall(true);
        }

        [Fact]
        public async Task Creation_Forwards_Calls_If_Creation_Extension_Is_Disabled()
        {
            var store = Substitute.For<ITusStore, ITusCreationStore>();
            var allowedExtensions = TusExtensions.All.Except(TusExtensions.Creation);
            using var server = TestServerFactory.CreateWithForwarding(
                store,
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true,
                allowedExtensions
            );

            await server.CreateRequest("/files").PostAsync();
            AssertAndResetForwardCall(true);
        }

        [Theory, XHttpMethodOverrideData]
        public async Task CreationDeferLength_Forwards_Calls_If_The_Store_Does_Not_Support_Creation(
            string methodToUse
        )
        {
            var callForwarded = false;

            var store = Substitute.For<ITusStore, ITusCreationDeferLengthStore>();

            using var server = TestServerFactory.Create(app =>
            {
                app.UseTus(context => new DefaultTusConfiguration
                {
                    UrlPath = "/files",
                    Store = store,
                });

                app.Run(ctx =>
                {
                    callForwarded = true;
                    return TaskHelper.Completed;
                });
            });

            await server
                .CreateRequest("/files")
                .AddTusResumableHeader()
                .OverrideHttpMethodIfNeeded("POST", methodToUse)
                .AddHeader("Upload-Defer-Length", "1")
                .SendAsync(methodToUse);

            callForwarded.ShouldBeTrue();
        }

        [Fact]
        public async Task GenericRequest_Ignores_Requests_Without_The_Tus_Resumable_Header()
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server.CreateRequest("/files").SendAsync("POST");
            AssertAndResetForwardCall(true);

            await server.CreateRequest("/files/testfile").SendAsync("HEAD");
            AssertAndResetForwardCall(true);

            // OPTIONS requests ignore the Tus-Resumable header according to spec.
            await server.CreateRequest("/files").SendAsync("OPTIONS");
            AssertAndResetForwardCall(false);
        }

        [Fact]
        public async Task GenericRequest_Ignores_Requests_Where_Method_Is_Not_Supported()
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server.CreateRequest("/files").AddTusResumableHeader().GetAsync();
            AssertAndResetForwardCall(true);

            await server.CreateRequest("/files/testfile").AddTusResumableHeader().GetAsync();
            AssertAndResetForwardCall(true);
        }

        [Theory]
        [XHttpMethodOverrideData]
        public async Task GenericRequest_Ignores_Request_If_Configuration_Factory_Returns_Null(
            string httpMethod
        )
        {
            using var server = TestServerFactory.CreateWithForwarding(
                null,
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            var request = await server
                .CreateRequest("/files")
                .AddTusResumableHeader()
                .SendAsync(httpMethod);
            AssertAndResetForwardCall(true);
        }

        [Fact]
        public async Task Head_Ignores_Request_If_Url_Does_Not_Match()
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server.CreateRequest("/files").AddTusResumableHeader().SendAsync("HEAD");
            AssertAndResetForwardCall(true);

            await server.CreateRequest("/files/testfile").AddTusResumableHeader().SendAsync("HEAD");
            AssertAndResetForwardCall(false);

            await server
                .CreateRequest("/otherfiles/testfile")
                .AddTusResumableHeader()
                .SendAsync("HEAD");
            AssertAndResetForwardCall(true);
        }

        [Fact]
        public async Task Options_Ignores_Request_If_Url_Does_Not_Match()
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server.CreateTusResumableRequest("/files").SendAsync("OPTIONS");
            AssertAndResetForwardCall(false);

            await server.CreateRequest("/files").SendAsync("OPTIONS");
            AssertAndResetForwardCall(false);

            await server.CreateTusResumableRequest("/otherfiles").SendAsync("OPTIONS");
            AssertAndResetForwardCall(true);

            await server.CreateTusResumableRequest("/files/testfile").SendAsync("OPTIONS");
            AssertAndResetForwardCall(true);
        }

        [Theory, XHttpMethodOverrideData]
        public async Task Termination_Forwards_Calls_If_The_Store_Does_Not_Support_Termination(
            string methodToUse
        )
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server
                .CreateRequest("/files/testfiledelete")
                .AddHeader("Tus-Resumable", "1.0.0")
                .OverrideHttpMethodIfNeeded("DELETE", methodToUse)
                .SendAsync(methodToUse);

            AssertAndResetForwardCall(true);
        }

        [Theory, XHttpMethodOverrideData]
        public async Task Termination_Forwards_Calls_If_Termination_Extension_Is_Disabled(
            string methodToUse
        )
        {
            var store = Substitute.For<ITusStore, ITusTerminationStore>();
            var extensions = TusExtensions.All.Except(TusExtensions.Termination);
            using var server = TestServerFactory.CreateWithForwarding(
                store,
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true,
                extensions
            );

            await server
                .CreateTusResumableRequest("/files/testfiledelete")
                .OverrideHttpMethodIfNeeded("DELETE", methodToUse)
                .SendAsync(methodToUse);

            AssertAndResetForwardCall(true);
        }

        [Theory, XHttpMethodOverrideData]
        public async Task Termination_Ignores_Request_If_Url_Does_Not_Match(string methodToUse)
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore, ITusTerminationStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server
                .CreateRequest("/files")
                .AddTusResumableHeader()
                .OverrideHttpMethodIfNeeded("DELETE", methodToUse)
                .SendAsync(methodToUse);
            AssertAndResetForwardCall(true);

            await server
                .CreateRequest("/files/testfiledelete")
                .AddTusResumableHeader()
                .OverrideHttpMethodIfNeeded("DELETE", methodToUse)
                .SendAsync(methodToUse);
            AssertAndResetForwardCall(false);

            await server
                .CreateRequest("/otherfiles/testfiledelete")
                .AddTusResumableHeader()
                .OverrideHttpMethodIfNeeded("DELETE", methodToUse)
                .SendAsync(methodToUse);
            AssertAndResetForwardCall(true);
        }

        [Fact]
        public async Task WriteFileStreams_Ignores_Request_If_Url_Does_Not_Match()
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server.CreateRequest("/files").AddTusResumableHeader().SendAsync("PATCH");
            AssertAndResetForwardCall(true);

            await server
                .CreateRequest("/files/testfile")
                .AddTusResumableHeader()
                .SendAsync("PATCH");
            AssertAndResetForwardCall(false);

            await server
                .CreateRequest("/otherfiles/testfile")
                .AddTusResumableHeader()
                .SendAsync("PATCH");
            AssertAndResetForwardCall(true);
        }

#if pipelines

        [Fact]
        public async Task WriteFilePipelines_Ignores_Request_If_Url_Does_Not_Match()
        {
            using var server = TestServerFactory.CreateWithForwarding(
                Substitute.For<ITusPipelineStore>(),
                () => _onAuthorizeWasCalled = true,
                () => _callForwarded = true
            );

            await server.CreateRequest("/files").AddTusResumableHeader().SendAsync("PATCH");
            AssertAndResetForwardCall(true);

            await server
                .CreateRequest("/files/testfile")
                .AddTusResumableHeader()
                .SendAsync("PATCH");
            AssertAndResetForwardCall(false);

            await server
                .CreateRequest("/otherfiles/testfile")
                .AddTusResumableHeader()
                .SendAsync("PATCH");
            AssertAndResetForwardCall(true);
        }
#endif

        private void AssertAndResetForwardCall(bool expectedCallForwarded)
        {
            _callForwarded.ShouldBe(expectedCallForwarded);
            _onAuthorizeWasCalled.ShouldBe(!expectedCallForwarded);

            _onAuthorizeWasCalled = false;
            _callForwarded = false;
        }
    }
}
