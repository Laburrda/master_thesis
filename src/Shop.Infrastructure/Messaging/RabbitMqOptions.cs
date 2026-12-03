namespace Shop.Infrastructure.Messaging
{
    public sealed class RabbitMqOptions
    {
        public const string SectionName = "RabbitMq";

        public string HostName { get; init; } = "localhost";
        public int Port { get; init; } = 5672;
        public string UserName { get; init; } = "shop";
        public string Password { get; init; } = "shop";

        public string QueueName { get; init; } = "orders.requested";

        // Channels used concurrently by the API to publish (a channel must not be shared by concurrent publishers).
        public int PublisherChannelCount { get; init; } = 8;

        // Worker: messages delivered ahead of processing, and messages processed at the same time.
        public ushort ConsumerPrefetchCount { get; init; } = 1;
        public ushort ConsumerConcurency { get; init; } = 1;

        public string DeadLetterExchangeName => $"{QueueName}.dlx";
        public string DeadLetterQueueName => $"{QueueName}.dlq";

    }
}