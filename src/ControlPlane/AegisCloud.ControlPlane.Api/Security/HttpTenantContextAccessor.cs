using System.IdentityModel.Tokens.Jwt;
using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Application.Exceptions;
using AegisCloud.ControlPlane.Application.Security;
using AegisCloud.ControlPlane.Domain.Constants;

namespace AegisCloud.ControlPlane.Api.Security;

public sealed class HttpTenantContextAccessor(IHttpContextAccessor httpContextAccessor) : ITenantContextAccessor
{
    public TenantUserContext GetRequiredContext()
    {
        var httpContext = httpContextAccessor.HttpContext
            ?? throw new AppUnauthorizedException("No active HTTP context.");

        var user = httpContext.User;
        if (user?.Identity?.IsAuthenticated != true)
            throw new AppUnauthorizedException("Authentication is required.");

        var userId = user.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var tenantId = user.FindFirst(ClaimNames.TenantId)?.Value;
        var role = user.FindFirst(ClaimNames.Role)?.Value;

        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(tenantId) ||
            !Roles.TryNormalize(role, out var normalizedRole))
        {
            throw new AppUnauthorizedException("Authenticated token is missing required claims (sub, tenant_id, role).");
        }

        return new TenantUserContext(
            UserId: userId,
            TenantId: tenantId,
            Role: normalizedRole,
            CorrelationId: GetCorrelationId());
    }

    public string GetCorrelationId()
        => httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
}
