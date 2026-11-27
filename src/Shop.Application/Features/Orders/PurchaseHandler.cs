using Shop.Application.Abstractions;
using Shop.Domain.Enums;

namespace Shop.Application.Features.Orders
{
    public class PurchaseHandler
    {
        private readonly IOrderRepository _orders;
        private readonly IUnitOfWork _unitOfWork;

        public PurchaseHandler(IOrderRepository orders, IUnitOfWork unitOfWork)
        {
            _orders = orders;
            _unitOfWork = unitOfWork;
        }

        public async Task<PurchaseResult> ExecuteAsync(PurchaseCommand purchaseCommand, CancellationToken ct)
        {
            RejectionReason? reason = null;
            OrderStatus status;


            await _unitOfWork.BeginAsync(ct);

            if (! await _orders.TryInsertPendingAsync(purchaseCommand, ct))
            {
                var existing = await _orders.FindByKeyAsync(purchaseCommand.UserId, purchaseCommand.IdempotencyKey, ct)
                    // Insert conflicted on this key, so the row must exist; if not, the DB assumption is broken.
                    ?? throw new InvalidOperationException(
                        $"Order with idempotency key '{purchaseCommand.IdempotencyKey}' for user {purchaseCommand.UserId} not found after insert conflict.");

                return existing.ProductId == purchaseCommand.ProductId && existing.Quantity == purchaseCommand.Quantity
                    ? new PurchaseResult(PurchaseOutcome.Duplicate, existing)
                    : new PurchaseResult(PurchaseOutcome.KeyReused, null);
            }

            if (!await _orders.TryDecreaseStockAsync(purchaseCommand.ProductId, purchaseCommand.Quantity, ct))
            {
                status = OrderStatus.Rejected;

                reason = await _orders.ProductExistsAsync(purchaseCommand.ProductId, ct) ? RejectionReason.OutOfStock : RejectionReason.ProductNotFound;
            }
            else
            {
                status = OrderStatus.Confirmed;
            }

            var processedAt = DateTimeOffset.UtcNow;

            await _orders.MarkProcessedAsync(purchaseCommand.OrderId, status, reason, processedAt, ct);

            await _unitOfWork.CommitAsync(ct);

            return new PurchaseResult(PurchaseOutcome.Processed, new OrderDto(
                purchaseCommand.OrderId, purchaseCommand.ProductId, purchaseCommand.Quantity,
                status, reason, purchaseCommand.CreatedAt, processedAt));
        }
    }
}
