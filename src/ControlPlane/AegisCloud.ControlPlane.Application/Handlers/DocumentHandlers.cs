using System.Text.Json;
using System.Text.RegularExpressions;
using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Application.Exceptions;
using AegisCloud.ControlPlane.Domain.Constants;
using AegisCloud.ControlPlane.Domain.Entities;
using AegisCloud.ControlPlane.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace AegisCloud.ControlPlane.Application.Handlers;

public sealed partial class UploadDocumentHandler(
    IDocumentRepository documentRepository,
    IAuditLogRepository auditLogRepository,
    IObjectStorageService objectStorage,
    IEventPublisher eventPublisher,
    ITenantContextAccessor contextAccessor,
    TimeProvider timeProvider,
    ILogger<UploadDocumentHandler> logger)
{
    public const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB per FR-02

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf",
        ".md",
        ".txt"
    };

    [GeneratedRegex("[^a-zA-Z0-9._-]", RegexOptions.Compiled)]
    private static partial Regex UnsafeFileNameCharsRegex();

    public async Task<DocumentResponse> HandleAsync(UploadDocumentInput input, CancellationToken ct = default)
    {
        var context = contextAccessor.GetRequiredContext();

        if (!string.Equals(context.Role, Roles.Admin, StringComparison.Ordinal) &&
            !string.Equals(context.Role, Roles.Analyst, StringComparison.Ordinal))
        {
            throw new AppForbiddenException("Only Admin and Analyst roles can upload documents.");
        }

        if (string.IsNullOrWhiteSpace(input.FileName))
            throw new AppValidationException("File name is required.");

        if (input.SizeBytes <= 0)
            throw new AppValidationException("Uploaded file cannot be empty.");

        if (input.SizeBytes > MaxFileSizeBytes)
            throw new AppValidationException($"File size exceeds the maximum allowed limit of {MaxFileSizeBytes / (1024 * 1024)} MB.");

        var rawFileName = Path.GetFileName(input.FileName.Trim());
        var extension = Path.GetExtension(rawFileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
            throw new AppValidationException("Unsupported file type. Allowed formats: .pdf, .md, .txt.");

        var safeFileName = SanitizeFileName(rawFileName, extension);
        var normalizedContentType = NormalizeContentType(input.ContentType, extension);
        var now = timeProvider.GetUtcNow();
        var documentId = Guid.NewGuid();

        var document = Document.CreatePending(
            id: documentId,
            tenantId: context.TenantId,
            fileName: safeFileName,
            contentType: normalizedContentType,
            sizeBytes: input.SizeBytes,
            uploadedBy: context.UserId,
            utcNow: now);

        await objectStorage.UploadAsync(document.StorageKey, input.Content, document.SizeBytes, document.ContentType, ct);

        try
        {
            var auditLog = AuditLog.Create(
                tenantId: context.TenantId,
                userId: context.UserId,
                userRole: context.Role,
                action: AuditActions.DocumentUploaded,
                resourceType: "Document",
                resourceId: document.Id.ToString("D"),
                correlationId: context.CorrelationId,
                metadataJson: JsonSerializer.Serialize(new
                {
                    fileName = document.FileName,
                    sizeBytes = document.SizeBytes,
                    contentType = document.ContentType
                }),
                utcNow: now);

            await documentRepository.AddAsync(document, ct);
            await auditLogRepository.AddAsync(auditLog, ct);
            await documentRepository.SaveChangesAsync(ct);
        }
        catch
        {
            try
            {
                await objectStorage.DeleteAsync(document.StorageKey, CancellationToken.None);
            }
            catch (Exception cleanupEx)
            {
                logger.LogWarning(cleanupEx, "Best-effort object storage cleanup failed for key {StorageKey}", document.StorageKey);
            }

            throw;
        }

        var uploadedEvent = new DocumentUploadedEvent(
            EventId: Guid.NewGuid(),
            CorrelationId: context.CorrelationId,
            OccurredAt: now,
            DocumentId: document.Id,
            TenantId: document.TenantId,
            FileName: document.FileName,
            ContentType: document.ContentType,
            StorageKey: document.StorageKey,
            SizeBytes: document.SizeBytes);

        await eventPublisher.PublishDocumentUploadedAsync(uploadedEvent, ct);

        logger.LogInformation(
            "Uploaded document {DocumentId} for tenant {TenantId} ({FileName}, {SizeBytes} bytes)",
            document.Id,
            document.TenantId,
            document.FileName,
            document.SizeBytes);

        return DocumentResponse.FromEntity(document);
    }

    private static string SanitizeFileName(string rawFileName, string extension)
    {
        var baseName = Path.GetFileNameWithoutExtension(rawFileName);
        var cleaned = UnsafeFileNameCharsRegex().Replace(baseName, "_").Trim('.', '_');
        if (string.IsNullOrWhiteSpace(cleaned))
            cleaned = "document";
        if (cleaned.Length > 120)
            cleaned = cleaned[..120];
        return $"{cleaned}{extension.ToLowerInvariant()}";
    }

    private static string NormalizeContentType(string? contentType, string extension)
    {
        if (!string.IsNullOrWhiteSpace(contentType) &&
            !string.Equals(contentType, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
        {
            return contentType.Trim();
        }

        return extension.ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".md" => "text/markdown",
            ".txt" => "text/plain",
            _ => "application/octet-stream"
        };
    }
}

public sealed class ListDocumentsHandler(
    IDocumentRepository documentRepository,
    ITenantContextAccessor contextAccessor)
{
    public async Task<IReadOnlyList<DocumentResponse>> HandleAsync(
        DocumentStatus? requestedStatus = null,
        int limit = 100,
        CancellationToken ct = default)
    {
        var context = contextAccessor.GetRequiredContext();
        var clampedLimit = Math.Clamp(limit, 1, 200);

        // Per requirements.md Section 2: Viewer role lists only Indexed documents in their tenant.
        var effectiveStatus = string.Equals(context.Role, Roles.Viewer, StringComparison.Ordinal)
            ? DocumentStatus.Indexed
            : requestedStatus;

        var documents = await documentRepository.ListByTenantAsync(
            tenantId: context.TenantId,
            status: effectiveStatus,
            limit: clampedLimit,
            ct: ct);

        return documents.Select(DocumentResponse.FromEntity).ToArray();
    }
}

public sealed class GetDocumentHandler(
    IDocumentRepository documentRepository,
    ITenantContextAccessor contextAccessor)
{
    public async Task<DocumentResponse> HandleAsync(Guid documentId, CancellationToken ct = default)
    {
        var context = contextAccessor.GetRequiredContext();
        var document = await documentRepository.GetByIdAsync(context.TenantId, documentId, ct);

        if (document is null)
            throw new AppNotFoundException($"Document '{documentId}' was not found.");

        if (string.Equals(context.Role, Roles.Viewer, StringComparison.Ordinal) &&
            document.Status != DocumentStatus.Indexed)
        {
            throw new AppNotFoundException($"Document '{documentId}' was not found.");
        }

        return DocumentResponse.FromEntity(document);
    }
}

public sealed class DeleteDocumentHandler(
    IDocumentRepository documentRepository,
    IAuditLogRepository auditLogRepository,
    IObjectStorageService objectStorage,
    ITenantContextAccessor contextAccessor,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(Guid documentId, CancellationToken ct = default)
    {
        var context = contextAccessor.GetRequiredContext();

        if (!string.Equals(context.Role, Roles.Admin, StringComparison.Ordinal))
            throw new AppForbiddenException("Only Admin role can delete documents.");

        var document = await documentRepository.GetByIdAsync(context.TenantId, documentId, ct);
        if (document is null)
            throw new AppNotFoundException($"Document '{documentId}' was not found.");

        await objectStorage.DeleteAsync(document.StorageKey, ct);
        await documentRepository.DeleteAsync(context.TenantId, documentId, ct);

        var auditLog = AuditLog.Create(
            tenantId: context.TenantId,
            userId: context.UserId,
            userRole: context.Role,
            action: AuditActions.DocumentDeleted,
            resourceType: "Document",
            resourceId: documentId.ToString("D"),
            correlationId: context.CorrelationId,
            metadataJson: JsonSerializer.Serialize(new { fileName = document.FileName }),
            utcNow: timeProvider.GetUtcNow());

        await auditLogRepository.AddAsync(auditLog, ct);
        await documentRepository.SaveChangesAsync(ct);
    }
}
