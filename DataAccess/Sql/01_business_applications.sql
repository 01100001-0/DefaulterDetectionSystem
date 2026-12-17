CREATE TABLE IF NOT EXISTS public.business_applications (
    id uuid PRIMARY KEY,
    business_name text NOT NULL,
    registration_number text NOT NULL,
    business_email text NOT NULL,
    business_phone text NOT NULL,
    business_address text NOT NULL,
    city text NOT NULL,
    representative_name text NOT NULL,
    representative_cnic_encrypted text NOT NULL,
    representative_cnic_lookup_hash text NOT NULL,
    representative_email text NOT NULL,
    representative_phone text NOT NULL,
    business_review_status text NOT NULL DEFAULT 'Pending' CHECK (business_review_status IN ('Pending', 'Approved', 'Rejected')),
    representative_review_status text NOT NULL DEFAULT 'Pending' CHECK (representative_review_status IN ('Pending', 'Approved', 'Rejected')),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS public.project_audit_log (
    id uuid PRIMARY KEY,
    entity_name text NOT NULL,
    entity_id uuid NOT NULL,
    action_name text NOT NULL,
    performed_by_user_id uuid NULL,
    action_at timestamptz NOT NULL DEFAULT now(),
    details text NOT NULL DEFAULT ''
);

-- Submission and review functions live in 04_workflow.sql.
