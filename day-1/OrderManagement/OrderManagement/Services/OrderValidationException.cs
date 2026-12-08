
namespace OrderManagement.Services;

public class OrderValidationException : Exception
{
    public OrderValidationException(string message)
        : base(message)
    {
    }
}
