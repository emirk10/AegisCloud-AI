using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Application.Exceptions;
using AegisCloud.ControlPlane.Domain.Constants;

namespace AegisCloud.ControlPlane.Application.Handlers;

public sealed class ListAuditLogsHandler(
    IAuditLogRepository auditLogRepository,
    ITenantContextAccessor contextAccessor)
{
    public async Task<IReadOnlyList<AuditLogResponse>> HandleAsync(
        int limit = 100,
        CancellationToken ct = default)
    {
        var context = contextAccessor.GetRequiredContext();

        if (!string.Equals(context.Role, Roles.Admin, StringComparison.Ordinal))
            throw new AppForbiddenException("Only Admin role can view audit logs.");

        var clampedLimit = Math.Clamp(limit, 1, 200);
        var logs = await auditLogRepository.ListByTenantAsync(context.TenantId, clampedLimit, ct);
        return logs.Select(AuditLogResponse.FromEntity).ToArray();
    }
}
