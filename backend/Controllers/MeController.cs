using Krono.Api.Models;
using Krono.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Krono.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class MeController(
    AnalysisStore store,
    GoogleAuthService googleAuth) : ControllerBase
{
    [HttpGet("access")]
    public async Task<IActionResult> GetAccess()
    {
        var user = await googleAuth.ValidateRequestAsync(Request);
        if (user is null)
            return Unauthorized(new { error = "Token do Google inválido ou ausente." });

        var pass = store.GetPass(user.UserId);
        var active = pass is not null && pass.IsActive;

        return Ok(new UserAccessResponse(
            user.UserId,
            user.Email,
            active,
            active ? pass!.PlanCode : null,
            active ? pass!.ExpiresAt : null
        ));
    }
}