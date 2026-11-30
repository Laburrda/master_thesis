using Microsoft.AspNetCore.Mvc;
using Shop.Api.Common.Contracts.Orders;
using Shop.Api.Common.Controllers;
using Shop.Application.Features.Orders;
using Shop.Domain.Enums;

namespace Shop.Api.Sync.Controllers
{
    // Synchronous variant: the purchase runs inside the request and the client gets the final status.
    [ApiController]
    [Route("online-store-api/v1/orders")]
    public class OrderCommandController : OrderCommandControllerBase
    {
        private readonly PurchaseHandler _purchaseHandler;

        public OrderCommandController(PurchaseHandler purchaseHandler) => _purchaseHandler = purchaseHandler;

        [HttpPost]
        public async Task<IActionResult> Buy(
            [FromHeader(Name = "X-User-Id")] long? userId,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            [FromBody] CreateOrderRequest orderRequest,
            CancellationToken ct)
        {
            if (!TryValidateHeaders(userId, idempotencyKey, out var validUserId, out var validKey, out var error))
                return error;

            var orderId = OrderIdGenerator.From(validUserId, validKey);
            var createdAt = DateTimeOffset.UtcNow;

            var command = new PurchaseCommand(
                orderId, validUserId, validKey, orderRequest.ProductId,
                orderRequest.Quantity, createdAt);

            var result = await _purchaseHandler.ExecuteAsync(command, ct);
            return (result.Outcome, result.Order?.Status) switch
            {
                (PurchaseOutcome.Processed, OrderStatus.Confirmed) =>
                    CreatedAtRoute(OrderQueryController.GetByIdRouteName,
                        new { id = result.Order!.OrderId }, result.Order),
                (PurchaseOutcome.Duplicate, _) => Ok(result.Order),
                (PurchaseOutcome.Processed, OrderStatus.Rejected) => Conflict(result.Order),
                (PurchaseOutcome.KeyReused, _) => IdempotencyKeyReusedError(),
                _ => throw new InvalidOperationException($"Unexpected purchase result: {result.Outcome}.")
            };
        }
    }
}
