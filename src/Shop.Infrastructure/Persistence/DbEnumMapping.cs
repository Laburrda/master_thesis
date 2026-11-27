using Shop.Domain.Enums;

namespace Shop.Infrastructure.Persistence
{
    internal static class DbEnumMapping
    {
        public static string ToDb(OrderStatus status) => status switch
        {
            OrderStatus.Pending => "PENDING",
            OrderStatus.Confirmed => "CONFIRMED",
            OrderStatus.Rejected => "REJECTED",
            _ => throw new ArgumentOutOfRangeException(nameof(status), $"Invalid status: {status}")
        };

        public static OrderStatus OrderStatusFromDb(string status) => status switch
        {
            "PENDING" => OrderStatus.Pending,
            "CONFIRMED" => OrderStatus.Confirmed,
            "REJECTED" => OrderStatus.Rejected,
            _ => throw new ArgumentOutOfRangeException(nameof(status), $"Invalid status in database: {status}")
        };

        public static string? ToDb(RejectionReason? rejectionReason) => rejectionReason switch
        {
            null => null,
            RejectionReason.OutOfStock => "OUT_OF_STOCK",
            RejectionReason.ProductNotFound => "PRODUCT_NOT_FOUND",
            _ => throw new ArgumentOutOfRangeException(nameof(rejectionReason), $"Invalid rejection reason: {rejectionReason}")
        };

        public static RejectionReason? RejectionReasonFromDb(string? rejectionReason) => rejectionReason switch
        {
            null => null,
            "OUT_OF_STOCK" => RejectionReason.OutOfStock,
            "PRODUCT_NOT_FOUND" => RejectionReason.ProductNotFound,
            _ => throw new ArgumentOutOfRangeException(nameof(rejectionReason), $"Invalid rejection reason in database: {rejectionReason}")
        };
    }
}
