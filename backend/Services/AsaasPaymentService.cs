using System.Net.Http.Json;
using System.Text.Json;

namespace Krono.Api.Services;

public sealed record AsaasPixResult(
    string PaymentId,
    string Status,
    string? PixPayload,
    string? PixEncodedImageBase64
);

public sealed class AsaasPaymentService(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<AsaasPaymentService> logger)
{
    private string ApiKey => configuration["Asaas:ApiKey"]
        ?? throw new InvalidOperationException("Asaas:ApiKey não configurada.");

    private string BaseUrl => (configuration["Asaas:BaseUrl"] ?? "https://api-sandbox.asaas.com/v3").TrimEnd('/');

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, object? body = null)
    {
        var req = new HttpRequestMessage(method, $"{BaseUrl}{path}");
        req.Headers.Add("access_token", ApiKey);
        req.Headers.TryAddWithoutValidation("User-Agent", "Krono.Api/1.0");
        if (body is not null)
            req.Content = JsonContent.Create(body);
        return req;
    }

    public async Task<AsaasPixResult> CreatePixChargeAsync(
        string name,
        string email,
        string cpfCnpj,
        decimal value,
        string description,
        string externalReference,
        CancellationToken ct = default)
    {
        var cleanDoc = new string(cpfCnpj.Where(char.IsDigit).ToArray());

        // 1. Busca ou cria cliente no Asaas
        var customerId = await GetOrCreateCustomerAsync(name, email, cleanDoc, ct);

        // 2. Cria cobrança Pix
        var dueDate = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
        var paymentPayload = new
        {
            customer = customerId,
            billingType = "PIX",
            value,
            dueDate,
            description,
            externalReference
        };

        using var payResp = await httpClient.SendAsync(CreateRequest(HttpMethod.Post, "/payments", paymentPayload), ct);
        var payRaw = await payResp.Content.ReadAsStringAsync(ct);
        if (!payResp.IsSuccessStatusCode)
        {
            logger.LogError(
                "Erro ao criar cobrança no Asaas ({StatusCode}): {Body}",
                (int)payResp.StatusCode,
                payRaw);
            throw new HttpRequestException($"Erro ao criar cobrança no Asaas ({(int)payResp.StatusCode}): {payRaw}");
        }

        using var payDoc = JsonDocument.Parse(payRaw);
        var paymentId = payDoc.RootElement.GetProperty("id").GetString()!;
        var status = payDoc.RootElement.GetProperty("status").GetString() ?? "PENDING";

        // 3. Busca QR Code Pix (com breve retry caso ainda não esteja pronto)
        string? pixPayload = null;
        string? pixImage = null;
        string lastQrRaw = string.Empty;
        int lastQrStatus = 0;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var qrResp = await httpClient.SendAsync(CreateRequest(HttpMethod.Get, $"/payments/{paymentId}/pixQrCode"), ct);
            lastQrStatus = (int)qrResp.StatusCode;
            lastQrRaw = await qrResp.Content.ReadAsStringAsync(ct);

            if (qrResp.IsSuccessStatusCode)
            {
                using var qrDoc = JsonDocument.Parse(lastQrRaw);
                pixPayload = qrDoc.RootElement.TryGetProperty("payload", out var p) ? p.GetString() : null;
                pixImage = qrDoc.RootElement.TryGetProperty("encodedImage", out var img) ? img.GetString() : null;
                break;
            }

            logger.LogWarning(
                "Asaas retornou {StatusCode} ao buscar pixQrCode para {PaymentId} (tentativa {Attempt}/3): {Body}",
                lastQrStatus,
                paymentId,
                attempt + 1,
                lastQrRaw);

            if (attempt < 2)
                await Task.Delay(500, ct);
        }

        if (string.IsNullOrWhiteSpace(pixPayload) && string.IsNullOrWhiteSpace(pixImage))
        {
            throw new HttpRequestException(
                $"Falha ao obter QR Code Pix no Asaas para {paymentId} ({lastQrStatus}): {lastQrRaw}");
        }

        return new AsaasPixResult(paymentId, status, pixPayload, pixImage);
    }

    private async Task<string> GetOrCreateCustomerAsync(string name, string email, string cpfCnpj, CancellationToken ct)
    {
        using var findResp = await httpClient.SendAsync(
            CreateRequest(HttpMethod.Get, $"/customers?cpfCnpj={Uri.EscapeDataString(cpfCnpj)}"), ct);

        if (findResp.IsSuccessStatusCode)
        {
            var findRaw = await findResp.Content.ReadAsStringAsync(ct);
            using var findDoc = JsonDocument.Parse(findRaw);
            if (findDoc.RootElement.TryGetProperty("data", out var data) && data.GetArrayLength() > 0)
            {
                return data[0].GetProperty("id").GetString()!;
            }
        }

        var createPayload = new { name, email, cpfCnpj };
        using var createResp = await httpClient.SendAsync(CreateRequest(HttpMethod.Post, "/customers", createPayload), ct);
        var createRaw = await createResp.Content.ReadAsStringAsync(ct);
        if (!createResp.IsSuccessStatusCode)
            throw new HttpRequestException($"Erro ao criar cliente no Asaas ({(int)createResp.StatusCode}): {createRaw}");

        using var createDoc = JsonDocument.Parse(createRaw);
        return createDoc.RootElement.GetProperty("id").GetString()!;
    }
}