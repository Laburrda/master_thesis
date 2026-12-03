using Microsoft.AspNetCore.Mvc;
using Shop.Api.Common.Contracts.Orders;
using Shop.Api.Common.Controllers;
using Shop.Api.Common.Http;
using Shop.Application.Abstractions;
using Shop.Application.Features.Orders;
using Shop.Domain.Enums;

namespace Shop.Api.Event.Controllers
{
    // Event-driven variant: the purchase is handed over to the worker through RabbitMQ;
    // the client gets 202 PENDING as soon as the broker has accepted the request.
    [ApiController]
    [Route("online-store-api/v1/orders")]
    public class OrderCommandController : OrderCommandControllerBase
    {
        private readonly IOrderRequestPublisher _publisher;

        public OrderCommandController(IOrderRequestPublisher publisher) => _publisher = publisher;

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

            var message = new OrderRequested(
                orderId, validUserId, validKey, orderRequest.ProductId, orderRequest.Quantity, createdAt);

            // Returns only after the broker's confirm; if publishing fails, the exception becomes 500
            // and no 202 is promised for an order that was never queued.
            await _publisher.PublishAsync(message, HttpContext.GetCorrelationId(), ct);

            var pending = new OrderDto(
                orderId, orderRequest.ProductId, orderRequest.Quantity, OrderStatus.Pending,
                RejectionReason: null, CreatedAt: createdAt, ProcessedAt: null);

            // Location points to GET /orders/{id}, which answers 404 until the worker has processed the order.
            return AcceptedAtRoute(OrderQueryController.GetByIdRouteName, new { id = orderId }, pending);
        }
    }
}