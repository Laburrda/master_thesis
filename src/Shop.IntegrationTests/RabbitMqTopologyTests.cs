using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Shop.Infrastructure;
using Shop.Infrastructure.Messaging;

namespace Shop.IntegrationTests
{
    // Runs against RabbitMQ from docker-compose.event.yml. Each test uses its own queue name,
    // so it never touches orders.requested, and removes what it created.
    public class RabbitMqTopologyTests
    {
        private static ServiceProvider BuildServices(string queueName)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RabbitMq:QueueName"] = queueName
                })
                .Build();

            return new ServiceCollection()
                .AddRabbitMqMessaging(config)
                .BuildServiceProvider();
        }

        private static async Task DeleteTopologyAsync(IChannel channel, RabbitMqOptions options)
        {
            await channel.QueueDeleteAsync(options.QueueName);
            await channel.QueueDeleteAsync(options.DeadLetterQueueName);
            await channel.ExchangeDeleteAsync(options.DeadLetterExchangeName);
        }

        [Fact]
        public async Task Rejected_message_without_requeue_goes_to_dead_letter_queue()
        {
            await using var services = BuildServices($"test.topology.{Guid.NewGuid():N}");
            await services.InitializeRabbitMqAsync("shop-integration-tests");
            var options = services.GetRequiredService<RabbitMqOptions>();
            var connection = services.GetRequiredService<RabbitMqConnection>().Connection;

            // Confirms on, so the message is surely in the queue before it is fetched.
            await using var channel = await connection.CreateChannelAsync(
                new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));

            try
            {
                await channel.BasicPublishAsync(exchange: string.Empty, routingKey: options.QueueName,
                    body: Encoding.UTF8.GetBytes("rejected-message"));

                var delivery = await channel.BasicGetAsync(options.QueueName, autoAck: false);
                Assert.NotNull(delivery);
                await channel.BasicRejectAsync(delivery!.DeliveryTag, requeue: false);

                // Dead-lettering happens inside the broker asynchronously, so poll briefly.
                BasicGetResult? deadLettered = null;
                for (var attempt = 0; attempt < 20 && deadLettered is null; attempt++)
                {
                    deadLettered = await channel.BasicGetAsync(options.DeadLetterQueueName, autoAck: true);
                    if (deadLettered is null)
                        await Task.Delay(100);
                }

                Assert.NotNull(deadLettered);
                Assert.Equal("rejected-message", Encoding.UTF8.GetString(deadLettered!.Body.Span));
                Assert.Null(await channel.BasicGetAsync(options.QueueName, autoAck: true));
            }
            finally
            {
                await DeleteTopologyAsync(channel, options);
            }
        }

        [Fact]
        public async Task Declaring_the_topology_twice_succeeds()
        {
            var queueName = $"test.topology.{Guid.NewGuid():N}";

            // Two processes (API and worker) declaring the same topology, in any order.
            await using var first = BuildServices(queueName);
            await using var second = BuildServices(queueName);
            await first.InitializeRabbitMqAsync("shop-integration-tests-1");
            await second.InitializeRabbitMqAsync("shop-integration-tests-2");

            var options = first.GetRequiredService<RabbitMqOptions>();
            await using var channel = await first.GetRequiredService<RabbitMqConnection>().Connection.CreateChannelAsync();
            await DeleteTopologyAsync(channel, options);
        }
    }
}