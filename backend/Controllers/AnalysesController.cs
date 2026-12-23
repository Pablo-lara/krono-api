using Krono.Api.Models;
using Krono.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Krono.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AnalysesController(
    AnalysisStore store,
    GoogleAuthService googleAuth,
    ResumePdfService pdfService) : ControllerBase
{
    [HttpGet("{id:guid}/status")]
    public async Task<IActionResult> GetStatus(Guid id)
    {
        var session = store.Get(id);
        if (session is null)
            return NotFound(new { error = "Análise não encontrada." });

        var user = await googleAuth.ValidateRequestAsync(Request);
        if (user is null)
            return Ok(new AnalysisStatusResponse(session.Id, false, null));

        var pass = store.GetPass(user.UserId);
        var isUnlocked = pass is not null && pass.IsActive;

        return Ok(new AnalysisStatusResponse(session.Id, isUnlocked, isUnlocked ? pass!.ExpiresAt : null));
    }

    [HttpGet("{id:guid}/resume.pdf")]
    public async Task<IActionResult> DownloadResumePdf(Guid id)
    {
        var session = store.Get(id);
        if (session is null)
            return NotFound(new { error = "Análise não encontrada." });

        var user = await googleAuth.ValidateRequestAsync(Request);
        if (user is null)
            return Unauthorized(new { error = "Faça login com o Google para baixar o PDF." });

        var pass = store.GetPass(user.UserId);
        if (pass is null || !pass.IsActive)
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                error = "Passe de acesso inativo ou expirado. Adquira o passe de 15 ou 30 dias para baixar."
            });

        var pdfBytes = pdfService.Generate(session, user.Email);
        return File(pdfBytes, "application/pdf", $"curriculo-krono-{id:N}.pdf");
    }
}