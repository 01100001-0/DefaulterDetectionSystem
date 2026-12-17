-- Run last. Indexes for every foreign key and hot filter, plus the relationships that
-- earlier scripts left without constraints. Idempotent: safe to re-run.

-- Foreign keys missing in earlier scripts (added only if absent).
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_project_users_business') THEN
        ALTER TABLE public.project_users ADD CONSTRAINT fk_project_users_business
            FOREIGN KEY (business_id) REFERENCES public.businesses(id);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_project_invitations_business') THEN
        ALTER TABLE public.project_invitations ADD CONSTRAINT fk_project_invitations_business
            FOREIGN KEY (business_id) REFERENCES public.businesses(id);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_audit_performed_by') THEN
        ALTER TABLE public.project_audit_log ADD CONSTRAINT fk_audit_performed_by
            FOREIGN KEY (performed_by_user_id) REFERENCES public.project_users(id);
    END IF;
END $$;

-- Every foreign-key column gets an index (constraints do not create one).
CREATE INDEX IF NOT EXISTS ix_users_business            ON public.project_users (business_id) WHERE business_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_invitations_business      ON public.project_invitations (business_id);
CREATE INDEX IF NOT EXISTS ix_app_reviews_reviewer      ON public.business_application_reviews (reviewed_by_user_id);
CREATE INDEX IF NOT EXISTS ix_case_reviews_reviewer     ON public.case_reviews (reviewed_by_user_id);
CREATE INDEX IF NOT EXISTS ix_cases_person              ON public.defaulter_cases (person_id);
CREATE INDEX IF NOT EXISTS ix_cases_submitted_by        ON public.defaulter_cases (submitted_by_user_id);
CREATE INDEX IF NOT EXISTS ix_emails_invitation         ON public.email_notifications (invitation_id);
CREATE INDEX IF NOT EXISTS ix_evidence_application      ON public.project_evidence (application_id) WHERE application_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_evidence_case             ON public.project_evidence (case_id) WHERE case_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_evidence_uploaded_by      ON public.project_evidence (uploaded_by_user_id) WHERE uploaded_by_user_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_audit_performed_by        ON public.project_audit_log (performed_by_user_id) WHERE performed_by_user_id IS NOT NULL;

-- Query-pattern indexes.
CREATE INDEX IF NOT EXISTS ix_audit_entity              ON public.project_audit_log (entity_name, entity_id);
CREATE INDEX IF NOT EXISTS ix_applications_review_state ON public.business_applications (business_review_status, representative_review_status, created_at);
CREATE INDEX IF NOT EXISTS ix_emails_status             ON public.email_notifications (delivery_status, created_at DESC);

-- RepresentativeVerifier was merged into BusinessVerifier: one verifier reviews the whole application.
UPDATE public.project_users SET role_name = 'BusinessVerifier', updated_at = clock_timestamp() WHERE role_name = 'RepresentativeVerifier';
ALTER TABLE public.project_users DROP CONSTRAINT IF EXISTS project_users_role_name_check;
ALTER TABLE public.project_users ADD CONSTRAINT project_users_role_name_check
    CHECK (role_name IN ('PlatformAdmin','BusinessVerifier','CaseVerifier','SupportAgent','BusinessPrimeAdmin','BusinessEmployee'));
