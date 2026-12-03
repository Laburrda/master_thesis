using RabbitMQ.Client;
using Shop.Application.Abstractions;
using Shop.Application.Features.Orders;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Shop.Infrastructure.Messaging
{
    // Publishes purchase requests through a small pool of channels: a channel must not be used by concurrent
    // publishers, and opening a new one per request would cost extra round trips to the broker.
    internal sealed class RabbitMqOrderRequestPublisher : IOrderRequestPublisher, IAsyncDisposable
    {
        private readonly ConcurrentQueue<IChannel> _queue = new();
        private SemaphoreSlim? _semaphore;
        private readonly RabbitMqConnection _connection;
        private readonly RabbitMqOptions _rabbitMqOptions;
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        public RabbitMqOrderRequestPublisher(RabbitMqConnection connection, RabbitMqOptions options)
        {
            _connection = connection;
            _rabbitMqOptions = options;
        }

        public async Task OpenChannelsAsync(CancellationToken ct)
        {
            for (var i = 0; i < _rabbitMqOptions.PublisherChannelCount; i++)
                _queue.Enqueue(await _connection.Connection.CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct));

            _semaphore = new SemaphoreSlim(_rabbitMqOptions.PublisherChannelCount, _rabbitMqOptions.PublisherChannelCount);
        }

        public async Task PublishAsync(OrderRequested message, string correlationId, CancellationToken ct)
        {
            var semaphore = _semaphore ?? throw new InvalidOperationException("Call OpenChannelsAsync first.");

            // Outside try: if the wait is cancelled, no channel was taken, so there is nothing to give back.
            await semaphore.WaitAsync(ct);
            // The semaphore guarantees that a free channel is waiting in the queue.
            _queue.TryDequeue(out var channel);
            try
            {
                var body = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);

                var properties = new BasicProperties
                {
                    Persistent = true,
                    ContentType = "application/json",
                    MessageId = message.OrderId.ToString(),
                    CorrelationId = correlationId
                };

                // Completes only after the broker has stored the message (confirm tracking);
                // mandatory turns a missing queue into an exception instead of a silent loss.
                await channel!.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: _rabbitMqOptions.QueueName,
                    mandatory: true,
                    basicProperties: properties,
                    body: body,
                    cancellationToken: ct);
            }
            finally
            {
                // Always return the channel, also after a failed publish; otherwise every error would shrink the pool for good.
                _queue.Enqueue(channel!);
                semaphore.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            while (_queue.TryDequeue(out var channel))
            {
                await channel.CloseAsync();
                await channel.DisposeAsync();
            }

            _semaphore?.Dispose();
        }
    }
}