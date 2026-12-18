using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Application.Handlers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCloud.ControlPlane.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IssueTokenHandler issueTokenHandler) : ControllerBase
{
    /// <summary>
    /// Issues a signed JWT for local PoC / demo flows (replaces external IdP in MVP).
    /// </summary>
    [HttpPost("token")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TokenResponse>> IssueToken(
        [FromBody] TokenRequest request,
        CancellationToken ct)
    {
        var response = await issueTokenHandler.HandleAsync(request, ct);
        return Ok(response);
    }
}
