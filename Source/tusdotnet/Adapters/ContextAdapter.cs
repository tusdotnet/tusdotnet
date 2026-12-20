using System;
using System.Threading;
using Microsoft.AspNetCore.Http;
using tusdotnet.Helpers;
using tusdotnet.Models;
#if netfull
using Microsoft.Owin;
#endif
namespace tusdotnet.Adapters
{
    /// <summary>
    /// Context adapter that handles different pipeline contexts.
    /// </summary>
    internal sealed class ContextAdapter
    {
        public RequestAdapter Request { get; }

        // Note: Needs to be settable as we wish to reuse the context for multi intent handling, e.g. creation-with-upload.
        public ResponseAdapter Response { get; set; }

        public DefaultTusConfiguration Configuration { get; }

        public CancellationToken CancellationToken => ClientDisconnectGuard.GuardedToken;

        public HttpContext HttpContext { get; }

#if netfull

        public IOwinContext OwinContext { get; }
#endif

        public ParsedRequestHeaders ParsedRequest { get; }

        public ClientDisconnectGuardWithTimeout ClientDisconnectGuard { get; private set; }

        /// <summary>
        /// Cancelled when the file lock held by the current intent is lost.
        /// <see cref="CancellationToken.None"/> if no lock is held or the lock cannot be lost.
        /// </summary>
        public CancellationToken FileLockLostToken
        {
            get => _fileLockLostToken;
            set
            {
                _fileLockLostToken = value;

                // The guard must not treat a read cancelled by the lost lock as a client disconnect.
                if (ClientDisconnectGuard is not null)
                {
                    ClientDisconnectGuard.FileLockLostToken = value;
                }
            }
        }

        private CancellationToken _fileLockLostToken;

        /// <summary>
        /// <c>true</c> if the current request completed an upload.
        /// </summary>
        internal bool IsFileComplete { get; set; }

        private StoreAdapter _storeAdapter;
        public StoreAdapter StoreAdapter
        {
            get
            {
                return _storeAdapter ??= new StoreAdapter(
                    Configuration.Store,
                    Configuration.AllowedExtensions
                );
            }
            set
            {
                // Used from creation-with-upload to not have to allocate a new object.
                _storeAdapter = value;
            }
        }

        /// <summary>
        /// Get the current file id from the URL. If the setter is used it will override what is currently in the URL. This scenario is used from creation-with-upload when data should be written to a newly created file.
        /// </summary>
        public string FileId
        {
            get { return _fileId ??= UrlHelper.ParseFileId(this); }
            set { _fileId = value; }
        }
        private string _fileId;

        /// <summary>
        /// Value specified in DefaultTusConfiguration.UrlPath, the one determined by endpoint routing to be the equivalent of the UrlPath property or the UrlPath of the TusEndpointConfiguration when using ITusProtocolHandler.
        /// </summary>
        public string ConfigUrlPath => _configUrlPath;
        private readonly string _configUrlPath;
        private readonly string _requestPathBase;
        private string _resolvedEndpointUrl;

        public IUrlHelper UrlHelper { get; }

        public ContextAdapter(
            string configUrlPath,
            string requestPathBase,
            IUrlHelper urlHelper,
            RequestAdapter request,
            DefaultTusConfiguration config,
            HttpContext httpContext
        )
        {
            _configUrlPath = configUrlPath;
            _requestPathBase = requestPathBase;
            UrlHelper = urlHelper;
            Request = request;
            Configuration = config;
            HttpContext = httpContext;

            ParsedRequest = new ParsedRequestHeaders();

            if (httpContext is not null)
            {
                SetupClientDisconnectGuard(httpContext.RequestAborted, config.ClientReadTimeout);
                httpContext.RequestAborted = ClientDisconnectGuard.GuardedToken;
            }
        }

#if netfull

        public ContextAdapter(
            string configUrlPath,
            IUrlHelper urlHelper,
            RequestAdapter request,
            DefaultTusConfiguration config,
            IOwinContext owinContext
        )
            : this(
                configUrlPath,
                requestPathBase: null,
                urlHelper,
                request,
                config,
                null as HttpContext
            )
        {
            OwinContext = owinContext;

            SetupClientDisconnectGuard(owinContext.Request.CallCancelled, config.ClientReadTimeout);
            owinContext.Request.CallCancelled = ClientDisconnectGuard.GuardedToken;
        }
#endif

        public string CreateFileLocation(string fileId)
        {
            return $"{ResolveEndpointUrlWithoutTrailingSlash()}/{fileId}";
        }

        public string ResolveEndpointUrlWithoutTrailingSlash()
        {
            return _resolvedEndpointUrl ??= ResolveEndpointUrl(
                _configUrlPath,
                _requestPathBase
            );
        }

        private static string ResolveEndpointUrl(string configUrlPath, string requestPathBase)
        {
            if (string.IsNullOrWhiteSpace(requestPathBase))
                return configUrlPath.TrimEnd('/');

            var pathBase = requestPathBase.TrimEnd('/');
            var configPath = configUrlPath.Trim('/');

            return configPath.Length == 0 ? pathBase : $"{pathBase}/{configPath}";
        }

        private void SetupClientDisconnectGuard(
            CancellationToken? tokenToMonitor,
            TimeSpan executionTimeout
        )
        {
            if (tokenToMonitor is null)
                return;

            ClientDisconnectGuard = new ClientDisconnectGuardWithTimeout(
                executionTimeout,
                tokenToMonitor.Value
            );
        }
    }
}
