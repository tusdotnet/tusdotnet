using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace tusdotnet.Helpers
{
    internal partial class ClientDisconnectGuardWithTimeout
    {
        private readonly CancellationTokenSource _cts;
        private readonly TimeSpan _executionTimeout;

        internal CancellationToken GuardedToken { get; }

        /// <summary>
        /// Cancelled when the file lock held by the current intent is lost. Set through <see cref="Adapters.ContextAdapter.FileLockLostToken"/>.
        /// </summary>
        internal CancellationToken FileLockLostToken { get; set; }

        internal ClientDisconnectGuardWithTimeout(
            TimeSpan executionTimeout,
            CancellationToken tokenToMonitor
        )
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(tokenToMonitor);
            _executionTimeout = executionTimeout;

            GuardedToken = _cts.Token;
        }

        internal async Task<TResult> ExecuteTask<TState, TResult>(
            TState state,
            Func<TState, CancellationToken, Task<TResult>> operation,
            Func<TState, TResult> getDefaultValue,
            CancellationToken guardedToken
        )
        {
            try
            {
                return await ExecuteWithTimeout(state, operation, guardedToken);
            }
            catch (Exception exc) when (ClientDisconnected(exc, guardedToken))
            {
                return getDefaultValue(state);
            }
        }

#if pipelines

        internal async ValueTask<TResult> ExecuteValueTask<TState, TResult>(
            TState state,
            Func<TState, CancellationToken, ValueTask<TResult>> operation,
            Func<TState, TResult> getDefaultValue,
            CancellationToken guardedToken
        )
        {
            try
            {
                return await ExecuteWithTimeout(state, operation, guardedToken);
            }
            catch (Exception exc) when (ClientDisconnected(exc, guardedToken))
            {
                return getDefaultValue(state);
            }
        }

        internal void Execute<TState>(
            TState state,
            Action<TState> operation,
            CancellationToken guardedToken
        )
        {
            try
            {
                ExecuteWithTimeout(state, operation);
            }
            catch (Exception exc) when (ClientDisconnected(exc, guardedToken)) { }
        }

        internal TResult Execute<TState, TResult>(
            TState state,
            Func<TState, TResult> operation,
            Func<TState, TResult> getDefaultValue,
            CancellationToken guardedToken
        )
        {
            try
            {
                return ExecuteWithTimeout(state, operation);
            }
            catch (Exception exc) when (ClientDisconnected(exc, guardedToken))
            {
                return getDefaultValue(state);
            }
        }
#endif

        private bool ClientDisconnected(Exception exception, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                // Rethrow a read cancelled because the lock was lost, whether the store or the lock-lost guard
                // cancelled it, so the runner answers 409. Swallowed, it looks like the end of the body and the store
                // saves a partial write.
                return _cts.IsCancellationRequested || !FileLockLostToken.IsCancellationRequested;
            }

            if (IsTransportException(exception))
            {
                _cts.Cancel();
                return true;
            }

            return false;
        }

        private static bool IsTransportException(Exception exception)
        {
            // The request body is the only thing read through this guard, so an IOException here is the
            // transport failing. This covers every Kestrel disconnect type on every supported runtime,
            // as BadHttpRequestException (ASP.NET Core 1.1, 2.x and 3.0+) and ConnectionResetException
            // both derive from IOException. Do not widen this to all exceptions: InvalidOperationException
            // from misusing the reader (concurrent reads, AdvanceTo with a stale position) is our bug and
            // must keep bubbling.
            if (exception is IOException)
            {
                return true;
            }

            // Keep the historical name checks as a fallback in case a runtime's disconnect type does not
            // derive from IOException, so the behavior that worked before is preserved.
            // IsCancellationRequested is false when connecting directly to Kestrel in ASP.NET Core 1.1
            // (on netcoreapp1_1), and in some scenarios in ASP.NET Core 3.1 (on netcoreapp3_1).

            var exceptionName = exception.GetType().FullName;
            return exceptionName switch
            {
                "Microsoft.AspNetCore.Server.Kestrel.BadHttpRequestException" => true,
                "Microsoft.AspNetCore.Connections.ConnectionResetException" => true,
                _ => false,
            };
        }
    }
}
