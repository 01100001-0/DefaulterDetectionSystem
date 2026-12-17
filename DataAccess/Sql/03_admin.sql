CREATE TABLE IF NOT EXISTS public.businesses (
    id uuid PRIMARY KEY,
    application_id uuid UNIQUE REFERENCES public.business_applications(id),
    business_name text NOT NULL,
    registration_number text NOT NULL,
    email text NOT NULL,
    phone text NOT NULL,
    address text NOT NULL,
    city text NOT NULL,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS public.case_people (
    id uuid PRIMARY KEY,
    full_name text NOT NULL,
    encrypted_cnic text NOT NULL,
    cnic_lookup_hash text NOT NULL,
    phone_number text NOT NULL DEFAULT '',
    complete_address text NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ix_case_people_lookup ON public.case_people(cnic_lookup_hash);

CREATE TABLE IF NOT EXISTS public.defaulter_cases (
    id uuid PRIMARY KEY,
    business_id uuid NOT NULL REFERENCES public.businesses(id),
    submitted_by_user_id uuid NOT NULL REFERENCES public.project_users(id),
    person_id uuid NOT NULL REFERENCES public.case_people(id),
    product_name text NOT NULL,
    product_category text NOT NULL,
    invoice_reference text NOT NULL,
    purchase_date date NOT NULL,
    original_amount numeric(18,2) NOT NULL CHECK (original_amount >= 0),
    contact_attempts text NOT NULL,
    description text NOT NULL,
    status text NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending','Approved','Rejected')),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_case_invoice ON public.defaulter_cases(business_id, lower(trim(invoice_reference)));

-- Settlement of an approved debt (Active -> Partially paid -> Cleared). History is never deleted.
ALTER TABLE public.defaulter_cases ADD COLUMN IF NOT EXISTS settlement_status text NOT NULL DEFAULT 'Active';
ALTER TABLE public.defaulter_cases ADD COLUMN IF NOT EXISTS amount_paid numeric(18,2) NOT NULL DEFAULT 0;
ALTER TABLE public.defaulter_cases ADD COLUMN IF NOT EXISTS settlement_updated_at timestamptz;
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_cases_settlement') THEN
        ALTER TABLE public.defaulter_cases ADD CONSTRAINT ck_cases_settlement CHECK (
            settlement_status IN ('Active','PartiallyPaid','Cleared') AND amount_paid >= 0 AND amount_paid <= original_amount
            AND (settlement_status <> 'Active' OR amount_paid = 0)
            AND (settlement_status <> 'PartiallyPaid' OR (amount_paid > 0 AND amount_paid < original_amount))
            AND (settlement_status <> 'Cleared' OR amount_paid = original_amount));
    END IF;
END $$;
CREATE TABLE IF NOT EXISTS public.case_settlement_history (
    id uuid PRIMARY KEY,
    case_id uuid NOT NULL REFERENCES public.defaulter_cases(id),
    settlement_status text NOT NULL CHECK (settlement_status IN ('Active','PartiallyPaid','Cleared')),
    amount_paid numeric(18,2) NOT NULL CHECK (amount_paid >= 0),
    note text NOT NULL DEFAULT '',
    changed_by_user_id uuid NOT NULL REFERENCES public.project_users(id),
    changed_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_settlement_history_case ON public.case_settlement_history (case_id, changed_at DESC);
CREATE INDEX IF NOT EXISTS ix_settlement_history_user ON public.case_settlement_history (changed_by_user_id);

-- Optional phone, searchable through a keyed hash (like CNIC).
ALTER TABLE public.case_people ADD COLUMN IF NOT EXISTS phone_lookup_hash text;
CREATE INDEX IF NOT EXISTS ix_case_people_phone_lookup ON public.case_people (phone_lookup_hash) WHERE phone_lookup_hash IS NOT NULL;


CREATE TABLE IF NOT EXISTS public.project_evidence (
    id uuid PRIMARY KEY,
    application_id uuid REFERENCES public.business_applications(id),
    case_id uuid REFERENCES public.defaulter_cases(id),
    file_name text NOT NULL,
    content_type text NOT NULL CHECK (content_type IN ('application/pdf','image/jpeg','image/png')),
    file_bytes bytea NOT NULL CHECK (octet_length(file_bytes) BETWEEN 1 AND 2097152),
    uploaded_by_user_id uuid REFERENCES public.project_users(id),
    created_at timestamptz NOT NULL DEFAULT now(),
    CHECK ((application_id IS NULL) <> (case_id IS NULL))
);

CREATE TABLE IF NOT EXISTS public.business_application_reviews (
    id uuid PRIMARY KEY,
    application_id uuid NOT NULL REFERENCES public.business_applications(id),
    review_type text NOT NULL CHECK (review_type IN ('Business','Representative')),
    decision text NOT NULL CHECK (decision IN ('Approved','Rejected')),
    reason text NOT NULL DEFAULT '',
    reviewed_by_user_id uuid NOT NULL REFERENCES public.project_users(id),
    reviewed_at timestamptz NOT NULL DEFAULT now(),
    UNIQUE(application_id, review_type)
);

CREATE TABLE IF NOT EXISTS public.case_reviews (
    id uuid PRIMARY KEY,
    case_id uuid NOT NULL UNIQUE REFERENCES public.defaulter_cases(id),
    decision text NOT NULL CHECK (decision IN ('Approved','Rejected')),
    reason text NOT NULL DEFAULT '',
    reviewed_by_user_id uuid NOT NULL REFERENCES public.project_users(id),
    reviewed_at timestamptz NOT NULL DEFAULT now()
);

ALTER TABLE public.project_invitations ADD COLUMN IF NOT EXISTS display_name text NOT NULL DEFAULT '';
ALTER TABLE public.project_invitations ADD COLUMN IF NOT EXISTS created_at timestamptz NOT NULL DEFAULT now();

CREATE TABLE IF NOT EXISTS public.email_notifications (
    id uuid PRIMARY KEY,
    invitation_id uuid REFERENCES public.project_invitations(id),
    recipient_email text NOT NULL,
    subject text NOT NULL,
    delivery_status text NOT NULL DEFAULT 'Pending' CHECK (delivery_status IN ('Pending','Sent','Failed')),
    last_attempt_at timestamptz,
    failure_message text NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_audit_date ON public.project_audit_log(action_at DESC);
CREATE INDEX IF NOT EXISTS ix_cases_status_date ON public.defaulter_cases(status, created_at DESC);

CREATE OR REPLACE FUNCTION public.sp_require_admin(p_actor uuid)
RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM public.project_users WHERE id = p_actor AND is_active AND role_name = 'PlatformAdmin')
    THEN RAISE EXCEPTION 'Administrator access required' USING ERRCODE = '42501'; END IF;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_admin_overview()
RETURNS TABLE (business_pending integer, representative_pending integer, cases_pending integer, businesses integer, active_users integer)
LANGUAGE sql AS $$
    SELECT (SELECT count(*)::integer FROM public.business_applications WHERE business_review_status = 'Pending'),
        (SELECT count(*)::integer FROM public.business_applications WHERE business_review_status = 'Approved' AND representative_review_status = 'Pending'),
        (SELECT count(*)::integer FROM public.defaulter_cases WHERE status = 'Pending'),
        (SELECT count(*)::integer FROM public.businesses),
        (SELECT count(*)::integer FROM public.project_users WHERE is_active);
$$;

CREATE OR REPLACE VIEW public.admin_record_catalog AS
SELECT 'users'::text AS kind, u.id, u.display_name AS title, u.email AS subtitle, u.role_name AS reference,
    -- Can this person sign in right now, and if not, why?
    CASE WHEN NOT u.is_active THEN 'Inactive' WHEN b.is_active = false THEN 'Suspended' WHEN u.lockout_until > now() THEN 'Locked' ELSE 'Active' END AS status, u.created_at,
    jsonb_build_array(
        jsonb_build_object('label','Email','value',u.email),
        jsonb_build_object('label','Role','value',u.role_name),
        jsonb_build_object('label','Business','value',COALESCE(b.business_name,'Internal staff')),
        jsonb_build_object('label','Business ID','value',COALESCE(u.business_id::text,'')),
        jsonb_build_object('label','Locked until (UTC)','value',CASE WHEN u.lockout_until > now() THEN to_char(u.lockout_until AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI') ELSE 'Not locked' END),
        jsonb_build_object('label','Wrong passwords in a row','value',u.failed_login_count::text),
        jsonb_build_object('label','Last sign in (UTC)','value',COALESCE(to_char(u.last_login_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI'),'Never')),
        jsonb_build_object('label','Updated (UTC)','value',to_char(u.updated_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI'))
    ) AS fields
FROM public.project_users u LEFT JOIN public.businesses b ON b.id = u.business_id
UNION ALL
SELECT 'applications', a.id, a.business_name, a.city, a.registration_number,
    CASE WHEN a.business_review_status = 'Rejected' OR a.representative_review_status = 'Rejected' THEN 'Rejected'
         WHEN a.business_review_status = 'Approved' AND a.representative_review_status = 'Approved' THEN 'Approved'
         ELSE 'Pending' END, a.created_at,
    jsonb_build_array(
        jsonb_build_object('label','Business review','value',a.business_review_status),
        jsonb_build_object('label','Representative review','value',a.representative_review_status),
        jsonb_build_object('label','Registration number','value',a.registration_number),
        jsonb_build_object('label','Business email','value',a.business_email),
        jsonb_build_object('label','Business phone','value',a.business_phone),
        jsonb_build_object('label','Address','value',a.business_address),
        jsonb_build_object('label','City','value',a.city),
        jsonb_build_object('label','Representative','value',a.representative_name),
        jsonb_build_object('label','Representative email','value',a.representative_email),
        jsonb_build_object('label','Representative phone','value',a.representative_phone),
        jsonb_build_object('label','Representative CNIC','value','Protected at rest')
    ) || COALESCE((SELECT jsonb_agg(jsonb_build_object('label',r.review_type || ' decision / ' || u.display_name,'value',r.decision || ': ' || r.reason) ORDER BY r.reviewed_at)
        FROM public.business_application_reviews r JOIN public.project_users u ON u.id = r.reviewed_by_user_id WHERE r.application_id = a.id),'[]'::jsonb)
FROM public.business_applications a
UNION ALL
SELECT 'businesses', b.id, b.business_name, b.city, b.registration_number,
    CASE WHEN b.is_active THEN 'Active' ELSE 'Inactive' END, b.created_at,
    jsonb_build_array(
        jsonb_build_object('label','Registration number','value',b.registration_number),
        jsonb_build_object('label','Email','value',b.email),
        jsonb_build_object('label','Phone','value',b.phone),
        jsonb_build_object('label','Address','value',b.address),
        jsonb_build_object('label','City','value',b.city),
        jsonb_build_object('label','Application ID','value',COALESCE(b.application_id::text,''))
    )
FROM public.businesses b
UNION ALL
SELECT 'cases', c.id, p.full_name, b.business_name, c.invoice_reference, c.status, c.created_at,
    jsonb_build_array(
        jsonb_build_object('label','Reporting business','value',b.business_name),
        jsonb_build_object('label','Business ID','value',c.business_id::text),
        jsonb_build_object('label','Submitted by','value',u.display_name),
        jsonb_build_object('label','Person name','value',p.full_name),
        jsonb_build_object('label','CNIC','value','Protected at rest'),
        jsonb_build_object('label','Phone','value',p.phone_number),
        jsonb_build_object('label','Address','value',p.complete_address),
        jsonb_build_object('label','Product','value',c.product_name),
        jsonb_build_object('label','Category','value',c.product_category),
        jsonb_build_object('label','Invoice','value',c.invoice_reference),
        jsonb_build_object('label','Purchase date','value',c.purchase_date::text),
        jsonb_build_object('label','Original amount','value',c.original_amount::text),
        jsonb_build_object('label','Settlement','value',c.settlement_status || ' · paid ' || c.amount_paid::text),
        jsonb_build_object('label','Contact attempts','value',c.contact_attempts),
        jsonb_build_object('label','Description','value',c.description)
    ) || COALESCE((SELECT jsonb_agg(jsonb_build_object('label','Decision / ' || reviewer.display_name,'value',r.decision || ': ' || r.reason))
        FROM public.case_reviews r JOIN public.project_users reviewer ON reviewer.id = r.reviewed_by_user_id WHERE r.case_id = c.id),'[]'::jsonb)
FROM public.defaulter_cases c JOIN public.case_people p ON p.id = c.person_id
JOIN public.businesses b ON b.id = c.business_id JOIN public.project_users u ON u.id = c.submitted_by_user_id
UNION ALL
SELECT 'invitations', i.id, COALESCE(NULLIF(i.display_name,''),i.email), i.email, i.role_name,
    CASE WHEN i.is_used THEN 'Used' WHEN i.is_revoked THEN 'Revoked' WHEN i.expires_at <= now() THEN 'Expired' ELSE 'Pending' END, i.created_at,
    jsonb_build_array(
        jsonb_build_object('label','Email','value',i.email),
        jsonb_build_object('label','Role','value',i.role_name),
        jsonb_build_object('label','Business','value',COALESCE(b.business_name,i.business_id::text)),
        jsonb_build_object('label','Business ID','value',i.business_id::text),
        jsonb_build_object('label','Expires (UTC)','value',to_char(i.expires_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI'))
    )
FROM public.project_invitations i LEFT JOIN public.businesses b ON b.id = i.business_id
UNION ALL
SELECT 'emails', e.id, e.subject, e.recipient_email, COALESCE(e.invitation_id::text,''), e.delivery_status, e.created_at,
    jsonb_build_array(
        jsonb_build_object('label','Recipient','value',e.recipient_email),
        jsonb_build_object('label','Subject','value',e.subject),
        jsonb_build_object('label','Last attempt (UTC)','value',COALESCE(to_char(e.last_attempt_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI'),'Not attempted')),
        jsonb_build_object('label','Failure','value',e.failure_message),
        jsonb_build_object('label','Invitation ID','value',COALESCE(e.invitation_id::text,''))
    )
FROM public.email_notifications e
UNION ALL
SELECT 'audit', a.id, a.action_name, COALESCE(u.display_name,'Public / system'), a.entity_name, 'Recorded', a.action_at,
    jsonb_build_array(
        jsonb_build_object('label','Entity','value',a.entity_name),
        jsonb_build_object('label','Entity ID','value',a.entity_id::text),
        jsonb_build_object('label','Action','value',a.action_name),
        jsonb_build_object('label','Performed by','value',COALESCE(u.display_name,'Public / system')),
        jsonb_build_object('label','Details','value',a.details)
    )
FROM public.project_audit_log a LEFT JOIN public.project_users u ON u.id = a.performed_by_user_id;

CREATE OR REPLACE FUNCTION public.sp_admin_records(p_actor uuid, p_kind text, p_search text, p_status text, p_offset integer, p_limit integer)
RETURNS jsonb LANGUAGE plpgsql AS $$
DECLARE result jsonb;
BEGIN
    PERFORM public.sp_require_records_access(p_actor, p_kind);
    IF p_kind NOT IN ('staff','users','applications','businesses','cases','invitations','emails','audit') OR p_offset < 0 OR p_limit NOT BETWEEN 1 AND 100
    THEN RAISE EXCEPTION 'Invalid record query' USING ERRCODE = '22023'; END IF;
    -- Only the columns the list shows: building "fields" for every row made large lists slow.
    WITH filtered AS MATERIALIZED (
        SELECT c.id, c.title, c.subtitle, c.reference, c.status, c.created_at FROM public.admin_record_catalog c
        WHERE c.kind = CASE WHEN p_kind = 'staff' THEN 'users' ELSE p_kind END
          AND (p_kind <> 'staff' OR c.reference IN ('PlatformAdmin','BusinessVerifier','CaseVerifier','SupportAgent'))
          AND (p_status = '' OR c.status = p_status)
          AND (p_search = '' OR position(lower(p_search) IN lower(c.title || ' ' || c.subtitle || ' ' || c.reference || ' ' || c.id::text || ' ' || c.fields::text)) > 0)
    ), page_rows AS (
        SELECT * FROM filtered ORDER BY created_at DESC, id LIMIT p_limit OFFSET p_offset
    )
    SELECT jsonb_build_object('total',(SELECT count(*) FROM filtered), 'items',COALESCE((SELECT jsonb_agg(jsonb_build_object(
        'id',id,'title',title,'subtitle',subtitle,'reference',reference,'status',status,'createdAt',created_at) ORDER BY created_at DESC,id)
        FROM page_rows),'[]'::jsonb)) INTO result;
    RETURN result;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_account_find_email(p_email text)
RETURNS TABLE (id uuid, business_id uuid, display_name text, email text, password_hash text, role_name text, is_active boolean, updated_at timestamptz)
LANGUAGE sql AS $$
    SELECT u.id,u.business_id,u.display_name,u.email,u.password_hash,u.role_name,
        u.is_active AND (u.business_id IS NULL OR EXISTS (SELECT 1 FROM public.businesses b WHERE b.id = u.business_id AND b.is_active)),u.updated_at
    FROM public.project_users u WHERE lower(u.email) = lower(p_email);
$$;

CREATE OR REPLACE FUNCTION public.sp_account_find_id(p_id uuid)
RETURNS TABLE (id uuid, business_id uuid, display_name text, email text, password_hash text, role_name text, is_active boolean, updated_at timestamptz)
LANGUAGE sql AS $$
    SELECT u.id,u.business_id,u.display_name,u.email,u.password_hash,u.role_name,
        u.is_active AND (u.business_id IS NULL OR EXISTS (SELECT 1 FROM public.businesses b WHERE b.id = u.business_id AND b.is_active)),u.updated_at
    FROM public.project_users u WHERE u.id = p_id;
$$;

CREATE OR REPLACE FUNCTION public.sp_invitation_complete(p_token_hash text, p_now timestamptz, p_display_name text, p_password_hash text, p_user_id uuid)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE invitation public.project_invitations%ROWTYPE;
BEGIN
    SELECT * INTO invitation FROM public.project_invitations WHERE token_hash = p_token_hash FOR UPDATE;
    IF NOT FOUND OR invitation.is_used OR invitation.is_revoked OR invitation.expires_at <= GREATEST(p_now, now()) THEN RETURN false; END IF;
    PERFORM 1 FROM public.businesses WHERE id = invitation.business_id AND is_active FOR SHARE;
    IF NOT FOUND OR length(trim(p_display_name)) NOT BETWEEN 1 AND 100 OR length(p_password_hash) = 0 THEN RETURN false; END IF;
    INSERT INTO public.project_users(id,business_id,display_name,email,password_hash,role_name)
    VALUES(p_user_id,invitation.business_id,trim(p_display_name),invitation.email,p_password_hash,invitation.role_name) ON CONFLICT DO NOTHING;
    IF NOT FOUND THEN RETURN false; END IF;
    UPDATE public.project_invitations SET is_used = true WHERE id = invitation.id;
    INSERT INTO public.project_audit_log(id,entity_name,entity_id,action_name,performed_by_user_id)
    VALUES(p_user_id,'UserInvitation',invitation.id,'AccountCreated',p_user_id);
    RETURN true;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_admin_detail(p_actor uuid, p_kind text, p_id uuid)
RETURNS jsonb LANGUAGE plpgsql AS $$
DECLARE result jsonb;
BEGIN
    PERFORM public.sp_require_records_access(p_actor, p_kind);
    SELECT jsonb_build_object('id',c.id,'title',c.title,'subtitle',c.subtitle,'reference',c.reference,'status',c.status,'createdAt',c.created_at,'fields',c.fields ||
        COALESCE((SELECT jsonb_agg(jsonb_build_object('label','Evidence / ' || e.file_name,'value',e.id::text) ORDER BY e.created_at)
        FROM public.project_evidence e WHERE (p_kind = 'applications' AND e.application_id = p_id) OR (p_kind = 'cases' AND e.case_id = p_id)),'[]'::jsonb))
    INTO result FROM public.admin_record_catalog c
    WHERE c.id = p_id AND c.kind = CASE WHEN p_kind = 'staff' THEN 'users' ELSE p_kind END
      AND (p_kind <> 'staff' OR c.reference IN ('PlatformAdmin','BusinessVerifier','CaseVerifier','SupportAgent'));
    RETURN result;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_staff_create(p_actor uuid, p_id uuid, p_name text, p_email text, p_hash text, p_role text, p_audit uuid)
RETURNS uuid LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_advisory_xact_lock(698142031);
    PERFORM public.sp_require_admin(p_actor);
    IF p_role NOT IN ('PlatformAdmin','BusinessVerifier','CaseVerifier','SupportAgent')
       OR length(trim(p_name)) NOT BETWEEN 1 AND 100 OR length(p_email) NOT BETWEEN 3 AND 254 OR length(p_hash) = 0
    THEN RAISE EXCEPTION 'Invalid staff account' USING ERRCODE = '22023'; END IF;
    INSERT INTO public.project_users(id,display_name,email,password_hash,role_name)
    VALUES(p_id,trim(p_name),trim(p_email),p_hash,p_role) ON CONFLICT DO NOTHING;
    IF NOT FOUND THEN RETURN NULL; END IF;
    INSERT INTO public.project_audit_log(id,entity_name,entity_id,action_name,performed_by_user_id,details)
    VALUES(p_audit,'ApplicationUser',p_id,'StaffCreated',p_actor,p_role);
    RETURN p_id;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_account_set_active(p_actor uuid, p_target uuid, p_active boolean, p_audit uuid)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE; target public.project_users%ROWTYPE;
BEGIN
    PERFORM pg_advisory_xact_lock(698142031);
    SELECT * INTO actor FROM public.project_users WHERE id = p_actor FOR UPDATE;
    IF NOT FOUND OR NOT actor.is_active THEN RETURN false; END IF;
    SELECT * INTO target FROM public.project_users WHERE id = p_target FOR UPDATE;
    IF NOT FOUND OR target.is_active = p_active THEN RETURN false; END IF;
    IF actor.role_name NOT IN ('PlatformAdmin','BusinessPrimeAdmin') THEN RETURN false; END IF;
    IF actor.role_name = 'BusinessPrimeAdmin' AND (target.role_name <> 'BusinessEmployee' OR target.business_id IS DISTINCT FROM actor.business_id) THEN RETURN false; END IF;
    IF NOT p_active AND (p_actor = p_target OR (target.role_name = 'PlatformAdmin' AND
        (SELECT count(*) FROM public.project_users WHERE role_name = 'PlatformAdmin' AND is_active) <= 1)) THEN RETURN false; END IF;
    UPDATE public.project_users SET is_active = p_active, updated_at = clock_timestamp() WHERE id = p_target;
    INSERT INTO public.project_audit_log(id,entity_name,entity_id,action_name,performed_by_user_id)
    VALUES(p_audit,'ApplicationUser',p_target,CASE WHEN p_active THEN 'AccountActivated' ELSE 'AccountDeactivated' END,p_actor);
    RETURN true;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_business_users(p_business uuid)
RETURNS TABLE (id uuid, business_id uuid, display_name text, email text, password_hash text, role_name text, is_active boolean)
LANGUAGE sql AS $$
    SELECT u.id,u.business_id,u.display_name,u.email,''::text,u.role_name,u.is_active
    FROM public.project_users u WHERE u.business_id = p_business ORDER BY u.display_name;
$$;

CREATE OR REPLACE FUNCTION public.sp_admin_invitation_revoke(p_actor uuid, p_id uuid, p_audit uuid)
RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_advisory_xact_lock(698142031);
    PERFORM public.sp_require_admin(p_actor);
    UPDATE public.project_invitations SET is_revoked = true WHERE id = p_id AND NOT is_used AND NOT is_revoked AND expires_at > now();
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.project_audit_log(id,entity_name,entity_id,action_name,performed_by_user_id)
    VALUES(p_audit,'UserInvitation',p_id,'InvitationRevoked',p_actor);
    RETURN true;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_admin_evidence(p_actor uuid, p_id uuid)
RETURNS TABLE (file_name text, content_type text, file_bytes bytea) LANGUAGE plpgsql AS $$
BEGIN
    PERFORM public.sp_require_admin(p_actor);
    RETURN QUERY SELECT e.file_name,e.content_type,e.file_bytes FROM public.project_evidence e WHERE e.id = p_id;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_invitation_replace(p_actor uuid, p_id uuid, p_hash text, p_notification uuid, p_audit uuid)
RETURNS jsonb LANGUAGE plpgsql AS $$
DECLARE invitation public.project_invitations%ROWTYPE; expiry timestamptz := now() + interval '48 hours';
BEGIN
    PERFORM pg_advisory_xact_lock(698142031);
    IF NOT EXISTS (SELECT 1 FROM public.project_users WHERE id = p_actor AND is_active AND role_name IN ('PlatformAdmin','SupportAgent'))
    THEN RAISE EXCEPTION 'Invitation access required' USING ERRCODE = '42501'; END IF;
    IF p_hash !~ '^[A-F0-9]{64}$' THEN RAISE EXCEPTION 'Invalid invitation token hash' USING ERRCODE = '22023'; END IF;
    SELECT * INTO invitation FROM public.project_invitations WHERE id = p_id FOR UPDATE;
    IF NOT FOUND OR invitation.is_used OR invitation.is_revoked THEN RETURN NULL; END IF;
    PERFORM 1 FROM public.businesses WHERE id = invitation.business_id AND is_active FOR SHARE;
    IF NOT FOUND OR EXISTS (SELECT 1 FROM public.project_users WHERE lower(email) = lower(invitation.email)) THEN RETURN NULL; END IF;
    IF EXISTS (SELECT 1 FROM public.email_notifications WHERE invitation_id = p_id AND delivery_status = 'Pending' AND created_at > now() - interval '5 minutes')
    THEN RETURN NULL; END IF;
    UPDATE public.email_notifications SET delivery_status = 'Failed', last_attempt_at = now(), failure_message = 'Delivery confirmation timed out; a newer invitation replaced this attempt.'
    WHERE invitation_id = p_id AND delivery_status = 'Pending';
    UPDATE public.project_invitations SET token_hash = p_hash, expires_at = expiry WHERE id = p_id;
    INSERT INTO public.email_notifications(id,invitation_id,recipient_email,subject)
    VALUES(p_notification,p_id,invitation.email,'Replacement account invitation');
    INSERT INTO public.project_audit_log(id,entity_name,entity_id,action_name,performed_by_user_id)
    VALUES(p_audit,'UserInvitation',p_id,'InvitationReplaced',p_actor);
    RETURN jsonb_build_object('notificationId',p_notification,'email',invitation.email,'displayName',invitation.display_name,'expiryDate',expiry);
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_invitation_record_delivery(p_notification uuid, p_sent boolean)
RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    UPDATE public.email_notifications SET delivery_status = CASE WHEN p_sent THEN 'Sent' ELSE 'Failed' END,
        last_attempt_at = now(), failure_message = CASE WHEN p_sent THEN '' ELSE 'Delivery failed. Check mail configuration before resending.' END
    WHERE id = p_notification AND delivery_status = 'Pending';
END;
$$;
