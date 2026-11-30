using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Application.Features.Orders;
using Shop.Domain.Enums;

namespace Shop.Infrastructure.Persistence
{
    internal class OrderRepository : IOrderRepository
    {
        private readonly ShopDbContext _context;

        public OrderRepository(ShopDbContext context) => _context = context;

        public async Task<bool> TryInsertPendingAsync(PurchaseCommand command, CancellationToken ct)
        {
            // Any unique violation is a duplicate: the id is derived from (user_id, idempotency_key), so the primary key
            // and the idempotency constraint identify the same order. Naming one target would let a concurrent duplicate
            // fail on the other. Revisit if a unique constraint with another meaning is added.
            var rows = await _context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO orders (id, user_id, product_id, quantity, status, idempotency_key, created_at)
                VALUES ({command.OrderId}, {command.UserId}, {command.ProductId}, {command.Quantity}, 'PENDING', {command.IdempotencyKey}, {command.CreatedAt})
                ON CONFLICT DO NOTHING;
                """,
                ct);

            return rows == 1;
        }

        public async Task<OrderDto?> FindByKeyAsync(long userId, string idempotencyKey, CancellationToken ct)
        {
            return await _context.Orders
                .AsNoTracking()
                .Where(o => o.UserId == userId && o.IdempotencyKey == idempotencyKey)
                .Select(
                    o => new OrderDto(
                        o.Id, 
                        o.ProductId, 
                        o.Quantity, 
                        o.Status, 
                        o.RejectionReason, 
                        o.CreatedAt, 
                        o.ProcessedAt))
                .FirstOrDefaultAsync(ct);
        }

        public async Task<bool> TryDecreaseStockAsync(long productId, int quantity, CancellationToken ct)
        {
            var rows = await _context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE products
                SET stock_available = stock_available - {quantity}
                WHERE id = {productId} AND stock_available >= {quantity};
                """,
                ct);

            return rows == 1;
        }

        public async Task<bool> ProductExistsAsync(long productId, CancellationToken ct)
        {
            return await _context.Products.AnyAsync(p => p.Id == productId, ct);
        }

        public async Task MarkProcessedAsync(Guid orderId, OrderStatus status, RejectionReason? reason, DateTimeOffset processedAt, CancellationToken ct)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE orders
                SET status = {DbEnumMapping.ToDb(status)}, rejection_reason = {DbEnumMapping.ToDb(reason)}, processed_at = {processedAt}
                WHERE id = {orderId};
                """,
                ct);
        }
    }
}       
