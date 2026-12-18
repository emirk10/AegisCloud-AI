using System.Text;
using System.Text.Json;
using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace AegisCloud.ControlPlane.Infrastructure.Messaging;

public sealed class RabbitMqEventPublisher(
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqEventPublisher> logger) : IEventPublisher, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly RabbitMqOptions _options = options.Value;
    private readonly object _syncLock = new();
    private IConnection? _connection;
    private IModel? _channel;

    public Task PublishDocumentUploadedAsync(DocumentUploadedEvent @event, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        lock (_syncLock)
        {
            var channel = EnsureChannel();
            var payload = JsonSerializer.Serialize(@event, JsonOptions);
            var body = Encoding.UTF8.GetBytes(payload);

            var properties = channel.CreateBasicProperties();
            properties.Persistent = true;
            properties.ContentType = "application/json";
            properties.MessageId = @event.EventId.ToString("D");
            properties.CorrelationId = @event.CorrelationId;
            properties.Timestamp = new AmqpTimestamp(@event.OccurredAt.ToUnixTimeSeconds());

            channel.BasicPublish(
                exchange: _options.ExchangeName,
                routingKey: _options.UploadedRoutingKey,
                mandatory: false,
                basicProperties: properties,
                body: body);
        }

        logger.LogInformation(
            "Published DocumentUploaded event {EventId} for document {DocumentId} (tenant {TenantId})",
            @event.EventId,
            @event.DocumentId,
            @event.TenantId);

        return Task.CompletedTask;
    }

    private IModel EnsureChannel()
    {
        if (_connection is { IsOpen: true } && _channel is { IsOpen: true })
            return _channel;

        DisposeResources();

        var factory = new ConnectionFactory
        {
            HostName = _options.Host,
            Port = _options.Port,
            UserName = _options.Username,
            Password = _options.Password,
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
        };

        _connection = factory.CreateConnection("aegis-control-plane-publisher");
        _channel = _connection.CreateModel();

        DeclareTopology(_channel);
        return _channel;
    }

    private void DeclareTopology(IModel channel)
    {
        channel.ExchangeDeclare(
            exchange: _options.ExchangeName,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false);

        channel.ExchangeDeclare(
            exchange: _options.DeadLetterExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false);

        channel.QueueDeclare(
            queue: _options.UploadedDlqName,
            durable: true,
            exclusive: false,
            autoDelete: false);

        channel.QueueBind(
            queue: _options.UploadedDlqName,
            exchange: _options.DeadLetterExchangeName,
            routingKey: _options.UploadedDlqRoutingKey);

        var queueArgs = new Dictionary<string, object>
        {
            ["x-dead-letter-exchange"] = _options.DeadLetterExchangeName,
            ["x-dead-letter-routing-key"] = _options.UploadedDlqRoutingKey
        };

        channel.QueueDeclare(
            queue: _options.UploadedQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: queueArgs);

        channel.QueueBind(
            queue: _options.UploadedQueueName,
            exchange: _options.ExchangeName,
            routingKey: _options.UploadedRoutingKey);
    }

    private void DisposeResources()
    {
        try { _channel?.Dispose(); } catch { /* ignore cleanup errors */ }
        try { _connection?.Dispose(); } catch { /* ignore cleanup errors */ }
        _channel = null;
        _connection = null;
    }

    public void Dispose()
    {
        lock (_syncLock)
        {
            DisposeResources();
        }
    }
}
