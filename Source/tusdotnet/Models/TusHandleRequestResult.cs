using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using tusdotnet.Adapters;
using tusdotnet.Interfaces;

namespace tusdotnet.Models
{
    /// <summary>
    /// Result of handling a request using <c>ITusProtocolHandler</c>.
    /// Use the extension methods in <c>tusdotnet.Extensions.TusHandleRequestResultExtensions</c>
    /// (<c>ToActionResult</c> and <c>ToResult</c>) to write the result to the response
    /// from an MVC controller or a minimal API endpoint.
    /// </summary>
    public sealed class TusHandleRequestResult
    {
        private static readonly Task<ITusFile> _completedNullFileTask = Task.FromResult<ITusFile>(
            null
        );

        private readonly ITusStore _store;
        private readonly string _fileId;
        private readonly bool _isUploadComplete;

        /// <summary>
        /// <c>true</c> if the request was handled by tusdotnet; <c>false</c> if it was not a tus
        /// request and the caller should continue processing (e.g. call next middleware or return 404).
        /// </summary>
        public bool IsHandled { get; }

        /// <summary>
        /// <c>true</c> if this request completed an upload, i.e. the file is now fully uploaded.
        /// Use <see cref="GetFileAsync"/> to get the completed file.
        /// </summary>
        public bool IsUploadComplete => _isUploadComplete;

        /// <summary>
        /// The HTTP status code to return to the client. Only relevant when <see cref="IsHandled"/> is <c>true</c>.
        /// </summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>
        /// Response headers to return to the client. Only relevant when <see cref="IsHandled"/> is <c>true</c>.
        /// </summary>
        public IReadOnlyDictionary<string, string> Headers { get; }

        /// <summary>
        /// Optional response body message. Only relevant when <see cref="IsHandled"/> is <c>true</c>.
        /// Will be <c>null</c> for successful responses.
        /// </summary>
        public string Message { get; }

        /// <summary>
        /// Gets the file that was completed by this request.
        /// Returns <c>null</c> if this request did not complete an upload, if the store does not
        /// support reading files or if the file was not found.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token to use when reading the file.</param>
        /// <returns>The completed file or <c>null</c>.</returns>
        public Task<ITusFile> GetFileAsync(CancellationToken cancellationToken = default)
        {
            if (
                !_isUploadComplete
                || string.IsNullOrEmpty(_fileId)
                || _store is not ITusReadableStore readableStore
            )
            {
                return _completedNullFileTask;
            }

            return readableStore.GetFileAsync(_fileId, cancellationToken);
        }

        internal static TusHandleRequestResult NotHandled { get; } =
            new(false, 0, null, null, null, null, false);

        internal static TusHandleRequestResult FromResponse(
            ResponseAdapter response,
            ITusStore store,
            string fileId,
            bool isUploadComplete
        ) =>
            new(
                true,
                response.Status,
                response.Headers,
                response.Message,
                store,
                fileId,
                isUploadComplete
            );

        private TusHandleRequestResult(
            bool isHandled,
            HttpStatusCode statusCode,
            IReadOnlyDictionary<string, string> headers,
            string message,
            ITusStore store,
            string fileId,
            bool isUploadComplete
        )
        {
            _store = store;
            _fileId = fileId;
            _isUploadComplete = isUploadComplete;
            IsHandled = isHandled;
            StatusCode = statusCode;
            Headers = headers ?? new Dictionary<string, string>();
            Message = message;
        }
    }
}
