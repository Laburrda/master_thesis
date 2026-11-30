using System.ComponentModel.DataAnnotations;

namespace Shop.Api.Common.Contracts.Orders
{
    public record CreateOrderRequest(
        [Range(1, long.MaxValue, ErrorMessage = "productId must be greater than 0.")] long ProductId,
        [Range(1, 5, ErrorMessage = "quantity must be between 1 and 5.")] int Quantity
    );
}
