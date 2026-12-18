using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Domain.Entities;
using AegisCloud.ControlPlane.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AegisCloud.ControlPlane.Infrastructure.Persistence;

public sealed class DocumentRepository(ControlPlaneDbContext dbContext) : IDocumentRepository
{
    public async Task AddAsync(Document document, CancellationToken ct = default)
        => await dbContext.Documents.AddAsync(document, ct);

    public Task<Document?> GetByIdAsync(string tenantId, Guid documentId, CancellationToken ct = default)
        => dbContext.Documents
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.Id == documentId, ct);

    public async Task<IReadOnlyList<Document>> ListByTenantAsync(
        string tenantId,
        DocumentStatus? status = null,
        int limit = 100,
        CancellationToken ct = default)
    {
        var query = dbContext.Documents
            .AsNoTracking()
            .Where(d => d.TenantId == tenantId);

        if (status.HasValue)
            query = query.Where(d => d.Status == status.Value);

        return await query
            .OrderByDescending(d => d.CreatedAt)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<bool> DeleteAsync(string tenantId, Guid documentId, CancellationToken ct = default)
    {
        var entity = await dbContext.Documents
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.Id == documentId, ct);

        if (entity is null)
            return false;

        dbContext.Documents.Remove(entity);
        return true;
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
        => dbContext.SaveChangesAsync(ct);
}

public sealed class AuditLogRepository(ControlPlaneDbContext dbContext) : IAuditLogRepository
{
    public async Task AddAsync(AuditLog auditLog, CancellationToken ct = default)
        => await dbContext.AuditLogs.AddAsync(auditLog, ct);

    public async Task<IReadOnlyList<AuditLog>> ListByTenantAsync(
        string tenantId,
        int limit = 100,
        CancellationToken ct = default)
    {
        return await dbContext.AuditLogs
            .AsNoTracking()
            .Where(a => a.TenantId == tenantId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(limit)
            .ToListAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
        => dbContext.SaveChangesAsync(ct);
}
