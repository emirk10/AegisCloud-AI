using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Application.Exceptions;
using AegisCloud.ControlPlane.Application.Handlers;
using AegisCloud.ControlPlane.Domain.Constants;
using AegisCloud.ControlPlane.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCloud.ControlPlane.Api.Controllers;

[ApiController]
[Route("api/documents")]
[Authorize]
public sealed class DocumentsController(
    UploadDocumentHandler uploadHandler,
    ListDocumentsHandler listHandler,
    GetDocumentHandler getHandler,
    DeleteDocumentHandler deleteHandler) : ControllerBase
{
    private const long MultipartRequestLimitBytes = UploadDocumentHandler.MaxFileSizeBytes + 256 * 1024;

    [HttpPost]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Analyst}")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MultipartRequestLimitBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MultipartRequestLimitBytes)]
    [ProducesResponseType(typeof(DocumentResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DocumentResponse>> Upload(
        IFormFile? file,
        CancellationToken ct)
    {
        if (file is null)
            throw new AppValidationException("A multipart form field named 'file' is required.");

        await using var stream = file.OpenReadStream();
        var input = new UploadDocumentInput(
            FileName: file.FileName,
            ContentType: file.ContentType,
            SizeBytes: file.Length,
            Content: stream);

        var result = await uploadHandler.HandleAsync(input, ct);
        return AcceptedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpGet]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Analyst},{Roles.Viewer}")]
    [ProducesResponseType(typeof(IReadOnlyList<DocumentResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DocumentResponse>>> List(
        [FromQuery] DocumentStatus? status,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        var items = await listHandler.HandleAsync(status, limit, ct);
        return Ok(items);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Analyst},{Roles.Viewer}")]
    [ProducesResponseType(typeof(DocumentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DocumentResponse>> GetById(Guid id, CancellationToken ct)
    {
        var item = await getHandler.HandleAsync(id, ct);
        return Ok(item);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await deleteHandler.HandleAsync(id, ct);
        return NoContent();
    }
}
