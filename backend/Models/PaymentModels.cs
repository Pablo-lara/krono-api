namespace Krono.Api.Models;

public static class KronoPlans
{
    public const string Pass15Days = "pass_15d";
    public const string Pass30Days = "pass_30d";

    public static (decimal Amount, int Days, string Description) Resolve(string planCode) =>
        planCode?.Trim().ToLowerInvariant() switch
        {
            Pass15Days => (20.90m, 15, "Krono - Passe de acesso por 15 dias"),
            Pass30Days => (34.90m, 30, "Krono - Passe de acesso por 30 dias"),
            _ => throw new ArgumentException("Plano inválido. Use 'pass_15d' ou 'pass_30d'.")
        };
}

public sealed record CheckoutRequest(
    Guid? AnalysisId,
    string PlanCode,
    string Name,
    string CpfCnpj
);

public sealed record CheckoutResponse(
    string PaymentId,
    string PlanCode,
    int Days,
    decimal Amount,
    string Status,
    string? PixPayload,
    string? PixEncodedImageBase64
);

public sealed record UserAccessResponse(
    string UserId,
    string Email,
    bool HasActivePass,
    string? PlanCode,
    DateTimeOffset? ExpiresAt
);

public sealed record AnalysisStatusResponse(
    Guid AnalysisId,
    bool IsUnlocked,
    DateTimeOffset? ExpiresAt
);