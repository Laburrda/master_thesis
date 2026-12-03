using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shop.Infrastructure.Messaging;
using Shop.Application.Abstractions;

namespace Shop.Infrastructure
{
    public static class MessagingSetup
    {
        // Registered only by the event-driven hosts (API and worker); the synchronous API never connects to RabbitMQ.
        public static IServiceCollection AddRabbitMqMessaging(
            this IServiceCollection services, IConfiguration configuration)
        {
            var options = configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>()
                ?? new RabbitMqOptions();

            services.AddSingleton(options);
            services.AddSingleton<RabbitMqConnection>();

            return services;
        }

        // Only the event-driven API publishes; the worker consumes and does not need publisher channels.
        public static IServiceCollection AddRabbitMqPublisher(this IServiceCollection services)
        {
            // One instance under two types: the concrete one for startup, the interface for the controller.
            services.AddSingleton<RabbitMqOrderRequestPublisher>();
            services.AddSingleton<IOrderRequestPublisher>(sp => sp.GetRequiredService<RabbitMqOrderRequestPublisher>());

            return services;
        }

        // Called once at startup, before the host starts serving: opens the connection and declares the queues,
        // so a missing or misconfigured broker stops the process immediately instead of failing later.
        public static async Task InitializeRabbitMqAsync(
            this IServiceProvider services, string clientName, CancellationToken ct = default)
        {
            var options = services.GetRequiredService<RabbitMqOptions>();
            var connection = services.GetRequiredService<RabbitMqConnection>();

            await connection.ConnectionAsync(clientName, ct);

            await using var channel = await connection.Connection.CreateChannelAsync(cancellationToken: ct);
            await RabbitMqTopology.DeclareAsync(channel, options, ct);

            // Publisher channels are opened here, so the first request does not pay for them.
            var publisher = services.GetService<RabbitMqOrderRequestPublisher>();
            if (publisher is not null)
                await publisher.OpenChannelsAsync(ct);
        }
    }
}
