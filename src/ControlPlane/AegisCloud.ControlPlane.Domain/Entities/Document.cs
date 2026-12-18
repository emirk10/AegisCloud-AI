using AegisCloud.ControlPlane.Domain.Enums;

namespace AegisCloud.ControlPlane.Domain.Entities;

public sealed class Document
{
    private Document()
    {
    }

    public Guid Id { get; private set; }
    public string TenantId { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public DocumentStatus Status { get; private set; }
    public string UploadedBy { get; private set; } = string.Empty;
    public int ChunkCount { get; private set; }
    public string? PiiRedactionSummaryJson { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Document CreatePending(
        Guid id,
        string tenantId,
        string fileName,
        string contentType,
        long sizeBytes,
        string uploadedBy,
        DateTimeOffset utcNow)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Document ID cannot be empty.", nameof(id));
        if (string.IsNullOrWhiteSpace(tenantId))
            throw new ArgumentException("Tenant ID is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("File name is required.", nameof(fileName));
        if (sizeBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(sizeBytes), "File size must be positive.");

        return new Document
        {
            Id = id,
            TenantId = tenantId,
            FileName = fileName,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            SizeBytes = sizeBytes,
            StorageKey = BuildStorageKey(tenantId, id, fileName),
            Status = DocumentStatus.Pending,
            UploadedBy = uploadedBy,
            ChunkCount = 0,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    public static string BuildStorageKey(string tenantId, Guid documentId, string fileName)
        => $"tenants/{tenantId}/{documentId:D}/{fileName}";

    public void MarkIndexing(DateTimeOffset utcNow)
    {
        Status = DocumentStatus.Indexing;
        ErrorMessage = null;
        UpdatedAt = utcNow;
    }

    public void MarkIndexed(int chunkCount, string? piiRedactionSummaryJson, DateTimeOffset utcNow)
    {
        Status = DocumentStatus.Indexed;
        ChunkCount = Math.Max(0, chunkCount);
        PiiRedactionSummaryJson = piiRedactionSummaryJson;
        ErrorMessage = null;
        UpdatedAt = utcNow;
    }

    public void MarkFailed(string errorMessage, DateTimeOffset utcNow)
    {
        Status = DocumentStatus.Failed;
        ErrorMessage = string.IsNullOrWhiteSpace(errorMessage) ? "Unknown indexing error." : errorMessage;
        UpdatedAt = utcNow;
    }
}
