
namespace Shop.Application.Features.Orders
{
    public record PurchaseCommand(
        Guid OrderId, 
        long UserId, 
        string IdempotencyKey, 
        long ProductId, 
        int Quantity, 
        DateTimeOffset CreatedAt
    );
}
