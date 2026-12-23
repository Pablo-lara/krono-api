using System.Collections.Concurrent;
using System.Text.Json;
using Krono.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Krono.Api.Controllers;

[ApiController]
[Route("api/webhooks/asaas")]
public sealed class AsaasWebhookController(
    AnalysisStore store,
    IConfiguration configuration,
    ILogger<AsaasWebhookController> logger) : ControllerBase
{
    private static readonly ConcurrentDictionary<string, DateTimeOffset> ProcessedEvents = new();

    [HttpPost]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        var expectedToken = configuration["Asaas:WebhookToken"];
        if (string.IsNullOrWhiteSpace(expectedToken))
        {
            logger.LogError("Asaas:WebhookToken não configurado.");
            return StatusCode(StatusCodes.Status500InternalServerError);
        }

        var receivedToken = Request.Headers["asaas-access-token"].FirstOrDefault();
        if (!string.Equals(receivedToken, expectedToken, StringComparison.Ordinal))
        {
            logger.LogWarning("Webhook do Asaas rejeitado: token inválido ou ausente.");
            return Unauthorized();
        }

        using var reader = new StreamReader(Request.Body);
        var rawBody = await reader.ReadToEndAsync(ct);

        if (string.IsNullOrWhiteSpace(rawBody))
            return BadRequest(new { error = "Payload vazio." });

        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;

        var eventId = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
        var eventType = root.TryGetProperty("event", out var evtProp) ? evtProp.GetString() : null;

        if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(eventType))
            return BadRequest(new { error = "Evento inválido (sem id ou event)." });

        if (!ProcessedEvents.TryAdd(eventId, DateTimeOffset.UtcNow))
        {
            logger.LogInformation("Webhook Asaas duplicado ignorado: {EventId}", eventId);
            return Ok(new { received = true, duplicate = true });
        }

        string? paymentId = null;
        if (root.TryGetProperty("payment", out var payObj) && payObj.TryGetProperty("id", out var payIdProp))
        {
            paymentId = payIdProp.GetString();
        }

        if (string.IsNullOrWhiteSpace(paymentId))
            return Ok(new { received = true, ignored = true });

        if (eventType is "PAYMENT_RECEIVED" or "PAYMENT_CONFIRMED")
        {
            var marked = store.ConfirmPayment(paymentId);
            logger.LogInformation(
                "Webhook Asaas {EventType} ({EventId}) payment={PaymentId} marked={Marked}",
                eventType, eventId, paymentId, marked);
        }

        return Ok(new { received = true, eventId, eventType, paymentId });
    }
}