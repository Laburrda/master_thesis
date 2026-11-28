using Shop.Application.Features.Orders;

namespace Shop.Application.Abstractions
{
    public interface IOrderReader
    {
        Task<OrderDto?> FindByIdAsync(Guid id, CancellationToken ct);
    }
}
