using System.Text.Json;
using System.Text.RegularExpressions;
using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Application.Exceptions;
using AegisCloud.ControlPlane.Domain.Constants;
using AegisCloud.ControlPlane.Domain.Entities;

namespace AegisCloud.ControlPlane.Application.Handlers;

public sealed partial class IssueTokenHandler(
    IJwtTokenGenerator tokenGenerator,
    IAuditLogRepository auditLogRepository,
    ITenantContextAccessor contextAccessor,
    TimeProvider timeProvider)
{
    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9_-]{1,63}$", RegexOptions.Compiled)]
    private static partial Regex SafeIdentifierRegex();

    public async Task<TokenResponse> HandleAsync(TokenRequest request, CancellationToken ct = default)
    {
        var tenantId = request.TenantId?.Trim() ?? string.Empty;
        var userId = request.UserId?.Trim() ?? string.Empty;

        if (!SafeIdentifierRegex().IsMatch(tenantId))
            throw new AppValidationException("TenantId must be 2-64 characters and contain only letters, digits, '-' or '_'.");

        if (!SafeIdentifierRegex().IsMatch(userId))
            throw new AppValidationException("UserId must be 2-64 characters and contain only letters, digits, '-' or '_'.");

        if (!Roles.TryNormalize(request.Role, out var normalizedRole))
            throw new AppValidationException($"Role must be one of: {Roles.Admin}, {Roles.Analyst}, {Roles.Viewer}.");

        var (token, expiresAt) = tokenGenerator.GenerateToken(userId, tenantId, normalizedRole);

        var auditLog = AuditLog.Create(
            tenantId: tenantId,
            userId: userId,
            userRole: normalizedRole,
            action: AuditActions.TokenIssued,
            resourceType: "Auth",
            resourceId: userId,
            correlationId: contextAccessor.GetCorrelationId(),
            metadataJson: JsonSerializer.Serialize(new { role = normalizedRole, expiresAt }),
            utcNow: timeProvider.GetUtcNow());

        await auditLogRepository.AddAsync(auditLog, ct);
        await auditLogRepository.SaveChangesAsync(ct);

        return new TokenResponse(
            AccessToken: token,
            TokenType: "Bearer",
            ExpiresAt: expiresAt,
            TenantId: tenantId,
            UserId: userId,
            Role: normalizedRole);
    }
}
