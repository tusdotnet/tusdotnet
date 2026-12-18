#if NET6_0_OR_GREATER

using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using tusdotnet.Extensions;
using tusdotnet.Interfaces;
using tusdotnet.Models;

namespace tusdotnet.test
{
    /// <summary>
    /// Controller that forwards all requests to <see cref="ITusProtocolHandler"/>.
    /// Used to verify that tus requests can be handled from an MVC controller using attribute routing.
    /// </summary>
    [ApiController]
    [Route("files")]
    public class TusController : ControllerBase
    {
        private readonly ITusProtocolHandler _tusProtocolHandler;

        private readonly TusEndpointConfiguration _tusEndpointConfiguration;

        public TusController(
            ITusProtocolHandler tusProtocolHandler,
            TusEndpointConfiguration tusEndpointConfiguration
        )
        {
            _tusProtocolHandler = tusProtocolHandler;
            _tusEndpointConfiguration = tusEndpointConfiguration;
        }

        // Only the request methods used by the tus protocol are needed. The other verbs are added to
        // show that tusdotnet ignores them and answers 404 Not Found for anything that is not a tus request.
        [Route("{fileId?}")]
        [AcceptVerbs("POST", "PATCH", "HEAD", "DELETE", "OPTIONS", "GET", "PUT")]
        public async Task<IActionResult> Handle(string fileId)
        {
            var result = await _tusProtocolHandler.HandleAsync(
                HttpContext,
                _tusEndpointConfiguration
            );

            return result.ToActionResult();
        }
    }
}

#endif
