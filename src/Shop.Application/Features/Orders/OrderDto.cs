using Shop.Domain.Enums;

namespace Shop.Application.Features.Orders
{
    public record OrderDto(
        Guid OrderId,
        long ProductId,
        int Quantity,
        OrderStatus Status,
        RejectionReason? RejectionReason,
        DateTimeOffset CreatedAt,
        DateTimeOffset? ProcessedAt
    );
}
