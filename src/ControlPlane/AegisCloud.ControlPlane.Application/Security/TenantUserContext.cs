namespace AegisCloud.ControlPlane.Application.Security;

public sealed record TenantUserContext(
    string UserId,
    string TenantId,
    string Role,
    string CorrelationId);
