using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Application.Handlers;
using AegisCloud.ControlPlane.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCloud.ControlPlane.Api.Controllers;

[ApiController]
[Route("api/audit-logs")]
[Authorize(Roles = Roles.Admin)]
public sealed class AuditLogsController(ListAuditLogsHandler listAuditLogsHandler) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AuditLogResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AuditLogResponse>>> List(
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        var items = await listAuditLogsHandler.HandleAsync(limit, ct);
        return Ok(items);
    }
}
