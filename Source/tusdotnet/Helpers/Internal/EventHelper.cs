using System;
using System.Threading.Tasks;
using tusdotnet.Adapters;
using tusdotnet.Extensions;
using tusdotnet.Models;
using tusdotnet.Models.Configuration;

namespace tusdotnet.Helpers
{
    internal static class EventHelper
    {
        internal static Task<ResultType> Validate<T>(
            ContextAdapter context,
            Action<T> configure = null
        )
            where T : ValidationContext<T>, new()
        {
            var handler = GetHandlerFromEvents<T>(context.Configuration.Events);

            if (handler == null)
                return TaskHelper.ContinueExecution;

            return ValidateCore(handler, context, configure);
        }

        private static async Task<ResultType> ValidateCore<T>(
            Func<T, Task> handler,
            ContextAdapter context,
            Action<T> configure
        )
            where T : ValidationContext<T>, new()
        {
            var eventContext = EventContext<T>.Create(context, configure);

            await handler(eventContext);

            if (eventContext.HasFailed)
            {
                var includeTusResumableHeaderInResponse = true;
                // Do not leak information on the tus endpoint during authorization.
                if (eventContext is EventContext<AuthorizeContext>)
                {
                    includeTusResumableHeaderInResponse = false;
                }
                context.Response.Error(
                    eventContext.StatusCode,
                    eventContext.ErrorMessage,
                    includeTusResumableHeaderInResponse
                );
                return ResultType.StopExecution;
            }

            return ResultType.ContinueExecution;
        }

        internal static Task Notify<T>(ContextAdapter context, Action<T> configure = null)
            where T : EventContext<T>, new()
        {
            var handler = GetHandlerFromEvents<T>(context.Configuration.Events);

            if (handler == null)
                return TaskHelper.Completed;

            return NotifyCore(handler, context, configure);
        }

        private static async Task NotifyCore<T>(
            Func<T, Task> handler,
            ContextAdapter context,
            Action<T> configure
        )
            where T : EventContext<T>, new()
        {
            var eventContext = EventContext<T>.Create(context, configure);
            await handler(eventContext);
        }

        private static Func<T, Task> GetHandlerFromEvents<T>(Events events)
            where T : EventContext<T>, new()
        {
            if (events == null)
            {
                return null;
            }

            var t = typeof(T);

            if (t == typeof(AuthorizeContext))
                return (Func<T, Task>)events.OnAuthorizeAsync;

            if (t == typeof(BeforeCreateContext))
                return (Func<T, Task>)events.OnBeforeCreateAsync;

            if (t == typeof(CreateCompleteContext))
                return (Func<T, Task>)events.OnCreateCompleteAsync;

            if (t == typeof(BeforeWriteContext))
                return (Func<T, Task>)events.OnBeforeWriteAsync;

            if (t == typeof(BeforeDeleteContext))
                return (Func<T, Task>)events.OnBeforeDeleteAsync;

            if (t == typeof(DeleteCompleteContext))
                return (Func<T, Task>)events.OnDeleteCompleteAsync;

            return null;
        }

        internal static async Task NotifyFileComplete(
            ContextAdapter context,
            Action<FileCompleteContext> configure = null
        )
        {
            // Remember that the upload completed even if no event handler is registered so that
            // TusHandleRequestResult can expose the completed file.
            context.IsFileComplete = true;

#pragma warning disable CS0618 // Type or member is obsolete
            if (
                context.Configuration.OnUploadCompleteAsync == null
                && context.Configuration.Events?.OnFileCompleteAsync == null
            )
            {
                return;
            }

            var eventContext = FileCompleteContext.Create(context, configure);

            if (context.Configuration.OnUploadCompleteAsync != null)
            {
                await context.Configuration.OnUploadCompleteAsync(
                    eventContext.FileId,
                    eventContext.Store,
                    eventContext.CancellationToken
                );
            }
#pragma warning restore CS0618 // Type or member is obsolete

            if (context.Configuration.Events?.OnFileCompleteAsync != null)
            {
                await context.Configuration.Events.OnFileCompleteAsync(eventContext);
            }
        }
    }
}
