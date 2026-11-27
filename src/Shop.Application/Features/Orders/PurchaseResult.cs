namespace Shop.Application.Features.Orders
{
    public record PurchaseResult(
        PurchaseOutcome Outcome,
        OrderDto? Order
    );
}
