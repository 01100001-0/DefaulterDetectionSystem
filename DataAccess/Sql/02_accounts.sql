CREATE TABLE IF NOT EXISTS public.project_users (
    id uuid PRIMARY KEY,
    business_id uuid NULL,
    display_name text NOT NULL,
    email text NOT NULL,
    password_hash text NOT NULL,
    role_name text NOT NULL CHECK (role_name IN ('PlatformAdmin','BusinessVerifier','CaseVerifier','SupportAgent','BusinessPrimeAdmin','BusinessEmployee')),
    is_active boolean NOT NULL DEFAULT true,
    failed_login_count integer NOT NULL DEFAULT 0,
    lockout_until timestamptz NULL,
    last_login_at timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    CHECK ((role_name IN ('BusinessPrimeAdmin','BusinessEmployee')) = (business_id IS NOT NULL))
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_project_users_email ON public.project_users (lower(email));

CREATE TABLE IF NOT EXISTS public.project_invitations (
    id uuid PRIMARY KEY,
    business_id uuid NOT NULL,
    email text NOT NULL,
    role_name text NOT NULL CHECK (role_name IN ('BusinessPrimeAdmin','BusinessEmployee')),
    token_hash text NOT NULL UNIQUE,
    expires_at timestamptz NOT NULL,
    is_used boolean NOT NULL DEFAULT false,
    is_revoked boolean NOT NULL DEFAULT false
);

CREATE OR REPLACE FUNCTION public.sp_account_find_email(p_email text)
RETURNS TABLE (id uuid, business_id uuid, display_name text, email text, password_hash text, role_name text, is_active boolean, updated_at timestamptz)
LANGUAGE sql AS $$
    SELECT u.id, u.business_id, u.display_name, u.email, u.password_hash, u.role_name, u.is_active, u.updated_at
    FROM public.project_users u WHERE lower(u.email) = lower(p_email);
$$;

CREATE OR REPLACE FUNCTION public.sp_account_find_id(p_id uuid)
RETURNS TABLE (id uuid, business_id uuid, display_name text, email text, password_hash text, role_name text, is_active boolean, updated_at timestamptz)
LANGUAGE sql AS $$
    SELECT u.id, u.business_id, u.display_name, u.email, u.password_hash, u.role_name, u.is_active, u.updated_at
    FROM public.project_users u WHERE u.id = p_id;
$$;

CREATE OR REPLACE FUNCTION public.sp_account_record_login(p_id uuid, p_expected_hash text, p_password_valid boolean)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE
    account public.project_users%ROWTYPE;
BEGIN
    SELECT * INTO account FROM public.project_users WHERE id = p_id FOR UPDATE;
    IF NOT FOUND OR NOT account.is_active OR account.password_hash <> p_expected_hash
        OR account.lockout_until > now() THEN RETURN false; END IF;
    IF p_password_valid THEN
        UPDATE public.project_users SET failed_login_count = 0, lockout_until = NULL, last_login_at = now() WHERE id = p_id;
        INSERT INTO public.project_audit_log(id, entity_name, entity_id, action_name, performed_by_user_id)
        VALUES (gen_random_uuid(), 'ApplicationUser', p_id, 'SignedIn', p_id);
        RETURN true;
    END IF;
    UPDATE public.project_users SET
        failed_login_count = CASE WHEN account.lockout_until IS NOT NULL THEN 1 ELSE account.failed_login_count + 1 END,
        lockout_until = CASE WHEN account.lockout_until IS NULL AND account.failed_login_count >= 4 THEN now() + interval '15 minutes' ELSE NULL END
    WHERE id = p_id;
    INSERT INTO public.project_audit_log(id, entity_name, entity_id, action_name)
    VALUES (gen_random_uuid(), 'ApplicationUser', p_id,
            CASE WHEN account.lockout_until IS NULL AND account.failed_login_count >= 4 THEN 'AccountLocked' ELSE 'SignInFailed' END);
    RETURN false;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_invitation_complete(p_token_hash text, p_now timestamptz, p_display_name text, p_password_hash text, p_user_id uuid)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE
    invitation public.project_invitations%ROWTYPE;
BEGIN
    SELECT * INTO invitation FROM public.project_invitations WHERE token_hash = p_token_hash FOR UPDATE;
    IF NOT FOUND OR invitation.is_used OR invitation.is_revoked OR invitation.expires_at <= GREATEST(p_now, now()) THEN RETURN false; END IF;
    IF length(trim(p_display_name)) = 0 OR length(p_password_hash) = 0 THEN RETURN false; END IF;
    INSERT INTO public.project_users(id, business_id, display_name, email, password_hash, role_name)
    VALUES (p_user_id, invitation.business_id, trim(p_display_name), invitation.email, p_password_hash, invitation.role_name)
    ON CONFLICT DO NOTHING;
    IF NOT FOUND THEN RETURN false; END IF;
    UPDATE public.project_invitations SET is_used = true WHERE id = invitation.id;
    INSERT INTO public.project_audit_log(id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (p_user_id, 'UserInvitation', invitation.id, 'AccountCreated', p_user_id);
    RETURN true;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_account_create_first_admin(p_id uuid, p_email text, p_display_name text, p_password_hash text)
RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_advisory_xact_lock(698142031);
    IF EXISTS (SELECT 1 FROM public.project_users WHERE role_name = 'PlatformAdmin') THEN RETURN false; END IF;
    INSERT INTO public.project_users(id, email, display_name, password_hash, role_name)
    VALUES (p_id, p_email, p_display_name, p_password_hash, 'PlatformAdmin') ON CONFLICT DO NOTHING;
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.project_audit_log(id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (p_id, 'ApplicationUser', p_id, 'InitialAdministratorCreated', p_id);
    RETURN true;
END;
$$;
