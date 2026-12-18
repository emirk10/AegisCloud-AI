namespace AegisCloud.ControlPlane.Infrastructure.Options;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "AegisCloud.ControlPlane";
    public string Audience { get; set; } = "AegisCloud.Clients";
    public string SigningKey { get; set; } = string.Empty;
    public int ExpirationMinutes { get; set; } = 120;
}

public sealed class MinioOptions
{
    public const string SectionName = "Minio";

    public string Endpoint { get; set; } = "localhost:9000";
    public string AccessKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public string BucketName { get; set; } = "aegis-raw-docs";
    public bool UseSsl { get; set; }
}

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string ExchangeName { get; set; } = "aegis.events";
    public string DeadLetterExchangeName { get; set; } = "aegis.dlx";
    public string UploadedQueueName { get; set; } = "aegis.documents.uploaded";
    public string UploadedRoutingKey { get; set; } = "document.uploaded";
    public string UploadedDlqName { get; set; } = "aegis.documents.uploaded.dlq";
    public string UploadedDlqRoutingKey { get; set; } = "document.uploaded.dlq";
}
