using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Application.Features.Orders;


namespace Shop.Infrastructure.Persistence.Reader
{
    internal class OrderReader : IOrderReader
    {
        private readonly ShopDbContext _context;

        public OrderReader(ShopDbContext context) => _context = context;

        public async Task<OrderDto?> FindByIdAsync(Guid id, CancellationToken ct)
        {
            return await _context.Orders
                .AsNoTracking()
                .Where(o => o.Id == id)
                .Select(o => new OrderDto(o.Id, o.ProductId, o.Quantity, o.Status, o.RejectionReason, o.CreatedAt, o.ProcessedAt))
                .FirstOrDefaultAsync(ct);
        }
    }
}
