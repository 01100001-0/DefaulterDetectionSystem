-- Runs after every table exists. Safe to re-run.

-- ---------------------------------------------------------------------------
-- Signed-in sessions. The cookie carries only the session id; the server decides if it still counts.
-- So signing out really ends the session, even if somebody copied the cookie.
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.user_sessions (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES public.project_users(id) ON DELETE CASCADE,
    browser_hash text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    expires_at timestamptz NOT NULL,
    ended_at timestamptz
);
CREATE INDEX IF NOT EXISTS ix_user_sessions_user ON public.user_sessions (user_id, expires_at);

CREATE OR REPLACE FUNCTION public.sp_session_start(p_id uuid, p_user uuid, p_browser_hash text, p_expires timestamptz)
RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    DELETE FROM public.user_sessions WHERE user_id = p_user AND expires_at < now() - interval '30 days';
    INSERT INTO public.user_sessions (id, user_id, browser_hash, expires_at) VALUES (p_id, p_user, p_browser_hash, p_expires);
END;
$$;

-- The signed-in account, or no row when the session ended, expired, or comes from a different browser.
-- p_browser_hash NULL = an open Blazor page re-checking itself (it has no request headers).
CREATE OR REPLACE FUNCTION public.sp_session_account(p_id uuid, p_user uuid, p_browser_hash text)
RETURNS TABLE (id uuid, business_id uuid, display_name text, email text, password_hash text, role_name text, is_active boolean, updated_at timestamptz)
LANGUAGE sql STABLE AS $$
    SELECT a.* FROM public.user_sessions s CROSS JOIN LATERAL public.sp_account_find_id(s.user_id) a
    WHERE s.id = p_id AND s.user_id = p_user AND s.ended_at IS NULL AND s.expires_at > now()
      AND (p_browser_hash IS NULL OR s.browser_hash = p_browser_hash);
$$;

CREATE OR REPLACE FUNCTION public.sp_session_end(p_id uuid)
RETURNS void LANGUAGE sql AS $$
    UPDATE public.user_sessions SET ended_at = now() WHERE id = p_id AND ended_at IS NULL;
$$;

-- Stores a stronger hash of the same password. updated_at stays the same, so nobody is signed out.
CREATE OR REPLACE FUNCTION public.sp_account_upgrade_hash(p_id uuid, p_expected_hash text, p_new_hash text)
RETURNS void LANGUAGE sql AS $$
    UPDATE public.project_users SET password_hash = p_new_hash WHERE id = p_id AND password_hash = p_expected_hash AND length(p_new_hash) > 0;
$$;

-- ---------------------------------------------------------------------------
-- Length limits (the same numbers as FieldLimits in C#). NOT VALID = applies to every new or changed row,
-- without failing on rows saved before the limits existed.
-- ---------------------------------------------------------------------------
DO $$
DECLARE r record; v_name text;
BEGIN
    FOR r IN SELECT * FROM (VALUES
        ('business_applications','business_name',150), ('business_applications','registration_number',60), ('business_applications','business_email',254),
        ('business_applications','business_phone',40), ('business_applications','business_address',300), ('business_applications','city',100),
        ('business_applications','representative_name',100), ('business_applications','representative_email',254), ('business_applications','representative_phone',40),
        ('project_users','display_name',100), ('project_users','email',254),
        ('case_people','full_name',100), ('case_people','phone_number',40), ('case_people','complete_address',300),
        ('defaulter_cases','product_name',150), ('defaulter_cases','product_category',100), ('defaulter_cases','invoice_reference',60),
        ('defaulter_cases','contact_attempts',500), ('defaulter_cases','description',2000),
        ('business_application_reviews','reason',500), ('case_reviews','reason',500), ('case_settlement_history','note',500),
        ('project_evidence','file_name',150)) AS t(tbl, col, max_length)
    LOOP
        v_name := format('ck_%s_%s_length', r.tbl, r.col);
        IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = v_name) THEN
            EXECUTE format('ALTER TABLE public.%I ADD CONSTRAINT %I CHECK (length(%I) <= %s) NOT VALID', r.tbl, v_name, r.col, r.max_length);
        END IF;
    END LOOP;
END $$;

-- ---------------------------------------------------------------------------
-- Indexes for the paged lists and the registration-number check
-- ---------------------------------------------------------------------------
CREATE INDEX IF NOT EXISTS ix_cases_business_newest       ON public.defaulter_cases (business_id, created_at DESC, id);
CREATE INDEX IF NOT EXISTS ix_cases_waiting               ON public.defaulter_cases (created_at, id) WHERE status = 'Pending';
CREATE INDEX IF NOT EXISTS ix_applications_waiting        ON public.business_applications (created_at, id)
    WHERE representative_review_status = 'Pending' AND business_review_status <> 'Rejected';
CREATE INDEX IF NOT EXISTS ix_applications_registration   ON public.business_applications (lower(trim(registration_number)));
CREATE INDEX IF NOT EXISTS ix_businesses_registration     ON public.businesses (lower(trim(registration_number)));

-- Which version of these scripts this database has; DatabaseSetup writes it and the app compares it at startup.
CREATE TABLE IF NOT EXISTS public.schema_info (
    only_row boolean PRIMARY KEY DEFAULT true CHECK (only_row),
    scripts_hash text NOT NULL,
    applied_at timestamptz NOT NULL DEFAULT now()
);
