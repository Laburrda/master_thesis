
using RabbitMQ.Client;

namespace Shop.Infrastructure.Messaging
{
    public static class RabbitMqTopology
    {
        public static async Task DeclareAsync(IChannel channel, RabbitMqOptions options, CancellationToken ct)
        {
            // Rejected messages (nack without requeue) are republished here and kept for inspection.
            await channel.ExchangeDeclareAsync(options.DeadLetterExchangeName, ExchangeType.Fanout,
                durable: true, autoDelete: false, cancellationToken: ct);
            await channel.QueueDeclareAsync(options.DeadLetterQueueName,
                durable: true, exclusive: false, autoDelete: false, arguments: ClassicQueue(), cancellationToken: ct);
            await channel.QueueBindAsync(options.DeadLetterQueueName, options.DeadLetterExchangeName,
                routingKey: string.Empty, cancellationToken: ct);

            var mainQueueArguments = ClassicQueue();
            mainQueueArguments["x-dead-letter-exchange"] = options.DeadLetterExchangeName;

            await channel.QueueDeclareAsync(options.QueueName, durable: true,
                exclusive: false, autoDelete: false, arguments: mainQueueArguments, cancellationToken: ct);
        }

        private static Dictionary<string, object?> ClassicQueue() => new() { ["x-queue-type"] = "classic" };
    }
}
