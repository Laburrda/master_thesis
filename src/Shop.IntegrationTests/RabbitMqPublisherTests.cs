using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Shop.Application.Abstractions;
using Shop.Application.Features.Orders;
using Shop.Infrastructure;
using Shop.Infrastructure.Messaging;

namespace Shop.IntegrationTests
{
    // Runs against RabbitMQ from docker-compose.event.yml, on its own queue, removed after each test.
    public class RabbitMqPublisherTests
    {
        private static ServiceProvider BuildServices(string queueName, int channelCount)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RabbitMq:QueueName"] = queueName,
                    ["RabbitMq:PublisherChannelCount"] = channelCount.ToString()
                })
                .Build();

            return new ServiceCollection()
                .AddRabbitMqMessaging(config)
                .AddRabbitMqPublisher()
                .BuildServiceProvider();
        }

        private static OrderRequested NewMessage(int userId) =>
            new(OrderIdGenerator.From(userId, "publisher-test"), userId, "publisher-test",
                ProductId: 1, Quantity: 1, CreatedAt: DateTimeOffset.UtcNow);

        private static async Task DeleteTopologyAsync(IChannel channel, RabbitMqOptions options)
        {
            await channel.QueueDeleteAsync(options.QueueName);
            await channel.QueueDeleteAsync(options.DeadLetterQueueName);
            await channel.ExchangeDeleteAsync(options.DeadLetterExchangeName);
        }

        [Fact]
        public async Task Published_message_carries_body_and_properties()
        {
            await using var services = BuildServices($"test.publisher.{Guid.NewGuid():N}", channelCount: 2);
            await services.InitializeRabbitMqAsync("shop-integration-tests");
            var options = services.GetRequiredService<RabbitMqOptions>();
            var publisher = services.GetRequiredService<IOrderRequestPublisher>();
            await using var channel = await services.GetRequiredService<RabbitMqConnection>().Connection.CreateChannelAsync();

            try
            {
                var message = NewMessage(userId: 1);

                // Returns only after the broker's confirm, so the message is already in the queue.
                await publisher.PublishAsync(message, correlationId: "corr-123", CancellationToken.None);

                var delivery = await channel.BasicGetAsync(options.QueueName, autoAck: true);
                Assert.NotNull(delivery);

                var received = JsonSerializer.Deserialize<OrderRequested>(
                    delivery!.Body.Span, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                Assert.Equal(message, received);

                Assert.Equal("corr-123", delivery.BasicProperties.CorrelationId);
                Assert.Equal(message.OrderId.ToString(), delivery.BasicProperties.MessageId);
                Assert.Equal("application/json", delivery.BasicProperties.ContentType);
                Assert.True(delivery.BasicProperties.Persistent);
            }
            finally
            {
                await DeleteTopologyAsync(channel, options);
            }
        }

        [Fact]
        public async Task Concurrent_publishes_through_a_small_pool_all_arrive()
        {
            // Many more concurrent publishes than channels: requests must wait for a free channel, not share one.
            await using var services = BuildServices($"test.publisher.{Guid.NewGuid():N}", channelCount: 3);
            await services.InitializeRabbitMqAsync("shop-integration-tests");
            var options = services.GetRequiredService<RabbitMqOptions>();
            var publisher = services.GetRequiredService<IOrderRequestPublisher>();
            await using var channel = await services.GetRequiredService<RabbitMqConnection>().Connection.CreateChannelAsync();

            try
            {
                var publishes = Enumerable.Range(1, 200)
                    .Select(userId => publisher.PublishAsync(NewMessage(userId), $"corr-{userId}", CancellationToken.None));

                await Task.WhenAll(publishes);

                Assert.Equal(200u, await channel.MessageCountAsync(options.QueueName));
            }
            finally
            {
                await DeleteTopologyAsync(channel, options);
            }
        }
    }
}