using Shop.Application.Features.Orders;
using Shop.Domain.Enums;

namespace Shop.Application.Abstractions
{
    public interface IOrderRepository
    {
        Task<bool> TryInsertPendingAsync(PurchaseCommand command, CancellationToken ct);
        Task<OrderDto?> FindByKeyAsync(long userId, string idempotencyKey, CancellationToken ct);
        Task<bool> TryDecreaseStockAsync(long productId, int quantity, CancellationToken ct);
        Task<bool> ProductExistsAsync(long productId, CancellationToken ct);
        Task MarkProcessedAsync(Guid orderId, OrderStatus status, RejectionReason? reason, DateTimeOffset processedAt, CancellationToken ct);
    }
}
