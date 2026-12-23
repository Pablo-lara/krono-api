using System.Text.Json;
using Krono.Api.Models;
using Npgsql;
using NpgsqlTypes;

namespace Krono.Api.Services;

public sealed class AnalysisSession
{
    public required Guid Id { get; init; }
    public string? OwnerUserId { get; set; }
    public required string ResumeText { get; init; }
    public required string JobDescription { get; init; }
    public required AnaliseCurriculoResponse Analysis { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class UserAccessPass
{
    public required string UserId { get; init; }
    public required string Email { get; set; }
    public required string PlanCode { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public bool IsActive => ExpiresAt > DateTimeOffset.UtcNow;
}

public sealed class PendingPayment
{
    public required string PaymentId { get; init; }
    public required string UserId { get; init; }
    public required string Email { get; init; }
    public required string PlanCode { get; init; }
    public required int Days { get; init; }
    public required decimal Amount { get; init; }
    public Guid? AnalysisId { get; init; }
    public bool Processed { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class AnalysisStore(NpgsqlDataSource dataSource)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public AnalysisSession Create(
        string resumeText,
        string jobDescription,
        AnaliseCurriculoResponse analysis,
        string? ownerUserId = null)
    {
        var session = new AnalysisSession
        {
            Id = Guid.NewGuid(),
            OwnerUserId = ownerUserId,
            ResumeText = resumeText,
            JobDescription = jobDescription,
            Analysis = analysis,
            CreatedAt = DateTimeOffset.UtcNow
        };

        var analysisJson = JsonSerializer.Serialize(analysis, JsonOptions);

        using var conn = dataSource.OpenConnection();
        using var cmd = new NpgsqlCommand("""
            INSERT INTO analysis_sessions (id, owner_user_id, resume_text, job_description, analysis_json, created_at)
            VALUES (@id, @owner_user_id, @resume_text, @job_description, @analysis_json, @created_at);
            """, conn);

        cmd.Parameters.AddWithValue("id", session.Id);
        cmd.Parameters.AddWithValue("owner_user_id", (object?)ownerUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("resume_text", resumeText);
        cmd.Parameters.AddWithValue("job_description", jobDescription);
        cmd.Parameters.Add(new NpgsqlParameter("analysis_json", NpgsqlDbType.Jsonb) { Value = analysisJson });
        cmd.Parameters.AddWithValue("created_at", session.CreatedAt);

        cmd.ExecuteNonQuery();
        return session;
    }

    public AnalysisSession? Get(Guid id)
    {
        using var conn = dataSource.OpenConnection();
        using var cmd = new NpgsqlCommand("""
            SELECT id, owner_user_id, resume_text, job_description, analysis_json, created_at
            FROM analysis_sessions
            WHERE id = @id;
            """, conn);

        cmd.Parameters.AddWithValue("id", id);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        var analysisJson = reader.GetString(4);
        var analysis = JsonSerializer.Deserialize<AnaliseCurriculoResponse>(analysisJson, JsonOptions)
            ?? throw new InvalidOperationException("Não foi possível desserializar analysis_json do banco.");

        return new AnalysisSession
        {
            Id = reader.GetGuid(0),
            OwnerUserId = reader.IsDBNull(1) ? null : reader.GetString(1),
            ResumeText = reader.GetString(2),
            JobDescription = reader.GetString(3),
            Analysis = analysis,
            CreatedAt = reader.GetFieldValue<DateTimeOffset>(5)
        };
    }

    public void RegisterPayment(PendingPayment payment)
    {
        using var conn = dataSource.OpenConnection();
        using var cmd = new NpgsqlCommand("""
            INSERT INTO payments (payment_id, user_id, email, plan_code, days, amount, analysis_id, processed, created_at)
            VALUES (@payment_id, @user_id, @email, @plan_code, @days, @amount, @analysis_id, FALSE, @created_at)
            ON CONFLICT (payment_id) DO NOTHING;
            """, conn);

        cmd.Parameters.AddWithValue("payment_id", payment.PaymentId);
        cmd.Parameters.AddWithValue("user_id", payment.UserId);
        cmd.Parameters.AddWithValue("email", payment.Email);
        cmd.Parameters.AddWithValue("plan_code", payment.PlanCode);
        cmd.Parameters.AddWithValue("days", payment.Days);
        cmd.Parameters.AddWithValue("amount", payment.Amount);
        cmd.Parameters.AddWithValue("analysis_id", (object?)payment.AnalysisId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("created_at", payment.CreatedAt);

        cmd.ExecuteNonQuery();
    }

    public UserAccessPass? GetPass(string userId)
    {
        using var conn = dataSource.OpenConnection();
        using var cmd = new NpgsqlCommand("""
            SELECT user_id, email, plan_code, expires_at
            FROM user_access_passes
            WHERE user_id = @user_id;
            """, conn);

        cmd.Parameters.AddWithValue("user_id", userId);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        return new UserAccessPass
        {
            UserId = reader.GetString(0),
            Email = reader.GetString(1),
            PlanCode = reader.GetString(2),
            ExpiresAt = reader.GetFieldValue<DateTimeOffset>(3)
        };
    }

    public bool HasActivePass(string userId)
    {
        var pass = GetPass(userId);
        return pass is not null && pass.IsActive;
    }

    public bool ConfirmPayment(string paymentId)
    {
        using var conn = dataSource.OpenConnection();
        using var tx = conn.BeginTransaction();

        string userId;
        string email;
        string planCode;
        int days;
        bool processed;

        using (var selectCmd = new NpgsqlCommand("""
            SELECT user_id, email, plan_code, days, processed
            FROM payments
            WHERE payment_id = @payment_id
            FOR UPDATE;
            """, conn, tx))
        {
            selectCmd.Parameters.AddWithValue("payment_id", paymentId);
            using var reader = selectCmd.ExecuteReader();
            if (!reader.Read())
            {
                tx.Rollback();
                return false;
            }

            userId = reader.GetString(0);
            email = reader.GetString(1);
            planCode = reader.GetString(2);
            days = reader.GetInt32(3);
            processed = reader.GetBoolean(4);
        }

        // Idempotência: ignora webhooks duplicados
        if (processed)
        {
            tx.Commit();
            return true;
        }

        using (var updatePayCmd = new NpgsqlCommand("""
            UPDATE payments
            SET processed = TRUE, processed_at = NOW()
            WHERE payment_id = @payment_id;
            """, conn, tx))
        {
            updatePayCmd.Parameters.AddWithValue("payment_id", paymentId);
            updatePayCmd.ExecuteNonQuery();
        }

        using (var upsertPassCmd = new NpgsqlCommand("""
            INSERT INTO user_access_passes (user_id, email, plan_code, expires_at, updated_at)
            VALUES (@user_id, @email, @plan_code, NOW() + make_interval(days => @days), NOW())
            ON CONFLICT (user_id) DO UPDATE
            SET email = EXCLUDED.email,
                plan_code = EXCLUDED.plan_code,
                expires_at = GREATEST(user_access_passes.expires_at, NOW()) + make_interval(days => @days),
                updated_at = NOW();
            """, conn, tx))
        {
            upsertPassCmd.Parameters.AddWithValue("user_id", userId);
            upsertPassCmd.Parameters.AddWithValue("email", email);
            upsertPassCmd.Parameters.AddWithValue("plan_code", planCode);
            upsertPassCmd.Parameters.AddWithValue("days", days);
            upsertPassCmd.ExecuteNonQuery();
        }

        tx.Commit();
        return true;
    }

    public bool TryRegisterWebhookEvent(string eventId, string eventType, string? paymentId)
    {
        using var conn = dataSource.OpenConnection();
        using var cmd = new NpgsqlCommand("""
            INSERT INTO webhook_events (event_id, provider, event_type, payment_id)
            VALUES (@event_id, 'asaas', @event_type, @payment_id)
            ON CONFLICT (event_id) DO NOTHING;
            """, conn);

        cmd.Parameters.AddWithValue("event_id", eventId);
        cmd.Parameters.AddWithValue("event_type", eventType);
        cmd.Parameters.AddWithValue("payment_id", (object?)paymentId ?? DBNull.Value);

        var rows = cmd.ExecuteNonQuery();
        return rows > 0;
    }
}