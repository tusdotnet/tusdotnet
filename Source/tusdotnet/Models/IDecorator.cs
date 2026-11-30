namespace tusdotnet.Models
{
    internal interface IDecorator<T>
    {
        T Decorated { get; }
    }
}
