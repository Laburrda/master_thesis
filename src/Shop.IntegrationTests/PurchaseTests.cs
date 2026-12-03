using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shop.Application;
using Shop.Application.Features.Orders;
using Shop.Domain.Enums;
using Shop.Infrastructure;

namespace Shop.IntegrationTests
{
    // Runs against the real database from docker-compose.db.yml; mutates product TestProductId.
    public class PurchaseTests
    {
        private const string ConnectionString =
            "Host=localhost;Port=5432;Database=shop;Username=shop;Password=shop";

        // Cold product, outside the hot range used by load tests.
        private const long TestProductId = 2000;

        // Same registrations as Program.cs, so the test exercises the real wiring.
        private static ServiceProvider BuildServices()
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Shop"] = ConnectionString
                })
                .Build();

            return new ServiceCollection()
                .AddInfrastructure(config)
                .AddApplication()
                .BuildServiceProvider();
        }

        // Removes old orders too, so the stock invariant still holds for verify_db.sh.
        private static async Task ResetProductAsync(long productId, int stock)
        {
            await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
            await using var cmd = dataSource.CreateCommand("""
                DELETE FROM orders WHERE product_id = @id;
                UPDATE products SET stock_initial = @stock, stock_available = @stock WHERE id = @id;
                """);
            cmd.Parameters.AddWithValue("id", productId);
            cmd.Parameters.AddWithValue("stock", stock);
            await cmd.ExecuteNonQueryAsync();
        }

        private static async Task<int> GetStockAsync(long productId)
        {
            await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
            await using var cmd = dataSource.CreateCommand(
                "SELECT stock_available FROM products WHERE id = @id");
            cmd.Parameters.AddWithValue("id", productId);
            return (int)(await cmd.ExecuteScalarAsync())!;
        }

        // One scope per purchase = own DbContext and connection, like a separate HTTP request.
        private static async Task<PurchaseResult> PurchaseAsync(
            ServiceProvider services, long userId, string key, long productId, int quantity)
        {
            await using var scope = services.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<PurchaseHandler>();
            // Same identity rule as the controllers, so duplicates collide exactly as in production.
            var command = new PurchaseCommand(
                OrderIdGenerator.From(userId, key), userId, key, productId, quantity, DateTimeOffset.UtcNow);
            return await handler.ExecuteAsync(command, CancellationToken.None);
        }

        [Fact]
        public async Task Single_purchase_is_confirmed_and_decreases_stock()
        {
            await ResetProductAsync(TestProductId, stock: 5);
            await using var services = BuildServices();

            var result = await PurchaseAsync(services, userId: 1, key: Guid.NewGuid().ToString(),
                TestProductId, quantity: 1);

            Assert.Equal(PurchaseOutcome.Processed, result.Outcome);
            Assert.Equal(OrderStatus.Confirmed, result.Order!.Status);
            Assert.Equal(4, await GetStockAsync(TestProductId));
        }

        [Fact]
        public async Task Purchase_of_missing_product_is_rejected_as_not_found()
        {
            await using var services = BuildServices();

            var result = await PurchaseAsync(services, userId: 1, key: Guid.NewGuid().ToString(),
                productId: 999999, quantity: 1);

            Assert.Equal(PurchaseOutcome.Processed, result.Outcome);
            Assert.Equal(OrderStatus.Rejected, result.Order!.Status);
            Assert.Equal(RejectionReason.ProductNotFound, result.Order!.RejectionReason);
        }

        [Fact]
        public async Task Purchase_without_stock_is_rejected_as_out_of_stock()
        {
            await ResetProductAsync(TestProductId, stock: 0);
            await using var services = BuildServices();

            var result = await PurchaseAsync(services, userId: 1, key: Guid.NewGuid().ToString(),
                productId: TestProductId, quantity: 1);

            Assert.Equal(PurchaseOutcome.Processed, result.Outcome);
            Assert.Equal(OrderStatus.Rejected, result.Order!.Status);
            Assert.Equal(RejectionReason.OutOfStock, result.Order!.RejectionReason);
            Assert.Equal(0, await GetStockAsync(TestProductId));
        }

        [Fact]
        public async Task Repeated_request_with_same_key_returns_existing_order()
        {
            await ResetProductAsync(TestProductId, stock: 5);
            await using var services = BuildServices();

            var key = Guid.NewGuid().ToString();

            var first = await PurchaseAsync(services, userId: 1, key: key,
                productId: TestProductId, quantity: 1);

            var second = await PurchaseAsync(services, userId: 1, key: key,
                productId: TestProductId, quantity: 1);

            Assert.Equal(PurchaseOutcome.Processed, first.Outcome);
            Assert.Equal(PurchaseOutcome.Duplicate, second.Outcome);
            Assert.Equal(first.Order!.OrderId, second.Order!.OrderId);
            Assert.Equal(4, await GetStockAsync(TestProductId));
        }

        [Fact]
        public async Task Same_key_with_different_quantity_is_rejected_as_key_reused()
        {
            await ResetProductAsync(TestProductId, stock: 5);
            await using var services = BuildServices();

            var key = Guid.NewGuid().ToString();

            var first = await PurchaseAsync(services, userId: 1, key: key,
                productId: TestProductId, quantity: 1);

            var second = await PurchaseAsync(services, userId: 1, key: key,
                productId: TestProductId, quantity: 2);

            Assert.Equal(PurchaseOutcome.KeyReused, second.Outcome);
            Assert.Null(second.Order);
            Assert.Equal(4, await GetStockAsync(TestProductId));
        }

        [Fact]
        public async Task Concurrent_purchases_never_oversell()
        {
            await ResetProductAsync(TestProductId, stock: 5);
            await using var services = BuildServices();

            var tasks = Enumerable.Range(1, 100)
                .Select(i => PurchaseAsync(services, userId: i, key: Guid.NewGuid().ToString(),
                        TestProductId, quantity: 1))
                .ToList();

            var results = await Task.WhenAll(tasks);

            Assert.Equal(5, results.Count(r => r.Order!.Status == OrderStatus.Confirmed));
            Assert.Equal(95, results.Count(r => r.Order!.RejectionReason == RejectionReason.OutOfStock));
            Assert.Equal(0, await GetStockAsync(TestProductId));
        }

        [Fact]
        public async Task Concurrent_requests_with_same_key_create_one_order()
        {
            await ResetProductAsync(TestProductId, stock: 5);
            await using var services = BuildServices();

            var key = Guid.NewGuid().ToString();

            // Simultaneous retries of one request: they race on both the primary key and the idempotency key.
            var tasks = Enumerable.Range(1, 20)
                .Select(_ => PurchaseAsync(services, userId: 1, key: key, TestProductId, quantity: 1))
                .ToList();

            var results = await Task.WhenAll(tasks);

            Assert.Single(results, r => r.Outcome == PurchaseOutcome.Processed);
            Assert.Equal(19, results.Count(r => r.Outcome == PurchaseOutcome.Duplicate));
            Assert.All(results, r => Assert.Equal(OrderIdGenerator.From(1, key), r.Order!.OrderId));
            Assert.Equal(4, await GetStockAsync(TestProductId));
        }
    }
}