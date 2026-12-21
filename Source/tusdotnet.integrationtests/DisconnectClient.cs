using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace tusdotnet.integrationtests
{
    /// <summary>
    /// Drives a raw TCP client against <see cref="DisconnectHarness"/>. The PATCH declares a body
    /// ten times larger than the payload that is actually sent, so the connection can be cut, or
    /// go silent, while the server still expects more data.
    /// </summary>
    internal sealed class DisconnectClient : IDisposable
    {
        private readonly Uri _baseAddress;
        private readonly HttpClient _http = new();

        internal DisconnectClient(Uri baseAddress) => _baseAddress = baseAddress;

        /// <summary>
        /// Sends the payload and resets the connection (RST) once the server has buffered data,
        /// then waits for the server to finish the request.
        /// </summary>
        internal async Task UploadAndResetAsync(DisconnectRun run, byte[] payload)
        {
            var (tcp, sendTask) = await StartPartialPatchAsync(payload);

            try
            {
                await WaitWithTimeoutAsync(run.DataBuffered.Task, TimeSpan.FromSeconds(10));

                tcp.Client.LingerState = new LingerOption(enable: true, seconds: 0);
                tcp.Dispose();

                await IgnoreSendFailureAsync(sendTask);
                await WaitWithTimeoutAsync(run.Drained.Task, TimeSpan.FromSeconds(10));
            }
            finally
            {
                tcp.Dispose();
                await IgnoreSendFailureAsync(sendTask);
            }
        }

        /// <summary>
        /// Sends the payload and then half-closes the connection (FIN) while the server still
        /// expects the rest of the body. The receive side is kept open so the server can answer.
        /// </summary>
        internal async Task UploadAndHalfCloseAsync(DisconnectRun run, byte[] payload)
        {
            var (tcp, sendTask) = await StartPartialPatchAsync(payload);

            try
            {
                await WaitWithTimeoutAsync(run.DataBuffered.Task, TimeSpan.FromSeconds(10));

                // The FIN is queued behind the bytes already handed to the socket, so the server
                // sees the rest of the payload and then end of body while Content-Length says there
                // is more to come. The store keeps reading after the threshold, which is what lets
                // the send drain instead of deadlocking on backpressure.
                tcp.Client.Shutdown(SocketShutdown.Send);

                await WaitWithTimeoutAsync(run.Drained.Task, TimeSpan.FromSeconds(10));

                await IgnoreSendFailureAsync(sendTask);
            }
            finally
            {
                tcp.Dispose();
                await IgnoreSendFailureAsync(sendTask);
            }
        }

        /// <summary>
        /// Sends the payload and then nothing at all, keeping the connection open, so that
        /// ClientReadTimeout is the only thing that can end the upload.
        /// </summary>
        internal async Task UploadAndTimeoutAsync(DisconnectRun run, byte[] payload)
        {
            var (tcp, sendTask) = await StartPartialPatchAsync(payload);

            try
            {
                await IgnoreSendFailureAsync(sendTask);

                await WaitWithTimeoutAsync(run.Drained.Task, TimeSpan.FromSeconds(20));
            }
            finally
            {
                tcp.Dispose();
                await IgnoreSendFailureAsync(sendTask);
            }
        }

        /// <summary>
        /// Performs a normal, complete PATCH. Used as the control case: everything works and the
        /// assertions are not passing because the store never reached a normal end of body.
        /// </summary>
        internal async Task UploadCompletelyAsync(DisconnectRun run, byte[] payload)
        {
            var target = await CreateUploadAsync(payload.Length);

            using var patch = new HttpRequestMessage(new HttpMethod("PATCH"), target);
            patch.Headers.Add("Tus-Resumable", "1.0.0");
            patch.Headers.Add("Upload-Offset", "0");
            patch.Content = new ByteArrayContent(payload);
            patch.Content.Headers.ContentType = new MediaTypeHeaderValue(
                "application/offset+octet-stream"
            );

            using var response = await _http.SendAsync(patch);
            run.ResponseStatusCode = (int)response.StatusCode;
            run.ResponseUploadOffset = response.Headers.TryGetValues(
                "Upload-Offset",
                out var values
            )
                ? string.Join(",", values)
                : null;
        }

        private async Task<(TcpClient tcp, Task sendTask)> StartPartialPatchAsync(byte[] payload)
        {
            var target = await CreateUploadAsync(payload.Length * 10);

            var tcp = new TcpClient { NoDelay = true };

            try
            {
                await tcp.ConnectAsync(target.Host, target.Port);
                var stream = tcp.GetStream();

                // The send must run in the background: the store deliberately stops consuming at the
                // threshold until the connection is cut, so awaiting it here would deadlock on
                // backpressure.
                var sendTask = Task.Run(async () =>
                {
                    var head = Encoding.ASCII.GetBytes(
                        $"PATCH {target.PathAndQuery} HTTP/1.1\r\nHost: {target.Authority}\r\n"
                            + "Tus-Resumable: 1.0.0\r\n"
                            + "Upload-Offset: 0\r\n"
                            + "Content-Type: application/offset+octet-stream\r\n"
                            + $"Content-Length: {payload.Length * 10}\r\n"
                            + "Connection: keep-alive\r\n\r\n"
                    );
                    await stream.WriteAsync(head);
                    await stream.WriteAsync(payload);
                    await stream.FlushAsync();
                });

                return (tcp, sendTask);
            }
            catch
            {
                tcp.Dispose();
                throw;
            }
        }

        private async Task<Uri> CreateUploadAsync(long uploadLength)
        {
            using var create = new HttpRequestMessage(
                HttpMethod.Post,
                new Uri(_baseAddress, "/files")
            );
            create.Headers.Add("Tus-Resumable", "1.0.0");
            create.Headers.Add("Upload-Length", uploadLength.ToString());

            using var response = await _http.SendAsync(create);
            response.EnsureSuccessStatusCode();

            var location = response.Headers.Location;
            return location.IsAbsoluteUri ? location : new Uri(_baseAddress, location);
        }

        private static async Task WaitWithTimeoutAsync(Task task, TimeSpan timeout)
        {
            var completed = await Task.WhenAny(task, Task.Delay(timeout));
            if (completed != task)
            {
                throw new TimeoutException($"Timed out after {timeout} waiting for the server.");
            }

            await task;
        }

        private static async Task IgnoreSendFailureAsync(Task sendTask)
        {
            try
            {
                await sendTask;
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
        }

        public void Dispose() => _http.Dispose();
    }
}
