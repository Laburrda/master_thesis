using Microsoft.AspNetCore.Mvc;
using Shop.Api.Common.Contracts.Errors;
using Shop.Application.Features.Orders;

namespace Shop.Api.Common.Controllers
{
    [ApiController]
    [Route("online-store-api/v1/orders")]
    public class OrderQueryController : ControllerBase
    {
        // Named route, so POST controllers in other projects can build the Location header.
        public const string GetByIdRouteName = "GetOrderById";

        private readonly GetOrderHandler _getOrderHandler;

        public OrderQueryController(GetOrderHandler getOrderHandler) => _getOrderHandler = getOrderHandler;

        [HttpGet("{id:guid}", Name = GetByIdRouteName)]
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
