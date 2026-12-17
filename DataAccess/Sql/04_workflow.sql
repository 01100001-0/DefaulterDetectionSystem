-- Run after business_applications.sql, accounts.sql and admin.sql.
-- Workflow functions: application submission, verifier reviews, business creation,
-- invitations, cases and CNIC search. Safe to re-run.

-- Superseded by sp_businessapplication_submit (adds proof documents in the same transaction).
DROP FUNCTION IF EXISTS public.sp_businessapplication_add(uuid, uuid, text, text, text, text, text, text, text, text, text, text, text);

CREATE OR REPLACE FUNCTION public.sp_businessapplication_submit(
    p_id uuid, p_business_name text, p_registration_number text, p_business_email text, p_business_phone text,
    p_business_address text, p_city text, p_representative_name text, p_cnic_encrypted text, p_cnic_lookup_hash text,
    p_representative_email text, p_representative_phone text,
    p_file_names text[], p_content_types text[], p_files bytea[]
) RETURNS uuid LANGUAGE plpgsql AS $$
BEGIN
    IF coalesce(array_length(p_files, 1), 0) NOT BETWEEN 1 AND 3
       OR array_length(p_files, 1) <> array_length(p_file_names, 1)
       OR array_length(p_files, 1) <> array_length(p_content_types, 1) THEN
        RAISE EXCEPTION 'Between one and three documents are required.' USING ERRCODE = '22023';
    END IF;
    -- NULL means this registration number is already registered or waiting for review (a rejected one may apply again).
    PERFORM pg_advisory_xact_lock(hashtext('registration:' || lower(trim(p_registration_number))));
    IF EXISTS (SELECT 1 FROM public.businesses b WHERE lower(trim(b.registration_number)) = lower(trim(p_registration_number)))
       OR EXISTS (SELECT 1 FROM public.business_applications a WHERE lower(trim(a.registration_number)) = lower(trim(p_registration_number))
                  AND a.business_review_status <> 'Rejected' AND a.representative_review_status <> 'Rejected') THEN
        RETURN NULL;
    END IF;
    INSERT INTO public.business_applications (
        id, business_name, registration_number, business_email, business_phone, business_address, city,
        representative_name, representative_cnic_encrypted, representative_cnic_lookup_hash, representative_email, representative_phone)
    VALUES (p_id, p_business_name, p_registration_number, p_business_email, p_business_phone, p_business_address, p_city,
        p_representative_name, p_cnic_encrypted, p_cnic_lookup_hash, p_representative_email, p_representative_phone);
    INSERT INTO public.project_evidence (id, application_id, file_name, content_type, file_bytes)
    SELECT gen_random_uuid(), p_id, f.name, f.type, f.bytes
    FROM unnest(p_file_names, p_content_types, p_files) AS f(name, type, bytes);
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, details)
    VALUES (gen_random_uuid(), 'BusinessApplication', p_id, 'Submitted', array_length(p_files, 1) || ' document(s)');
    RETURN p_id;
END;
$$;

-- ---------------------------------------------------------------------------
-- Shared helpers
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.sp_require_role(p_actor uuid, p_roles text[])
RETURNS public.project_users LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    SELECT * INTO actor FROM public.project_users WHERE id = p_actor AND is_active AND role_name = ANY(p_roles);
    IF NOT FOUND THEN RAISE EXCEPTION 'Access denied' USING ERRCODE = '42501'; END IF;
    RETURN actor;
END;
$$;

-- Representative verifiers start only after the business stage is approved.
-- One BusinessVerifier reviews the whole application (business and representative together).
DROP FUNCTION IF EXISTS public.sp_can_see_application(public.project_users, uuid);
DROP FUNCTION IF EXISTS public.sp_application_review_queue(uuid, text);
DROP FUNCTION IF EXISTS public.sp_application_review(uuid, uuid, text, text, text, text);

-- ---------------------------------------------------------------------------
-- Business application review (one BusinessVerifier decision covers business and representative)
-- ---------------------------------------------------------------------------
DROP FUNCTION IF EXISTS public.sp_businessapplication_queue();
DROP FUNCTION IF EXISTS public.sp_application_review_queue(uuid);

-- One page, oldest first: {"total": n, "items": [...]}.
CREATE OR REPLACE FUNCTION public.sp_application_review_queue(p_actor uuid, p_offset integer, p_limit integer)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
BEGIN
    PERFORM public.sp_require_role(p_actor, ARRAY['BusinessVerifier','PlatformAdmin']);
    IF p_offset < 0 OR p_limit NOT BETWEEN 1 AND 100 THEN RAISE EXCEPTION 'Invalid page' USING ERRCODE = '22023'; END IF;
    RETURN jsonb_build_object(
        'total', (SELECT count(*) FROM public.business_applications WHERE representative_review_status = 'Pending' AND business_review_status <> 'Rejected'),
        'items', coalesce((SELECT jsonb_agg(to_jsonb(x) ORDER BY x."createdAt", x.id) FROM (
            SELECT a.id, a.business_name AS "businessName", a.registration_number AS "registrationNumber", a.city,
                   a.business_review_status AS "businessStatus", a.representative_review_status AS "representativeStatus", a.created_at AS "createdAt"
            FROM public.business_applications a
            WHERE a.representative_review_status = 'Pending' AND a.business_review_status <> 'Rejected'
            ORDER BY a.created_at, a.id LIMIT p_limit OFFSET p_offset) x), '[]'::jsonb));
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_application_detail(p_actor uuid, p_id uuid)
RETURNS jsonb LANGUAGE plpgsql AS $$
BEGIN
    PERFORM public.sp_require_role(p_actor, ARRAY['BusinessVerifier','PlatformAdmin']);
    RETURN (SELECT jsonb_build_object(
        'id', a.id, 'businessName', a.business_name, 'registrationNumber', a.registration_number,
        'businessEmail', a.business_email, 'businessPhone', a.business_phone, 'businessAddress', a.business_address, 'city', a.city,
        'representativeName', a.representative_name, 'encryptedRepresentativeCnic', a.representative_cnic_encrypted,
        'representativeEmail', a.representative_email, 'representativePhone', a.representative_phone,
        'businessReviewStatus', a.business_review_status, 'representativeReviewStatus', a.representative_review_status,
        'createdDate', a.created_at,
        'documents', coalesce((SELECT jsonb_agg(jsonb_build_object('id', e.id, 'fileName', e.file_name, 'size', octet_length(e.file_bytes)) ORDER BY e.created_at)
                               FROM public.project_evidence e WHERE e.application_id = a.id), '[]'::jsonb),
        'reviews', coalesce((SELECT jsonb_agg(jsonb_build_object('reviewType', r.review_type, 'decision', r.decision, 'reason', r.reason,
                                  'reviewedBy', u.display_name, 'reviewedDate', r.reviewed_at) ORDER BY r.reviewed_at)
                             FROM public.business_application_reviews r JOIN public.project_users u ON u.id = r.reviewed_by_user_id
                             WHERE r.application_id = a.id), '[]'::jsonb))
        FROM public.business_applications a WHERE a.id = p_id);
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_application_document(p_actor uuid, p_id uuid)
RETURNS TABLE (file_name text, content_type text, file_bytes bytea) LANGUAGE plpgsql AS $$
BEGIN
    PERFORM public.sp_require_role(p_actor, ARRAY['BusinessVerifier','PlatformAdmin']);
    RETURN QUERY SELECT e.file_name, e.content_type, e.file_bytes FROM public.project_evidence e WHERE e.id = p_id AND e.application_id IS NOT NULL;
END;
$$;

-- Records one review stage atomically. When the representative stage is approved it also creates the
-- business, the BusinessPrimeAdmin invitation (only the token hash is stored) and a Pending email row.
-- Returns {"reviewed": false} when the application is no longer in the required state.
-- One decision covers the business and its representative. Approval, in the same transaction, creates the
-- business, the BusinessPrimeAdmin invitation (only the token hash is stored) and a Pending email row.
-- Returns {"reviewed": false} when the application is no longer waiting for a decision.
CREATE OR REPLACE FUNCTION public.sp_application_review(p_actor uuid, p_id uuid, p_decision text, p_reason text, p_token_hash text)
RETURNS jsonb LANGUAGE plpgsql AS $$
DECLARE app public.business_applications%ROWTYPE; business_id uuid; invitation_id uuid; notification_id uuid;
        expiry timestamptz := now() + interval '48 hours';
BEGIN
    PERFORM public.sp_require_role(p_actor, ARRAY['BusinessVerifier']);
    IF p_decision NOT IN ('Approved','Rejected') OR (p_decision = 'Rejected' AND length(trim(p_reason)) = 0) THEN
        RAISE EXCEPTION 'Invalid decision' USING ERRCODE = '22023';
    END IF;
    SELECT * INTO app FROM public.business_applications WHERE id = p_id FOR UPDATE;
    IF NOT FOUND OR app.representative_review_status <> 'Pending' OR app.business_review_status = 'Rejected' THEN
        RETURN jsonb_build_object('reviewed', false);
    END IF;

    -- Both parts are recorded so history and reports keep their shape.
    INSERT INTO public.business_application_reviews (id, application_id, review_type, decision, reason, reviewed_by_user_id)
    SELECT gen_random_uuid(), p_id, t.review_type, p_decision, trim(p_reason), p_actor
    FROM (VALUES ('Business'), ('Representative')) AS t(review_type)
    ON CONFLICT (application_id, review_type) DO NOTHING;
    UPDATE public.business_applications SET business_review_status = p_decision, representative_review_status = p_decision, updated_at = now() WHERE id = p_id;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id, details)
    VALUES (gen_random_uuid(), 'BusinessApplication', p_id, 'Application' || p_decision, p_actor, trim(p_reason));

    IF p_decision <> 'Approved' THEN RETURN jsonb_build_object('reviewed', true); END IF;

    IF p_token_hash !~ '^[A-F0-9]{64}$' THEN RAISE EXCEPTION 'Invalid invitation token hash' USING ERRCODE = '22023'; END IF;
    business_id := gen_random_uuid(); invitation_id := gen_random_uuid(); notification_id := gen_random_uuid();
    INSERT INTO public.businesses (id, application_id, business_name, registration_number, email, phone, address, city)
    VALUES (business_id, app.id, app.business_name, app.registration_number, app.business_email, app.business_phone, app.business_address, app.city);
    INSERT INTO public.project_invitations (id, business_id, email, display_name, role_name, token_hash, expires_at)
    VALUES (invitation_id, business_id, app.representative_email, app.representative_name, 'BusinessPrimeAdmin', p_token_hash, expiry);
    INSERT INTO public.email_notifications (id, invitation_id, recipient_email, subject)
    VALUES (notification_id, invitation_id, app.representative_email, 'Business account invitation');
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'Business', business_id, 'BusinessCreated', p_actor),
           (gen_random_uuid(), 'UserInvitation', invitation_id, 'InvitationCreated', p_actor);
    RETURN jsonb_build_object('reviewed', true, 'invitation', jsonb_build_object(
        'notificationId', notification_id, 'email', app.representative_email, 'displayName', app.representative_name, 'expiryDate', expiry));
END;
$$;

-- ---------------------------------------------------------------------------
-- Platform admin dashboard
-- ---------------------------------------------------------------------------
DROP FUNCTION IF EXISTS public.sp_admin_overview();

-- One round trip for every number on the admin dashboard.
CREATE OR REPLACE FUNCTION public.sp_admin_dashboard(p_actor uuid)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
BEGIN
    PERFORM public.sp_require_admin(p_actor);
    RETURN jsonb_build_object(
        'pendingApplicationReviews',    (SELECT count(*) FROM public.business_applications WHERE representative_review_status = 'Pending' AND business_review_status <> 'Rejected'),
        'staleApplications',            (SELECT count(*) FROM public.business_applications
                                         WHERE representative_review_status = 'Pending' AND business_review_status <> 'Rejected'
                                           AND created_at < now() - interval '72 hours'),
        'rejectedApplications',         (SELECT count(*) FROM public.business_applications WHERE 'Rejected' IN (business_review_status, representative_review_status)),
        'pendingCaseReviews',           (SELECT count(*) FROM public.defaulter_cases WHERE status = 'Pending'),
        'approvedCases',                (SELECT count(*) FROM public.defaulter_cases WHERE status = 'Approved'),
        'rejectedCases',                (SELECT count(*) FROM public.defaulter_cases WHERE status = 'Rejected'),
        'approvedApplications',         (SELECT count(*) FROM public.business_applications WHERE business_review_status = 'Approved' AND representative_review_status = 'Approved'),
        'approvedBusinesses',           (SELECT count(*) FROM public.businesses WHERE is_active),
        'activeUsers',                  (SELECT count(*) FROM public.project_users WHERE is_active),
        'openInvitations',              (SELECT count(*) FROM public.project_invitations WHERE NOT is_used AND NOT is_revoked AND expires_at > now()),
        'expiredInvitations',           (SELECT count(*) FROM public.project_invitations WHERE NOT is_used AND NOT is_revoked AND expires_at <= now()),
        'failedEmails',                 (SELECT count(*) FROM public.email_notifications WHERE delivery_status = 'Failed'),
        'staffByRole', (SELECT jsonb_agg(jsonb_build_object('role', r.role, 'active',
                            (SELECT count(*) FROM public.project_users u WHERE u.role_name = r.role AND u.is_active)) ORDER BY r.ord)
                        FROM unnest(ARRAY['PlatformAdmin','BusinessVerifier','CaseVerifier','SupportAgent']) WITH ORDINALITY AS r(role, ord)));
END;
$$;

-- ---------------------------------------------------------------------------
-- Business team: BusinessPrimeAdmin invites and manages BusinessEmployees
-- ---------------------------------------------------------------------------
-- The prime admin's own business, or any business for a PlatformAdmin.
CREATE OR REPLACE FUNCTION public.sp_require_team_access(p_actor uuid, p_business uuid)
RETURNS public.project_users LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_role(p_actor, ARRAY['BusinessPrimeAdmin','PlatformAdmin']);
    IF actor.role_name = 'BusinessPrimeAdmin' AND actor.business_id IS DISTINCT FROM p_business THEN
        RAISE EXCEPTION 'Access denied' USING ERRCODE = '42501';
    END IF;
    RETURN actor;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_team(p_actor uuid, p_business uuid)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
BEGIN
    PERFORM public.sp_require_team_access(p_actor, p_business);
    RETURN (SELECT jsonb_build_object(
        'businessId', b.id, 'businessName', b.business_name, 'isActive', b.is_active,
        'members', coalesce((SELECT jsonb_agg(jsonb_build_object('userId', u.id, 'businessId', u.business_id, 'displayName', u.display_name,
                        'email', u.email, 'roleName', u.role_name, 'isActive', u.is_active) ORDER BY u.role_name, u.display_name)
                    FROM public.project_users u WHERE u.business_id = b.id), '[]'::jsonb),
        'invitations', coalesce((SELECT jsonb_agg(jsonb_build_object('id', i.id, 'email', i.email, 'displayName', i.display_name,
                        'status', CASE WHEN i.is_used THEN 'Used' WHEN i.is_revoked THEN 'Revoked' WHEN i.expires_at <= now() THEN 'Expired' ELSE 'Pending' END,
                        'expiryDate', i.expires_at, 'createdDate', i.created_at,
                        'deliveryStatus', (SELECT n.delivery_status FROM public.email_notifications n WHERE n.invitation_id = i.id ORDER BY n.created_at DESC LIMIT 1))
                        ORDER BY i.created_at DESC)
                    FROM public.project_invitations i WHERE i.business_id = b.id AND i.role_name = 'BusinessEmployee'), '[]'::jsonb))
        FROM public.businesses b WHERE b.id = p_business);
END;
$$;

-- Returns {"result": "created"|"member"|"pending", "invitation": {...}} ; only the token hash is stored.
CREATE OR REPLACE FUNCTION public.sp_employee_invite(p_actor uuid, p_email text, p_display_name text, p_token_hash text)
RETURNS jsonb LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE; invitation_id uuid := gen_random_uuid(); notification_id uuid := gen_random_uuid();
        expiry timestamptz := now() + interval '48 hours'; v_email text := lower(trim(p_email));
BEGIN
    actor := public.sp_require_role(p_actor, ARRAY['BusinessPrimeAdmin']);
    PERFORM 1 FROM public.businesses WHERE id = actor.business_id AND is_active FOR SHARE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Business is not active' USING ERRCODE = '42501'; END IF;
    IF length(v_email) NOT BETWEEN 3 AND 254 OR length(trim(p_display_name)) NOT BETWEEN 1 AND 100 OR p_token_hash !~ '^[A-F0-9]{64}$' THEN
        RAISE EXCEPTION 'Invalid invitation' USING ERRCODE = '22023';
    END IF;
    -- Serialise invitations per email so two clicks cannot create two live links.
    PERFORM pg_advisory_xact_lock(hashtext('invite:' || v_email));
    IF EXISTS (SELECT 1 FROM public.project_users WHERE lower(project_users.email) = v_email) THEN
        RETURN jsonb_build_object('result', 'member');
    END IF;
    IF EXISTS (SELECT 1 FROM public.project_invitations i WHERE lower(i.email) = v_email AND NOT i.is_used AND NOT i.is_revoked AND i.expires_at > now()) THEN
        RETURN jsonb_build_object('result', 'pending');
    END IF;
    INSERT INTO public.project_invitations (id, business_id, email, display_name, role_name, token_hash, expires_at)
    VALUES (invitation_id, actor.business_id, v_email, trim(p_display_name), 'BusinessEmployee', p_token_hash, expiry);
    INSERT INTO public.email_notifications (id, invitation_id, recipient_email, subject)
    VALUES (notification_id, invitation_id, v_email, 'Employee account invitation');
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'UserInvitation', invitation_id, 'EmployeeInvited', p_actor);
    RETURN jsonb_build_object('result', 'created', 'invitation', jsonb_build_object(
        'notificationId', notification_id, 'email', v_email, 'displayName', trim(p_display_name), 'expiryDate', expiry));
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_employee_invitation_revoke(p_actor uuid, p_id uuid)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_role(p_actor, ARRAY['BusinessPrimeAdmin']);
    UPDATE public.project_invitations SET is_revoked = true
    WHERE id = p_id AND business_id = actor.business_id AND role_name = 'BusinessEmployee'
      AND NOT is_used AND NOT is_revoked AND expires_at > now();
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'UserInvitation', p_id, 'InvitationRevoked', p_actor);
    RETURN true;
END;
$$;

-- Superseded by sp_team (which checks the caller).
DROP FUNCTION IF EXISTS public.sp_business_users(uuid);

-- ---------------------------------------------------------------------------
-- Defaulter cases: submit, list, edit while pending, CaseVerifier review, CNIC search
-- One case_people row per case, so one business's edits never change another's case.
-- ---------------------------------------------------------------------------
-- Signatures changed (phone hash, settlement columns).
DROP FUNCTION IF EXISTS public.sp_case_submit(uuid, uuid, text, text, text, text, text, text, text, text, date, numeric, text, text, text[], text[], bytea[]);
DROP FUNCTION IF EXISTS public.sp_case_update_pending(uuid, uuid, text, text, text, text, text, text, text, text, date, numeric, text, text);
DROP FUNCTION IF EXISTS public.sp_case_update_pending(uuid, uuid, text, text, text, text, text, text, text, text, text, date, numeric, text, text);
DROP FUNCTION IF EXISTS public.sp_case_update_pending(uuid, uuid, text, text, text, text, text, text, text, text, text, date, numeric, text, text, uuid[], text[], text[], bytea[]);
DROP FUNCTION IF EXISTS public.sp_case_review(uuid, uuid, text, text);
DROP FUNCTION IF EXISTS public.sp_case_invoices(uuid, uuid);
DROP FUNCTION IF EXISTS public.sp_case_list(uuid, text);
DROP FUNCTION IF EXISTS public.sp_cnic_search(uuid, text);

CREATE OR REPLACE FUNCTION public.sp_require_business_user(p_actor uuid)
RETURNS public.project_users LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_role(p_actor, ARRAY['BusinessPrimeAdmin','BusinessEmployee']);
    PERFORM 1 FROM public.businesses WHERE id = actor.business_id AND is_active;
    IF NOT FOUND THEN RAISE EXCEPTION 'Business is not active' USING ERRCODE = '42501'; END IF;
    RETURN actor;
END;
$$;

-- Who may open a case: users of the reporting business, CaseVerifier, PlatformAdmin.
CREATE OR REPLACE FUNCTION public.sp_require_case_access(p_actor uuid, p_case uuid)
RETURNS public.project_users LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_role(p_actor, ARRAY['BusinessPrimeAdmin','BusinessEmployee','CaseVerifier','PlatformAdmin']);
    IF actor.role_name IN ('BusinessPrimeAdmin','BusinessEmployee')
       AND NOT EXISTS (SELECT 1 FROM public.defaulter_cases c WHERE c.id = p_case AND c.business_id = actor.business_id) THEN
        RAISE EXCEPTION 'Access denied' USING ERRCODE = '42501';
    END IF;
    RETURN actor;
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_case_submit(
    p_actor uuid, p_case uuid, p_full_name text, p_encrypted_cnic text, p_cnic_hash text, p_phone text, p_address text, p_phone_hash text,
    p_product_name text, p_product_category text, p_invoice text, p_purchase_date date, p_amount numeric,
    p_contact_attempts text, p_description text, p_file_names text[], p_content_types text[], p_files bytea[]
) RETURNS uuid LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE; v_person uuid := gen_random_uuid();
BEGIN
    actor := public.sp_require_business_user(p_actor);
    IF coalesce(array_length(p_files, 1), 0) > 3 THEN RAISE EXCEPTION 'Too many files' USING ERRCODE = '22023'; END IF;
    INSERT INTO public.case_people (id, full_name, encrypted_cnic, cnic_lookup_hash, phone_number, complete_address, phone_lookup_hash)
    VALUES (v_person, p_full_name, p_encrypted_cnic, p_cnic_hash, coalesce(p_phone, ''), coalesce(p_address, ''), p_phone_hash);
    INSERT INTO public.defaulter_cases (id, business_id, submitted_by_user_id, person_id, product_name, product_category,
        invoice_reference, purchase_date, original_amount, contact_attempts, description)
    VALUES (p_case, actor.business_id, p_actor, v_person, p_product_name, p_product_category,
        p_invoice, p_purchase_date, p_amount, p_contact_attempts, p_description);
    INSERT INTO public.project_evidence (id, case_id, file_name, content_type, file_bytes, uploaded_by_user_id)
    SELECT gen_random_uuid(), p_case, f.name, f.type, f.bytes, p_actor
    FROM unnest(coalesce(p_file_names, '{}'), coalesce(p_content_types, '{}'), coalesce(p_files, '{}')) AS f(name, type, bytes);
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'DefaulterCase', p_case, 'CaseSubmitted', p_actor);
    RETURN p_case;
END;
$$;

-- Is this invoice reference already used by the actor's business (ignoring the case being edited)?
CREATE OR REPLACE FUNCTION public.sp_case_invoice_exists(p_actor uuid, p_exclude uuid, p_invoice text)
RETURNS boolean LANGUAGE plpgsql STABLE AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_business_user(p_actor);
    RETURN EXISTS (SELECT 1 FROM public.defaulter_cases c WHERE c.business_id = actor.business_id
                   AND lower(trim(c.invoice_reference)) = lower(trim(p_invoice)) AND c.id IS DISTINCT FROM p_exclude);
END;
$$;

-- Columns shared by the business case list and the CaseVerifier queue (names match the C# model).
CREATE OR REPLACE VIEW public.case_summary AS
SELECT c.id AS "caseId", c.business_id AS "businessId", c.submitted_by_user_id AS "submittedByUserId", u.display_name AS "submittedBy",
       b.business_name AS "businessName", p.full_name AS "personName", c.product_name AS "productName", c.invoice_reference AS "invoiceReference",
       c.original_amount AS "originalAmount", c.status, c.created_at AS "createdDate", c.settlement_status AS "settlementStatus", c.amount_paid AS "amountPaid"
FROM public.defaulter_cases c
JOIN public.case_people p ON p.id = c.person_id
JOIN public.businesses b ON b.id = c.business_id
JOIN public.project_users u ON u.id = c.submitted_by_user_id;

-- One page: {"total": n, "items": [...]}. 'business' = the actor's business, newest first; 'review' = every pending case, oldest first.
CREATE OR REPLACE FUNCTION public.sp_case_list(p_actor uuid, p_scope text, p_status text, p_offset integer, p_limit integer)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
DECLARE actor public.project_users%ROWTYPE; v_total bigint; v_items jsonb;
BEGIN
    IF p_offset < 0 OR p_limit NOT BETWEEN 1 AND 100 OR p_status NOT IN ('','Pending','Approved','Rejected') THEN
        RAISE EXCEPTION 'Invalid page' USING ERRCODE = '22023';
    END IF;
    IF p_scope = 'business' THEN
        actor := public.sp_require_business_user(p_actor);
        SELECT count(*) INTO v_total FROM public.defaulter_cases c WHERE c.business_id = actor.business_id AND (p_status = '' OR c.status = p_status);
        SELECT jsonb_agg(to_jsonb(x) ORDER BY x."createdDate" DESC, x."caseId") INTO v_items FROM (
            SELECT * FROM public.case_summary s WHERE s."businessId" = actor.business_id AND (p_status = '' OR s.status = p_status)
            ORDER BY s."createdDate" DESC, s."caseId" LIMIT p_limit OFFSET p_offset) x;
    ELSIF p_scope = 'review' THEN
        PERFORM public.sp_require_role(p_actor, ARRAY['CaseVerifier','PlatformAdmin']);
        SELECT count(*) INTO v_total FROM public.defaulter_cases c WHERE c.status = 'Pending';
        SELECT jsonb_agg(to_jsonb(x) ORDER BY x."createdDate", x."caseId") INTO v_items FROM (
            SELECT * FROM public.case_summary s WHERE s.status = 'Pending'
            ORDER BY s."createdDate", s."caseId" LIMIT p_limit OFFSET p_offset) x;
    ELSE RAISE EXCEPTION 'Unknown scope' USING ERRCODE = '22023'; END IF;
    RETURN jsonb_build_object('total', v_total, 'items', coalesce(v_items, '[]'::jsonb));
END;
$$;

-- Dashboard numbers, counted by the database instead of loading every case.
CREATE OR REPLACE FUNCTION public.sp_business_case_stats(p_actor uuid)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_business_user(p_actor);
    RETURN (
        WITH grouped AS (  -- one pass over the table; everything else adds up these few rows
            SELECT c.status, date_trunc('month', c.created_at AT TIME ZONE 'UTC') AS month, count(*) AS n
            FROM public.defaulter_cases c WHERE c.business_id = actor.business_id GROUP BY 1, 2)
        SELECT jsonb_build_object(
            'pending',  coalesce(sum(n) FILTER (WHERE status = 'Pending'), 0),
            'approved', coalesce(sum(n) FILTER (WHERE status = 'Approved'), 0),
            'rejected', coalesce(sum(n) FILTER (WHERE status = 'Rejected'), 0),
            'months', coalesce((SELECT jsonb_agg(jsonb_build_object('year', extract(year FROM m.month)::integer, 'month', extract(month FROM m.month)::integer, 'count', m.n))
                FROM (SELECT month, sum(n) AS n FROM grouped WHERE month > now() - interval '7 months' GROUP BY month) m), '[]'::jsonb))
        FROM grouped);
END;
$$;

-- A row's version: pages send it back so nobody saves or approves something that changed after they opened it.
CREATE OR REPLACE FUNCTION public.sp_version(p_updated timestamptz)
RETURNS bigint LANGUAGE sql IMMUTABLE AS $$ SELECT (extract(epoch FROM p_updated) * 1000000)::bigint $$;

CREATE OR REPLACE FUNCTION public.sp_case_detail(p_actor uuid, p_case uuid)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
BEGIN
    PERFORM public.sp_require_case_access(p_actor, p_case);
    RETURN (SELECT jsonb_build_object(
        'id', c.id, 'businessId', c.business_id, 'businessName', b.business_name,
        'submittedByUserId', c.submitted_by_user_id, 'submittedBy', u.display_name,
        'fullName', p.full_name, 'encryptedCnic', p.encrypted_cnic, 'phoneNumber', p.phone_number, 'completeAddress', p.complete_address,
        'productName', c.product_name, 'productCategory', c.product_category, 'invoiceReference', c.invoice_reference,
        'purchaseDate', c.purchase_date, 'originalAmount', c.original_amount, 'contactAttempts', c.contact_attempts,
        'description', c.description, 'status', c.status, 'createdDate', c.created_at, 'version', public.sp_version(c.updated_at),
        'settlementStatus', c.settlement_status, 'amountPaid', c.amount_paid, 'settlementUpdatedDate', c.settlement_updated_at,
        'settlementHistory', coalesce((SELECT jsonb_agg(jsonb_build_object('status', h.settlement_status, 'amountPaid', h.amount_paid, 'note', h.note,
                                  'changedBy', hu.display_name, 'changedDate', h.changed_at) ORDER BY h.changed_at DESC)
                              FROM public.case_settlement_history h JOIN public.project_users hu ON hu.id = h.changed_by_user_id
                              WHERE h.case_id = c.id), '[]'::jsonb),
        'evidence', coalesce((SELECT jsonb_agg(jsonb_build_object('id', e.id, 'fileName', e.file_name, 'size', octet_length(e.file_bytes)) ORDER BY e.created_at)
                              FROM public.project_evidence e WHERE e.case_id = c.id), '[]'::jsonb),
        'review', (SELECT jsonb_build_object('reviewType', 'Case', 'decision', r.decision, 'reason', r.reason, 'reviewedBy', ru.display_name, 'reviewedDate', r.reviewed_at)
                   FROM public.case_reviews r JOIN public.project_users ru ON ru.id = r.reviewed_by_user_id WHERE r.case_id = c.id))
        FROM public.defaulter_cases c
        JOIN public.case_people p ON p.id = c.person_id
        JOIN public.businesses b ON b.id = c.business_id
        JOIN public.project_users u ON u.id = c.submitted_by_user_id
        WHERE c.id = p_case);
END;
$$;

CREATE OR REPLACE FUNCTION public.sp_case_evidence(p_actor uuid, p_id uuid)
RETURNS TABLE (file_name text, content_type text, file_bytes bytea) LANGUAGE plpgsql AS $$
DECLARE v_case uuid;
BEGIN
    SELECT e.case_id INTO v_case FROM public.project_evidence e WHERE e.id = p_id AND e.case_id IS NOT NULL;
    IF v_case IS NULL THEN RETURN; END IF;
    PERFORM public.sp_require_case_access(p_actor, v_case);
    RETURN QUERY SELECT e.file_name, e.content_type, e.file_bytes FROM public.project_evidence e WHERE e.id = p_id;
END;
$$;

-- Pending only; the prime admin may edit any case of the business, an employee only their own.
-- Returns false when the case changed after the caller opened it (p_version; NULL skips that check).
CREATE OR REPLACE FUNCTION public.sp_case_update_pending(
    p_actor uuid, p_case uuid, p_full_name text, p_encrypted_cnic text, p_cnic_hash text, p_phone text, p_address text, p_phone_hash text,
    p_product_name text, p_product_category text, p_invoice text, p_purchase_date date, p_amount numeric,
    p_contact_attempts text, p_description text,
    p_remove_evidence uuid[], p_file_names text[], p_content_types text[], p_files bytea[], p_version bigint
) RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE; v_row public.defaulter_cases%ROWTYPE;
BEGIN
    actor := public.sp_require_business_user(p_actor);
    SELECT * INTO v_row FROM public.defaulter_cases WHERE id = p_case FOR UPDATE;
    IF NOT FOUND OR v_row.business_id <> actor.business_id OR v_row.status <> 'Pending'
       OR (p_version IS NOT NULL AND public.sp_version(v_row.updated_at) <> p_version)
       OR (actor.role_name = 'BusinessEmployee' AND v_row.submitted_by_user_id <> p_actor) THEN
        RETURN false;
    END IF;
    UPDATE public.case_people SET full_name = p_full_name, encrypted_cnic = p_encrypted_cnic, cnic_lookup_hash = p_cnic_hash,
        phone_number = coalesce(p_phone, ''), complete_address = coalesce(p_address, ''), phone_lookup_hash = p_phone_hash WHERE id = v_row.person_id;
    UPDATE public.defaulter_cases SET product_name = p_product_name, product_category = p_product_category, invoice_reference = p_invoice,
        purchase_date = p_purchase_date, original_amount = p_amount, contact_attempts = p_contact_attempts,
        description = p_description, updated_at = clock_timestamp() WHERE id = p_case;
    DELETE FROM public.project_evidence WHERE case_id = p_case AND id = ANY(coalesce(p_remove_evidence, '{}'));
    INSERT INTO public.project_evidence (id, case_id, file_name, content_type, file_bytes, uploaded_by_user_id)
    SELECT gen_random_uuid(), p_case, f.name, f.type, f.bytes, p_actor
    FROM unnest(coalesce(p_file_names, '{}'), coalesce(p_content_types, '{}'), coalesce(p_files, '{}')) AS f(name, type, bytes);
    IF (SELECT count(*) FROM public.project_evidence WHERE case_id = p_case) > 3 THEN
        RAISE EXCEPTION 'A case can have at most three evidence files' USING ERRCODE = '22023';
    END IF;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id, details)
    VALUES (gen_random_uuid(), 'DefaulterCase', p_case, 'CaseEdited', p_actor,
            coalesce(array_length(p_remove_evidence, 1), 0) || ' file(s) removed, ' || coalesce(array_length(p_files, 1), 0) || ' added');
    RETURN true;
END;
$$;

-- Returns false when the case is no longer pending, or was edited after the verifier opened it (p_version).
CREATE OR REPLACE FUNCTION public.sp_case_review(p_actor uuid, p_case uuid, p_decision text, p_reason text, p_version bigint)
RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    PERFORM public.sp_require_role(p_actor, ARRAY['CaseVerifier']);
    IF p_decision NOT IN ('Approved','Rejected') OR (p_decision = 'Rejected' AND length(trim(p_reason)) = 0) THEN
        RAISE EXCEPTION 'Invalid decision' USING ERRCODE = '22023';
    END IF;
    UPDATE public.defaulter_cases SET status = p_decision, updated_at = clock_timestamp()
    WHERE id = p_case AND status = 'Pending' AND (p_version IS NULL OR public.sp_version(updated_at) = p_version);
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.case_reviews (id, case_id, decision, reason, reviewed_by_user_id)
    VALUES (gen_random_uuid(), p_case, p_decision, trim(p_reason), p_actor);
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id, details)
    VALUES (gen_random_uuid(), 'DefaulterCase', p_case, 'Case' || p_decision, p_actor, trim(p_reason));
    RETURN true;
END;
$$;

-- Approved cases only, from every business. Each search is audited (who searched, never the CNIC).
-- Approved cases only, from every business, with settlement status. Each search is audited (who searched, never the CNIC).
CREATE OR REPLACE FUNCTION public.sp_cnic_search(p_actor uuid, p_cnic_hash text)
RETURNS TABLE (id uuid, business_id uuid, person_name text, reporting_business text, submitted_by text, product_name text,
               invoice_reference text, purchase_date date, original_amount numeric, status text, evidence_count integer,
               settlement_status text, amount_paid numeric)
LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_business_user(p_actor);
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'Business', actor.business_id, 'CnicSearched', p_actor);
    RETURN QUERY
    SELECT c.id, c.business_id, p.full_name, b.business_name, u.display_name, c.product_name, c.invoice_reference,
           c.purchase_date, c.original_amount, c.status,
           (SELECT count(*)::integer FROM public.project_evidence e WHERE e.case_id = c.id),
           c.settlement_status, c.amount_paid
    FROM public.case_people p
    JOIN public.defaulter_cases c ON c.person_id = p.id
    JOIN public.businesses b ON b.id = c.business_id
    JOIN public.project_users u ON u.id = c.submitted_by_user_id
    WHERE p.cnic_lookup_hash = p_cnic_hash AND c.status = 'Approved'
    ORDER BY c.purchase_date DESC;
END;
$$;

-- ---------------------------------------------------------------------------
-- Account self-service
-- ---------------------------------------------------------------------------
-- Succeeds only if the stored hash is still the one the app verified (no lost updates).
-- Changing updated_at invalidates every other signed-in session of this account.
CREATE OR REPLACE FUNCTION public.sp_account_change_password(p_id uuid, p_expected_hash text, p_new_hash text)
RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    IF length(p_new_hash) = 0 THEN RAISE EXCEPTION 'Invalid password hash' USING ERRCODE = '22023'; END IF;
    UPDATE public.project_users SET password_hash = p_new_hash, updated_at = clock_timestamp()
    WHERE id = p_id AND is_active AND password_hash = p_expected_hash;
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'ApplicationUser', p_id, 'PasswordChanged', p_id);
    RETURN true;
END;
$$;

-- ---------------------------------------------------------------------------
-- Role scopes for records, staff and business administration
-- ---------------------------------------------------------------------------
-- PlatformAdmin sees every record category; SupportAgent sees accounts, invitations and email status only.
CREATE OR REPLACE FUNCTION public.sp_require_records_access(p_actor uuid, p_kind text)
RETURNS void LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_role(p_actor, ARRAY['PlatformAdmin','SupportAgent']);
    IF actor.role_name = 'SupportAgent' AND p_kind NOT IN ('users','invitations','emails') THEN
        RAISE EXCEPTION 'Access denied' USING ERRCODE = '42501';
    END IF;
END;
$$;

-- Admin sets a new password for another internal staff account (never their own, never a business user).
-- Clears any lockout and signs the staff member out everywhere.
CREATE OR REPLACE FUNCTION public.sp_staff_reset_password(p_actor uuid, p_target uuid, p_hash text)
RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    PERFORM public.sp_require_admin(p_actor);
    IF p_target = p_actor OR length(coalesce(p_hash, '')) = 0 THEN RETURN false; END IF;
    UPDATE public.project_users SET password_hash = p_hash, failed_login_count = 0, lockout_until = NULL, updated_at = clock_timestamp()
    WHERE id = p_target AND role_name IN ('PlatformAdmin','BusinessVerifier','CaseVerifier','SupportAgent');
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'ApplicationUser', p_target, 'PasswordReset', p_actor);
    RETURN true;
END;
$$;

-- Suspending a business signs out all its users and blocks sign-in, invitations, cases and search.
CREATE OR REPLACE FUNCTION public.sp_business_set_active(p_actor uuid, p_business uuid, p_active boolean)
RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    PERFORM public.sp_require_admin(p_actor);
    UPDATE public.businesses SET is_active = p_active, updated_at = now() WHERE id = p_business AND is_active <> p_active;
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'Business', p_business, CASE WHEN p_active THEN 'BusinessReactivated' ELSE 'BusinessSuspended' END, p_actor);
    RETURN true;
END;
$$;

-- ---------------------------------------------------------------------------
-- Role dashboards
-- ---------------------------------------------------------------------------
-- Verifier dashboard: their queue and their own decisions.
CREATE OR REPLACE FUNCTION public.sp_reviewer_summary(p_actor uuid)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
DECLARE actor public.project_users%ROWTYPE; v_stage text;
BEGIN
    actor := public.sp_require_role(p_actor, ARRAY['BusinessVerifier','CaseVerifier']);
    IF actor.role_name = 'CaseVerifier' THEN
        RETURN jsonb_build_object(
            'pending', (SELECT count(*) FROM public.defaulter_cases WHERE status = 'Pending'),
            'oldestPending', (SELECT min(created_at) FROM public.defaulter_cases WHERE status = 'Pending'),
            'approved', (SELECT count(*) FROM public.case_reviews WHERE reviewed_by_user_id = p_actor AND decision = 'Approved'),
            'rejected', (SELECT count(*) FROM public.case_reviews WHERE reviewed_by_user_id = p_actor AND decision = 'Rejected'),
            'lastSevenDays', (SELECT count(*) FROM public.case_reviews WHERE reviewed_by_user_id = p_actor AND reviewed_at > now() - interval '7 days'),
            'recent', coalesce((SELECT jsonb_agg(to_jsonb(x) ORDER BY x."reviewedDate" DESC) FROM (
                SELECT r.case_id AS id, p.full_name AS title, r.decision, r.reviewed_at AS "reviewedDate"
                FROM public.case_reviews r JOIN public.defaulter_cases c ON c.id = r.case_id JOIN public.case_people p ON p.id = c.person_id
                WHERE r.reviewed_by_user_id = p_actor ORDER BY r.reviewed_at DESC LIMIT 5) x), '[]'::jsonb));
    END IF;
    v_stage := 'Business';  -- each application decision is counted once
    RETURN jsonb_build_object(
        'pending', (SELECT count(*) FROM public.business_applications a WHERE a.representative_review_status = 'Pending' AND a.business_review_status <> 'Rejected'),
        'oldestPending', (SELECT min(a.created_at) FROM public.business_applications a WHERE a.representative_review_status = 'Pending' AND a.business_review_status <> 'Rejected'),
        'approved', (SELECT count(*) FROM public.business_application_reviews WHERE reviewed_by_user_id = p_actor AND review_type = v_stage AND decision = 'Approved'),
        'rejected', (SELECT count(*) FROM public.business_application_reviews WHERE reviewed_by_user_id = p_actor AND review_type = v_stage AND decision = 'Rejected'),
        'lastSevenDays', (SELECT count(*) FROM public.business_application_reviews WHERE reviewed_by_user_id = p_actor AND review_type = v_stage AND reviewed_at > now() - interval '7 days'),
        'recent', coalesce((SELECT jsonb_agg(to_jsonb(x) ORDER BY x."reviewedDate" DESC) FROM (
            SELECT r.application_id AS id, a.business_name AS title, r.decision, r.reviewed_at AS "reviewedDate"
            FROM public.business_application_reviews r JOIN public.business_applications a ON a.id = r.application_id
            WHERE r.reviewed_by_user_id = p_actor AND r.review_type = v_stage ORDER BY r.reviewed_at DESC LIMIT 5) x), '[]'::jsonb));
END;
$$;

-- Support dashboard: invitation and email health, and accounts that may need help.
CREATE OR REPLACE FUNCTION public.sp_support_summary(p_actor uuid)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
BEGIN
    PERFORM public.sp_require_role(p_actor, ARRAY['SupportAgent','PlatformAdmin']);
    RETURN jsonb_build_object(
        'pendingInvitations', (SELECT count(*) FROM public.project_invitations WHERE NOT is_used AND NOT is_revoked AND expires_at > now()),
        'expiredInvitations', (SELECT count(*) FROM public.project_invitations WHERE NOT is_used AND NOT is_revoked AND expires_at <= now()),
        'usedInvitations',    (SELECT count(*) FROM public.project_invitations WHERE is_used),
        'revokedInvitations', (SELECT count(*) FROM public.project_invitations WHERE is_revoked AND NOT is_used),
        'sentEmails',    (SELECT count(*) FROM public.email_notifications WHERE delivery_status = 'Sent'),
        'failedEmails',  (SELECT count(*) FROM public.email_notifications WHERE delivery_status = 'Failed'),
        'pendingEmails', (SELECT count(*) FROM public.email_notifications WHERE delivery_status = 'Pending'),
        'lockedAccounts',   (SELECT count(*) FROM public.project_users WHERE lockout_until > now()),
        'inactiveAccounts', (SELECT count(*) FROM public.project_users WHERE NOT is_active));
END;
$$;

-- ---------------------------------------------------------------------------
-- Business profile (business users see their own business; the prime admin edits contact details)
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.sp_business_profile(p_actor uuid)
RETURNS jsonb LANGUAGE plpgsql STABLE AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_business_user(p_actor);
    RETURN (SELECT jsonb_build_object('id', b.id, 'businessName', b.business_name, 'registrationNumber', b.registration_number,
        'email', b.email, 'phone', b.phone, 'address', b.address, 'city', b.city, 'createdDate', b.created_at,
        'activeMembers', (SELECT count(*) FROM public.project_users u WHERE u.business_id = b.id AND u.is_active),
        'totalCases', (SELECT count(*) FROM public.defaulter_cases c WHERE c.business_id = b.id))
        FROM public.businesses b WHERE b.id = actor.business_id);
END;
$$;

-- Name and registration number were verified by staff, so only contact details can change.
CREATE OR REPLACE FUNCTION public.sp_business_update_profile(p_actor uuid, p_email text, p_phone text, p_address text, p_city text)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_business_user(p_actor);
    IF actor.role_name <> 'BusinessPrimeAdmin' THEN RAISE EXCEPTION 'Access denied' USING ERRCODE = '42501'; END IF;
    IF length(trim(p_email)) NOT BETWEEN 3 AND 254 OR length(trim(p_phone)) NOT BETWEEN 1 AND 40
       OR length(trim(p_address)) NOT BETWEEN 1 AND 300 OR length(trim(p_city)) NOT BETWEEN 1 AND 100 THEN
        RAISE EXCEPTION 'Invalid profile' USING ERRCODE = '22023';
    END IF;
    UPDATE public.businesses SET email = trim(p_email), phone = trim(p_phone), address = trim(p_address), city = trim(p_city), updated_at = now()
    WHERE id = actor.business_id;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'Business', actor.business_id, 'ProfileUpdated', p_actor);
    RETURN true;
END;
$$;

-- ---------------------------------------------------------------------------
-- Settlement (reporting business) and public lookup (anyone)
-- ---------------------------------------------------------------------------
-- The reporting business records payment on an APPROVED case: prime admin for any case, an employee for their own.
-- Cleared always means fully paid; Partially paid needs an amount between 0 and the original amount.
DROP FUNCTION IF EXISTS public.sp_case_settlement_update(uuid, uuid, text, numeric, text);
-- Payment update. The status follows from the amount: 0 = Active, between = PartiallyPaid, all = Cleared.
-- Returns false when nothing changed, the case is not the caller's, or somebody changed it after p_version was read.
CREATE OR REPLACE FUNCTION public.sp_case_settlement_update(p_actor uuid, p_case uuid, p_amount_paid numeric, p_mark_cleared boolean, p_note text, p_version bigint)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE; v_row public.defaulter_cases%ROWTYPE; v_paid numeric; v_status text;
BEGIN
    actor := public.sp_require_business_user(p_actor);
    SELECT * INTO v_row FROM public.defaulter_cases WHERE id = p_case FOR UPDATE;
    IF NOT FOUND OR v_row.business_id <> actor.business_id OR v_row.status <> 'Approved'
       OR (actor.role_name = 'BusinessEmployee' AND v_row.submitted_by_user_id <> p_actor)
       OR (p_version IS NOT NULL AND public.sp_version(v_row.updated_at) <> p_version) THEN
        RETURN false;
    END IF;
    v_paid := CASE WHEN p_mark_cleared THEN v_row.original_amount ELSE p_amount_paid END;
    IF v_paid IS NULL OR v_paid < 0 OR v_paid > v_row.original_amount OR round(v_paid, 2) <> v_paid OR length(coalesce(p_note, '')) > 500 THEN
        RAISE EXCEPTION 'Invalid payment' USING ERRCODE = '22023';
    END IF;
    v_status := CASE WHEN v_paid = 0 THEN 'Active' WHEN v_paid = v_row.original_amount THEN 'Cleared' ELSE 'PartiallyPaid' END;
    IF v_row.settlement_status = v_status AND v_row.amount_paid = v_paid THEN RETURN false; END IF;
    UPDATE public.defaulter_cases SET settlement_status = v_status, amount_paid = v_paid, settlement_updated_at = now(), updated_at = clock_timestamp() WHERE id = p_case;
    INSERT INTO public.case_settlement_history (id, case_id, settlement_status, amount_paid, note, changed_by_user_id)
    VALUES (gen_random_uuid(), p_case, v_status, v_paid, trim(coalesce(p_note, '')), p_actor);
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id, details)
    VALUES (gen_random_uuid(), 'DefaulterCase', p_case, 'Settlement' || v_status, p_actor, v_row.amount_paid::text || ' -> ' || v_paid::text);
    RETURN true;
END;
$$;

-- Public lookup by CNIC or phone hash: approved cases only, no business, invoice, evidence or contact details.
-- The page masks the name. Each lookup is audited without the searched value.
CREATE OR REPLACE FUNCTION public.sp_public_lookup(p_kind text, p_hash text)
RETURNS TABLE (person_name text, product_category text, purchase_date date, original_amount numeric, amount_paid numeric,
               settlement_status text, business_city text, reported_at timestamptz, settlement_updated_at timestamptz)
LANGUAGE plpgsql AS $$
BEGIN
    IF p_kind NOT IN ('cnic','phone') OR p_hash !~ '^[A-F0-9]{64}$' THEN RAISE EXCEPTION 'Invalid lookup' USING ERRCODE = '22023'; END IF;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, details)
    VALUES (gen_random_uuid(), 'PublicLookup', gen_random_uuid(), 'PublicLookup', p_kind);
    RETURN QUERY
    SELECT p.full_name, c.product_category, c.purchase_date, c.original_amount, c.amount_paid, c.settlement_status, b.city,
           coalesce((SELECT r.reviewed_at FROM public.case_reviews r WHERE r.case_id = c.id), c.created_at), c.settlement_updated_at
    FROM public.case_people p
    JOIN public.defaulter_cases c ON c.person_id = p.id
    JOIN public.businesses b ON b.id = c.business_id
    WHERE c.status = 'Approved'
      AND ((p_kind = 'cnic' AND p.cnic_lookup_hash = p_hash) OR (p_kind = 'phone' AND p.phone_lookup_hash = p_hash))
    ORDER BY c.purchase_date DESC;
END;
$$;

-- Setup helpers: phone hashes are keyed, so the app computes them for rows saved before phone search existed.
CREATE OR REPLACE FUNCTION public.sp_people_missing_phone_hash()
RETURNS TABLE (id uuid, phone_number text) LANGUAGE sql STABLE AS $$
    SELECT p.id, p.phone_number FROM public.case_people p WHERE p.phone_lookup_hash IS NULL AND p.phone_number <> '';
$$;

CREATE OR REPLACE FUNCTION public.sp_person_set_phone_hash(p_id uuid, p_hash text)
RETURNS void LANGUAGE sql AS $$
    UPDATE public.case_people SET phone_lookup_hash = p_hash WHERE id = p_id AND phone_lookup_hash IS NULL;
$$;

-- ---------------------------------------------------------------------------
-- Self-service password reset (any active account)
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.password_resets (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES public.project_users(id),
    token_hash text NOT NULL UNIQUE,
    expires_at timestamptz NOT NULL,
    is_used boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_password_resets_user ON public.password_resets (user_id, created_at DESC);
ALTER TABLE public.email_notifications ADD COLUMN IF NOT EXISTS password_reset_id uuid REFERENCES public.password_resets(id);
CREATE INDEX IF NOT EXISTS ix_emails_password_reset ON public.email_notifications (password_reset_id) WHERE password_reset_id IS NOT NULL;

-- Returns the email to send, or NULL (unknown/inactive email, or a link was sent under 2 minutes ago).
-- The page shows the same message either way, so nobody can test which emails have accounts.
CREATE OR REPLACE FUNCTION public.sp_password_reset_request(p_email text, p_token_hash text)
RETURNS jsonb LANGUAGE plpgsql AS $$
DECLARE v_user public.project_users%ROWTYPE; v_reset uuid := gen_random_uuid(); v_notification uuid := gen_random_uuid();
        v_expiry timestamptz := now() + interval '1 hour';
BEGIN
    IF p_token_hash !~ '^[A-F0-9]{64}$' THEN RAISE EXCEPTION 'Invalid token hash' USING ERRCODE = '22023'; END IF;
    SELECT u.* INTO v_user FROM public.project_users u WHERE lower(u.email) = lower(trim(p_email)) AND u.is_active
       AND (u.business_id IS NULL OR EXISTS (SELECT 1 FROM public.businesses b WHERE b.id = u.business_id AND b.is_active))
    FOR UPDATE;
    IF NOT FOUND THEN RETURN NULL; END IF;
    IF EXISTS (SELECT 1 FROM public.password_resets r WHERE r.user_id = v_user.id AND NOT r.is_used AND r.created_at > now() - interval '2 minutes') THEN
        RETURN NULL;
    END IF;
    UPDATE public.password_resets SET is_used = true WHERE user_id = v_user.id AND NOT is_used;   -- older links stop working
    INSERT INTO public.password_resets (id, user_id, token_hash, expires_at) VALUES (v_reset, v_user.id, p_token_hash, v_expiry);
    INSERT INTO public.email_notifications (id, recipient_email, subject, password_reset_id)
    VALUES (v_notification, v_user.email, 'Password reset', v_reset);
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'ApplicationUser', v_user.id, 'PasswordResetRequested', v_user.id);
    RETURN jsonb_build_object('notificationId', v_notification, 'email', v_user.email, 'displayName', v_user.display_name, 'expiryDate', v_expiry);
END;
$$;

-- Single use, 1 hour. Clears lockout and changes the account version, so every existing session ends.
CREATE OR REPLACE FUNCTION public.sp_password_reset_complete(p_token_hash text, p_new_hash text)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE v_reset public.password_resets%ROWTYPE;
BEGIN
    IF length(coalesce(p_new_hash, '')) = 0 THEN RETURN false; END IF;
    SELECT * INTO v_reset FROM public.password_resets WHERE token_hash = p_token_hash FOR UPDATE;
    IF NOT FOUND OR v_reset.is_used OR v_reset.expires_at <= now() THEN RETURN false; END IF;
    UPDATE public.project_users u SET password_hash = p_new_hash, failed_login_count = 0, lockout_until = NULL, updated_at = clock_timestamp()
    WHERE u.id = v_reset.user_id AND u.is_active
      AND (u.business_id IS NULL OR EXISTS (SELECT 1 FROM public.businesses b WHERE b.id = u.business_id AND b.is_active));
    IF NOT FOUND THEN RETURN false; END IF;
    UPDATE public.password_resets SET is_used = true WHERE id = v_reset.id;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'ApplicationUser', v_reset.user_id, 'PasswordResetCompleted', v_reset.user_id);
    RETURN true;
END;
$$;

-- ---------------------------------------------------------------------------
-- Unlock an account locked by failed sign-ins (PlatformAdmin or SupportAgent)
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.sp_account_unlock(p_actor uuid, p_target uuid)
RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    PERFORM public.sp_require_role(p_actor, ARRAY['PlatformAdmin','SupportAgent']);
    UPDATE public.project_users SET failed_login_count = 0, lockout_until = NULL WHERE id = p_target AND lockout_until > now();
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'ApplicationUser', p_target, 'AccountUnlocked', p_actor);
    RETURN true;
END;
$$;

-- Lock sign-in for 24 hours, for example when somebody reports a stolen account. Signs the person out everywhere.
-- Nobody locks themselves, and a SupportAgent cannot lock an administrator.
CREATE OR REPLACE FUNCTION public.sp_account_lock(p_actor uuid, p_target uuid)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE;
BEGIN
    actor := public.sp_require_role(p_actor, ARRAY['PlatformAdmin','SupportAgent']);
    IF p_actor = p_target THEN RETURN false; END IF;
    IF actor.role_name = 'SupportAgent' AND EXISTS (SELECT 1 FROM public.project_users WHERE id = p_target AND role_name = 'PlatformAdmin') THEN
        RAISE EXCEPTION 'Access denied' USING ERRCODE = '42501';
    END IF;
    UPDATE public.project_users SET lockout_until = now() + interval '24 hours', updated_at = clock_timestamp()
    WHERE id = p_target AND is_active AND (lockout_until IS NULL OR lockout_until <= now());
    IF NOT FOUND THEN RETURN false; END IF;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id)
    VALUES (gen_random_uuid(), 'ApplicationUser', p_target, 'AccountLockedByStaff', p_actor);
    RETURN true;
END;
$$;

-- Contact details and story of an APPROVED case. Identity, product, invoice and amount stay locked (a verifier approved exactly those).
-- Returns false when nothing changed, the case is not the caller's, or it changed after p_version was read.
CREATE OR REPLACE FUNCTION public.sp_case_update_details(p_actor uuid, p_case uuid, p_phone text, p_phone_hash text, p_address text,
                                                         p_contact_attempts text, p_description text, p_version bigint)
RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE actor public.project_users%ROWTYPE; v_row public.defaulter_cases%ROWTYPE; v_person public.case_people%ROWTYPE; v_changed text[] := '{}';
BEGIN
    actor := public.sp_require_business_user(p_actor);
    SELECT * INTO v_row FROM public.defaulter_cases WHERE id = p_case FOR UPDATE;
    IF NOT FOUND OR v_row.business_id <> actor.business_id OR v_row.status <> 'Approved'
       OR (actor.role_name = 'BusinessEmployee' AND v_row.submitted_by_user_id <> p_actor)
       OR (p_version IS NOT NULL AND public.sp_version(v_row.updated_at) <> p_version) THEN
        RETURN false;
    END IF;
    IF length(trim(coalesce(p_contact_attempts, ''))) NOT BETWEEN 1 AND 500 OR length(trim(coalesce(p_description, ''))) NOT BETWEEN 1 AND 2000
       OR length(coalesce(p_phone, '')) > 40 OR length(coalesce(p_address, '')) > 300 THEN
        RAISE EXCEPTION 'Invalid details' USING ERRCODE = '22023';
    END IF;
    SELECT * INTO v_person FROM public.case_people WHERE id = v_row.person_id FOR UPDATE;
    IF v_person.phone_number IS DISTINCT FROM coalesce(p_phone, '') THEN v_changed := array_append(v_changed, 'phone'); END IF;
    IF v_person.complete_address IS DISTINCT FROM coalesce(p_address, '') THEN v_changed := array_append(v_changed, 'address'); END IF;
    IF v_row.contact_attempts IS DISTINCT FROM trim(p_contact_attempts) THEN v_changed := array_append(v_changed, 'contact attempts'); END IF;
    IF v_row.description IS DISTINCT FROM trim(p_description) THEN v_changed := array_append(v_changed, 'description'); END IF;
    IF cardinality(v_changed) = 0 THEN RETURN false; END IF;
    UPDATE public.case_people SET phone_number = coalesce(p_phone, ''), phone_lookup_hash = p_phone_hash, complete_address = coalesce(p_address, '') WHERE id = v_row.person_id;
    UPDATE public.defaulter_cases SET contact_attempts = trim(p_contact_attempts), description = trim(p_description), updated_at = clock_timestamp() WHERE id = p_case;
    INSERT INTO public.project_audit_log (id, entity_name, entity_id, action_name, performed_by_user_id, details)
    VALUES (gen_random_uuid(), 'DefaulterCase', p_case, 'CaseDetailsUpdated', p_actor, array_to_string(v_changed, ', '));
    RETURN true;
END;
$$;
