using Krono.Api.Models;
using Krono.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Krono.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class PaymentsController(
    AnalysisStore store,
    AsaasPaymentService asaasService,
    GoogleAuthService googleAuth) : ControllerBase
{
    [HttpPost("checkout")]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request, CancellationToken ct)
    {
        var user = await googleAuth.ValidateRequestAsync(Request);
        if (user is null)
            return Unauthorized(new { error = "Faça login com o Google para gerar o Pix." });

        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.CpfCnpj))
            return BadRequest(new { error = "Informe nome completo e CPF/CNPJ." });

        decimal amount;
        int days;
        string description;

        try
        {
            (amount, days, description) = KronoPlans.Resolve(request.PlanCode);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }

        try
        {
            var normalizedPlan = request.PlanCode.Trim().ToLowerInvariant();
            var externalRef = $"{user.UserId}:{normalizedPlan}";

            var pix = await asaasService.CreatePixChargeAsync(
                request.Name.Trim(),
                user.Email,
                request.CpfCnpj.Trim(),
                amount,
                description,
                externalRef,
                ct);

            store.RegisterPayment(new PendingPayment
            {
                PaymentId = pix.PaymentId,
                UserId = user.UserId,
                Email = user.Email,
                PlanCode = normalizedPlan,
                Days = days,
                Amount = amount,
                AnalysisId = request.AnalysisId
            });

            return Ok(new CheckoutResponse(
                pix.PaymentId,
                normalizedPlan,
                days,
                amount,
                pix.Status,
                pix.PixPayload,
                pix.PixEncodedImageBase64
            ));
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = ex.Message });
        }
    }
}