using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

/// <summary>Small direct writes used only by the --seed-demo command (never by the running app).</summary>
public static class DemoData
{
    public static async Task<bool> UserExistsAsync(NpgsqlDataSource source, string email, CancellationToken ct = default) =>
        await source.ScalarAsync("SELECT EXISTS (SELECT 1 FROM public.project_users WHERE lower(email) = lower($1))", ct, email) is true;

    public static async Task<Guid> AddUserAsync(NpgsqlDataSource source, string role, string name, string email, string passwordHash, Guid? businessId,
        DateTime? createdUtc = null, DateTime? lastLoginUtc = null, CancellationToken ct = default)
    {
        var id = Guid.NewGuid();
        await source.ScalarAsync(@"INSERT INTO public.project_users (id, business_id, display_name, email, password_hash, role_name, created_at, last_login_at)
            VALUES ($1,$2,$3,$4,$5,$6, coalesce($7::timestamptz, now()), $8::timestamptz)", ct, id, businessId, name, email, passwordHash, role, createdUtc, lastLoginUtc);
        return id;
    }

    /// <summary>The administrator who "owns" the sample staff: the preferred email if it exists, otherwise the oldest active one.</summary>
    public static async Task<Guid?> FindAdminAsync(NpgsqlDataSource source, string preferredEmail, CancellationToken ct = default) =>
        await source.ScalarAsync(@"SELECT id FROM public.project_users WHERE role_name = 'PlatformAdmin' AND is_active
            ORDER BY (lower(email) = lower($1)) DESC, created_at LIMIT 1", ct, preferredEmail) as Guid?;

    /// <summary>
    /// Moves everything recorded in the last few minutes for one application, case, account or invitation back to the given time,
    /// so sample history is spread over months instead of one second. Call it after each step.
    /// </summary>
    public static Task BackdateAsync(NpgsqlDataSource source, Guid id, DateTime whenUtc, CancellationToken ct = default) =>
        source.ScalarAsync(@"WITH recent AS (SELECT now() - interval '10 minutes' AS t),
            a AS (UPDATE public.project_audit_log SET action_at = $2 FROM recent WHERE action_at > t AND (entity_id = $1
                  OR entity_id IN (SELECT b.id FROM public.businesses b WHERE b.application_id = $1)
                  OR entity_id IN (SELECT i.id FROM public.project_invitations i JOIN public.businesses b ON b.id = i.business_id WHERE b.application_id = $1))),
            b AS (UPDATE public.business_applications x SET created_at = CASE WHEN created_at > t THEN $2 ELSE created_at END, updated_at = $2 FROM recent WHERE x.id = $1),
            c AS (UPDATE public.business_application_reviews SET reviewed_at = $2 FROM recent WHERE application_id = $1 AND reviewed_at > t),
            d AS (UPDATE public.businesses SET created_at = $2, updated_at = $2 FROM recent WHERE application_id = $1 AND created_at > t),
            e AS (UPDATE public.case_reviews SET reviewed_at = $2 FROM recent WHERE case_id = $1 AND reviewed_at > t),
            f AS (UPDATE public.case_settlement_history SET changed_at = $2 FROM recent WHERE case_id = $1 AND changed_at > t),
            g AS (UPDATE public.project_invitations i SET created_at = $2, expires_at = $2 + interval '48 hours' FROM recent
                  WHERE created_at > t AND (i.id = $1 OR i.business_id IN (SELECT id FROM public.businesses WHERE application_id = $1))),
            h AS (UPDATE public.email_notifications n SET created_at = $2, last_attempt_at = $2 FROM recent
                  WHERE n.created_at > t AND n.invitation_id IN (SELECT i.id FROM public.project_invitations i LEFT JOIN public.businesses b ON b.id = i.business_id
                                                                WHERE i.id = $1 OR b.application_id = $1)),
            u AS (UPDATE public.project_users SET created_at = $2 FROM recent WHERE id = $1 AND created_at > t)
            UPDATE public.defaulter_cases SET created_at = CASE WHEN created_at > t THEN $2 ELSE created_at END, updated_at = $2,
                settlement_updated_at = CASE WHEN settlement_updated_at > t THEN $2 ELSE settlement_updated_at END FROM recent WHERE id = $1", ct, id, whenUtc);

    public static async Task<Guid?> FindInvitationAsync(NpgsqlDataSource source, string email, CancellationToken ct = default) =>
        await source.ScalarAsync("SELECT id FROM public.project_invitations WHERE lower(email) = lower($1) ORDER BY created_at DESC LIMIT 1", ct, email) as Guid?;

    /// <summary>Switches demo accounts off and suspends their businesses. Nothing is deleted, so the audit trail stays intact.</summary>
    public static async Task<int> DisableAsync(NpgsqlDataSource source, IReadOnlyList<string> emails, CancellationToken ct = default)
    {
        var lowered = emails.Select(e => e.ToLowerInvariant()).ToArray();
        await source.ScalarAsync(@"UPDATE public.businesses SET is_active = false, updated_at = now()
            WHERE id IN (SELECT business_id FROM public.project_users WHERE lower(email) = ANY($1) AND business_id IS NOT NULL)", ct, (object)lowered);
        return Convert.ToInt32(await source.ScalarAsync(@"WITH changed AS (
            UPDATE public.project_users SET is_active = false, updated_at = clock_timestamp() WHERE lower(email) = ANY($1) AND is_active RETURNING 1)
            SELECT count(*) FROM changed", ct, (object)lowered));
    }

    /// <summary>The business created by an approved application, with its invitation marked used (the demo owner account replaces it).</summary>
    public static async Task<Guid> ClaimBusinessAsync(NpgsqlDataSource source, Guid applicationId, CancellationToken ct = default)
    {
        var id = await source.ScalarAsync("SELECT id FROM public.businesses WHERE application_id = $1", ct, applicationId) as Guid?
                 ?? throw new InvalidOperationException("The demo application was not approved.");
        await source.ScalarAsync("UPDATE public.project_invitations SET is_used = true WHERE business_id = $1", ct, id);
        return id;
    }
}
