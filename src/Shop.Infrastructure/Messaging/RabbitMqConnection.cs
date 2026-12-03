using RabbitMQ.Client;

namespace Shop.Infrastructure.Messaging
{
    public sealed class RabbitMqConnection : IAsyncDisposable
    {
        private readonly RabbitMqOptions _options;
        private IConnection? _connection;

        public RabbitMqConnection(RabbitMqOptions options) => _options = options;

        public IConnection Connection =>
            _connection ?? throw new InvalidOperationException(
                "RabbitMQ connection is not open; call InitiqalizeRabbitMqAsync as startup.");
        public async Task ConnectionAsync(string clientName, CancellationToken ct)
        {
            var factory = new ConnectionFactory
            {
                HostName = _options.HostName,
                Port = _options.Port,
                UserName = _options.UserName,
                Password = _options.Password
            };

            _connection = await factory.CreateConnectionAsync(clientName, ct);
        }

        public async ValueTask DisposeAsync()
        {
            if (_connection is null)
                return;

            await _connection.CloseAsync();
            await _connection.DisposeAsync();
        }
    }
}
