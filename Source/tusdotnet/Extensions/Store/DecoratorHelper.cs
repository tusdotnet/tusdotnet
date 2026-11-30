#nullable enable
using tusdotnet.Models;

namespace tusdotnet.Extensions.Store
{
    internal static class DecoratorHelper
    {
        internal static TResult? FindOfType<TInput, TResult>(TInput? input)
            where TResult : class
            where TInput : class
        {
            while (input is not null)
            {
                if (input is TResult t)
                {
                    return t;
                }

                input = input is IDecorator<TInput> decorator ? decorator.Decorated : null;
            }

            return null;
        }
    }
}
