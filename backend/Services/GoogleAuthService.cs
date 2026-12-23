using Google.Apis.Auth;

namespace Krono.Api.Services;

public sealed record AuthenticatedUser(string UserId, string Email, string? Name);

public sealed class GoogleAuthService(IConfiguration configuration)
{
    public async Task<AuthenticatedUser?> ValidateRequestAsync(HttpRequest request)
    {
        var authHeader = request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(authHeader) ||
            !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = authHeader["Bearer ".Length..].Trim();
        var clientId = configuration["Google:ClientId"];

        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(clientId))
            return null;

        try
        {
            var settings = new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = [clientId]
            };

            var payload = await GoogleJsonWebSignature.ValidateAsync(token, settings);
            return new AuthenticatedUser(payload.Subject, payload.Email, payload.Name);
        }
        catch (InvalidJwtException ex)
        {
            Console.WriteLine($"[GoogleAuth] InvalidJwtException: {ex.Message}");
            Console.WriteLine($"[GoogleAuth] Configured ClientId is null/empty: {string.IsNullOrWhiteSpace(clientId)}");
            return null;
        }
    }
}