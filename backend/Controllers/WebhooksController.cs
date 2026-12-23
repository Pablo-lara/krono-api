using System.Text.Json;
using Krono.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Krono.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class WebhooksController(
    AnalysisStore store,
    IConfiguration configuration) : ControllerBase
{
    [HttpPost("payment")]
    public IActionResult PaymentWebhook([FromBody] JsonElement payload)
    {
        var expectedToken = configuration["Asaas:WebhookToken"];
        if (!string.IsNullOrWhiteSpace(expectedToken))
        {
            var receivedToken = Request.Headers["asaas-access-token"].FirstOrDefault();
            if (!string.Equals(expectedToken, receivedToken, StringComparison.Ordinal))
                return Unauthorized(new { error = "Token de webhook inválido." });
        }

        var eventName = payload.TryGetProperty("event", out var ev) ? ev.GetString() : null;
        if (eventName is not ("PAYMENT_RECEIVED" or "PAYMENT_CONFIRMED"))
            return Ok(new { ignored = true, @event = eventName });

        if (!payload.TryGetProperty("payment", out var payment) ||
            !payment.TryGetProperty("id", out var idProp))
        {
            return BadRequest(new { error = "Payload sem payment.id." });
        }

        var paymentId = idProp.GetString();
        if (string.IsNullOrWhiteSpace(paymentId))
            return BadRequest(new { error = "payment.id vazio." });

        var updated = store.ConfirmPayment(paymentId);
        return Ok(new { received = true, paymentId, updated });
    }
}