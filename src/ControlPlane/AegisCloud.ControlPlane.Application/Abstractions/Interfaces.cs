using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Application.Security;
using AegisCloud.ControlPlane.Domain.Entities;
using AegisCloud.ControlPlane.Domain.Enums;

namespace AegisCloud.ControlPlane.Application.Abstractions;

public interface ITenantContextAccessor
{
    TenantUserContext GetRequiredContext();
    string GetCorrelationId();
}

public interface IDocumentRepository
{
    Task AddAsync(Document document, CancellationToken ct = default);
    Task<Document?> GetByIdAsync(string tenantId, Guid documentId, CancellationToken ct = default);
    Task<IReadOnlyList<Document>> ListByTenantAsync(
        string tenantId,
        DocumentStatus? status = null,
        int limit = 100,
        CancellationToken ct = default);
    Task<bool> DeleteAsync(string tenantId, Guid documentId, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IAuditLogRepository
{
    Task AddAsync(AuditLog auditLog, CancellationToken ct = default);
    Task<IReadOnlyList<AuditLog>> ListByTenantAsync(
        string tenantId,
        int limit = 100,
        CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IObjectStorageService
{
    Task UploadAsync(
        string storageKey,
        Stream content,
        long sizeBytes,
        string contentType,
        CancellationToken ct = default);

    Task DeleteAsync(string storageKey, CancellationToken ct = default);
}

public interface IEventPublisher
{
    Task PublishDocumentUploadedAsync(DocumentUploadedEvent @event, CancellationToken ct = default);
}

public interface IJwtTokenGenerator
{
    (string Token, DateTimeOffset ExpiresAt) GenerateToken(string userId, string tenantId, string role);
}
