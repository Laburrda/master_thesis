using Shop.Application.Abstractions;

namespace Shop.Application.Features.Orders
{
    public class GetOrderHandler
    {
        private readonly IOrderReader _orders;

        public GetOrderHandler(IOrderReader orders) => _orders = orders;

        public Task<OrderDto?> ExecuteAsync(Guid id, CancellationToken ct) => _orders.FindByIdAsync(id, ct);
    }
}
