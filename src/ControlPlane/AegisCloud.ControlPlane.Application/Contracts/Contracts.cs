using System.Text.Json;
using AegisCloud.ControlPlane.Domain.Entities;

namespace AegisCloud.ControlPlane.Application.Contracts;

public sealed record TokenRequest(
    string TenantId,
    string UserId,
    string Role);

public sealed record TokenResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt,
    string TenantId,
    string UserId,
    string Role);

public sealed record UploadDocumentInput(
    string FileName,
    string ContentType,
    long SizeBytes,
    Stream Content);

public sealed record DocumentResponse(
    Guid Id,
    string TenantId,
    string FileName,
    string ContentType,
    long SizeBytes,
    string StorageKey,
    string Status,
    string UploadedBy,
    int ChunkCount,
    JsonElement? PiiRedactionSummary,
    string? ErrorMessage,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static DocumentResponse FromEntity(Document doc)
    {
        JsonElement? summary = null;
        if (!string.IsNullOrWhiteSpace(doc.PiiRedactionSummaryJson))
        {
            using var parsed = JsonDocument.Parse(doc.PiiRedactionSummaryJson);
            summary = parsed.RootElement.Clone();
        }

        return new DocumentResponse(
            doc.Id,
            doc.TenantId,
            doc.FileName,
            doc.ContentType,
            doc.SizeBytes,
            doc.StorageKey,
            doc.Status.ToString(),
            doc.UploadedBy,
            doc.ChunkCount,
            summary,
            doc.ErrorMessage,
            doc.CreatedAt,
            doc.UpdatedAt);
    }
}

public sealed record AuditLogResponse(
    Guid Id,
    string TenantId,
    string UserId,
    string UserRole,
    string Action,
    string ResourceType,
    string? ResourceId,
    string CorrelationId,
    JsonElement Metadata,
    DateTimeOffset CreatedAt)
{
    public static AuditLogResponse FromEntity(AuditLog log)
    {
        using var parsed = JsonDocument.Parse(string.IsNullOrWhiteSpace(log.MetadataJson) ? "{}" : log.MetadataJson);
        return new AuditLogResponse(
            log.Id,
            log.TenantId,
            log.UserId,
            log.UserRole,
            log.Action,
            log.ResourceType,
            log.ResourceId,
            log.CorrelationId,
            parsed.RootElement.Clone(),
            log.CreatedAt);
    }
}

public sealed record DocumentUploadedEvent(
    Guid EventId,
    string CorrelationId,
    DateTimeOffset OccurredAt,
    Guid DocumentId,
    string TenantId,
    string FileName,
    string ContentType,
    string StorageKey,
    long SizeBytes);
