using Microsoft.AspNetCore.Mvc;
using Shop.Api.Contracts.Errors;
using Shop.Api.Contracts.Orders;
using Shop.Application.Features.Orders;
using Shop.Domain.Enums;

namespace Shop.Api.Controllers
{
    [ApiController]
    [Route("online-store-api/v1/orders")]
    public class OrderController : ControllerBase
    {
        private readonly PurchaseHandler _purchaseHandler;

        private readonly GetOrderHandler _getOrderHandler;

        public OrderController(PurchaseHandler purchaseHandler, GetOrderHandler getOrderHandler)
        {
            _purchaseHandler = purchaseHandler;
            _getOrderHandler = getOrderHandler;
        }

        private BadRequestObjectResult MissingHeaderError(string message) =>
            BadRequest(new ErrorResponse(new ErrorDetails(ErrorCodes.MissingHeader, message)));

        private BadRequestObjectResult ValidationError(string message) =>
            BadRequest(new ErrorResponse(new ErrorDetails(ErrorCodes.ValidationError, message)));

        private UnprocessableEntityObjectResult IdempotencyKeyReusedError() =>
            UnprocessableEntity(new ErrorResponse(new ErrorDetails(
                ErrorCodes.IdempotencyKeyReused,
                "Idempotency-Key was already used with a different request body.")));


        [HttpPost]
        public async Task<IActionResult> Buy(
            [FromHeader(Name = "X-User-Id")] long? userId,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            [FromBody] CreateOrderRequest orderRequest,
            CancellationToken ct)
        {
            if (userId is null)
                return MissingHeaderError("Header X-User-Id is required.");

            if (string.IsNullOrWhiteSpace(idempotencyKey))
                return MissingHeaderError("Header Idempotency-Key is required.");

            if (userId <= 0)
                return ValidationError("X-User-Id must be greater than 0.");

            if (idempotencyKey.Length > 64)
                return ValidationError("Idempotency-Key must be at most 64 characters.");

            var orderId = Guid.NewGuid();
            var createdAt = DateTimeOffset.UtcNow;

            var command = new PurchaseCommand(
                orderId, userId.Value, idempotencyKey, orderRequest.ProductId,
                orderRequest.Quantity, createdAt);

            var result = await _purchaseHandler.ExecuteAsync(command, ct);
            return (result.Outcome, result.Order?.Status) switch
            {
                (PurchaseOutcome.Processed, OrderStatus.Confirmed) =>
                    CreatedAtAction(nameof(GetById), 
                    new { id = result.Order!.OrderId }, result.Order),
                (PurchaseOutcome.Duplicate, _) => Ok(result.Order),
                (PurchaseOutcome.Processed, OrderStatus.Rejected) => Conflict(result.Order),
                (PurchaseOutcome.KeyReused, _) => IdempotencyKeyReusedError(),
                _ => throw new InvalidOperationException($"Unexpected purchase result: {result.Outcome}.")
            };
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<OrderDto>> GetById(Guid id, CancellationToken ct)
        {
            var order = await _getOrderHandler.ExecuteAsync(id, ct);

            if (order is null)
                return NotFound(new ErrorResponse(
                    new ErrorDetails(
                        ErrorCodes.OrderNotFound,
                        $"Order with ID: {id} does not exist."
                    )));

            return Ok(order);
        }
    }
}
