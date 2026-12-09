using System;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace tusdotnet.integrationtests
{
    /// <summary>
    /// Drives a raw TCP client against <see cref="DisconnectHarness"/>: sends an upload with a
    /// Content-Length larger than the payload, waits until the server has buffered data, then
    /// sends an RST and waits for the server to drain.
    /// </summary>
    internal sealed class DisconnectClient : IDisposable
    {
        private readonly Uri _baseAddress;
        private readonly HttpClient _http = new();

        internal DisconnectClient(Uri baseAddress) => _baseAddress = baseAddress;

        internal Task<DisconnectRun> UploadPipeAndResetAsync(DisconnectRun run, byte[] payload) =>
            UploadAndResetAsync(run, payload, "upload");

        internal Task<DisconnectRun> UploadStreamAndResetAsync(DisconnectRun run, byte[] payload) =>
            UploadAndResetAsync(run, payload, "upload-stream");

        private async Task<DisconnectRun> UploadAndResetAsync(
            DisconnectRun run,
            byte[] payload,
            string uploadPath
        )
        {
            var tcp = new TcpClient { NoDelay = true };
            await tcp.ConnectAsync(_baseAddress.Host, _baseAddress.Port);
            var stream = tcp.GetStream();

            // The send must run in the background: the server deliberately stops consuming at the
            // threshold until the RST arrives, so awaiting it here would deadlock on backpressure.
            var sendTask = Task.Run(async () =>
            {
                var head = Encoding.ASCII.GetBytes(
                    $"POST /{uploadPath}/{run.RunId} HTTP/1.1\r\n"
                        + $"Host: {_baseAddress.Authority}\r\n"
                        + "Content-Type: application/octet-stream\r\n"
                        + $"Content-Length: {payload.Length * 10}\r\n"
                        + "Connection: keep-alive\r\n\r\n"
                );
                await stream.WriteAsync(head);
                await stream.WriteAsync(payload);
                await stream.FlushAsync();
            });

            (await _http.GetAsync(new Uri(_baseAddress, $"/wait/{run.RunId}"))).EnsureSuccessStatusCode();

            tcp.Client.LingerState = new LingerOption(enable: true, seconds: 0);
            tcp.Dispose();

            try { await sendTask; }
            catch (IOException) { }
            catch (ObjectDisposedException) { }

            await WaitWithTimeoutAsync(run.Drained.Task, TimeSpan.FromSeconds(10));
            return run;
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

        internal async Task<DisconnectRun> UploadThroughTusAndResetAsync(DisconnectRun run, byte[] payload)
        {
            using var create = new HttpRequestMessage(HttpMethod.Post, new Uri(_baseAddress, "/files"));
            create.Headers.Add("Tus-Resumable", "1.0.0");
            create.Headers.Add("Upload-Length", payload.Length.ToString());
            var createResponse = await _http.SendAsync(create);
            createResponse.EnsureSuccessStatusCode();
            var location = createResponse.Headers.Location;
            var target = location.IsAbsoluteUri ? location : new Uri(_baseAddress, location);

            var tcp = new TcpClient { NoDelay = true };
            await tcp.ConnectAsync(target.Host, target.Port);
            var stream = tcp.GetStream();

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

            await WaitWithTimeoutAsync(run.DataBuffered.Task, TimeSpan.FromSeconds(10));

            tcp.Client.LingerState = new LingerOption(enable: true, seconds: 0);
            tcp.Dispose();

            try { await sendTask; }
            catch (IOException) { }
            catch (ObjectDisposedException) { }

            await WaitWithTimeoutAsync(run.Drained.Task, TimeSpan.FromSeconds(10));
            return run;
        }

        public void Dispose() => _http.Dispose();
    }
}
