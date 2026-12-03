using Shop.Application.Features.Orders;

namespace Shop.Application.Abstractions
{
    public interface IOrderRequestPublisher
    {
        Task PublishAsync(OrderRequested message, string correlationId, CancellationToken ct);
    }
}
