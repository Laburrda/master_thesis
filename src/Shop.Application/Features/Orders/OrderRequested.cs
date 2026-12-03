namespace Shop.Application.Features.Orders
{
    public record OrderRequested(
        Guid OrderId,
        long UserId,
        string IdempotencyKey,
        long ProductId,
        int Quantity,
        DateTimeOffset CreatedAt)
    {
        public PurchaseCommand ToPurchaseCommand() =>
            new(OrderId, UserId, IdempotencyKey, ProductId, Quantity, CreatedAt);
    }
}
