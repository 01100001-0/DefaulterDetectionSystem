# Defaulter Detection and Verification System: workflow, features and status

This document describes how the system works, what each role can do, how the code is organised and what could come next. Setup steps are in the [README](../README.md).

## Purpose

The system lets a verified business:

1. Apply for a business account and be verified by platform staff.
2. Invite its employees.
3. Report customers who did not pay for goods bought on credit or in instalments.
4. Have each report approved or rejected by a case verifier.
5. Search approved reports by CNIC before giving credit.
6. Record payments as the customer pays.

Anyone can also check a CNIC or phone number on a public page that shows verified records with the name partly hidden.

The system does not store an "is a defaulter" flag. A person can have several reports from different businesses, and searches show approved reports only. The sample data is invented. This is a university project, not a credit bureau or a legal system.

## Roles

| Role | What they can do |
|---|---|
| Visitor (no account) | Search a CNIC or phone number on `/lookup`. Apply for a business account. Complete an emailed invitation. |
| Platform admin | View every record. Create staff accounts and reset their passwords. Activate or deactivate accounts, suspend businesses, lock or unlock sign-in, resend or revoke invitations, read the audit history. Can view cases and applications but cannot decide them. |
| Business verifier | Review business applications and their documents, then approve or reject. One decision covers the business and its representative. Approval creates the business and emails the representative an owner invitation. |
| Case verifier | Review submitted cases and their evidence, then approve or reject. A rejection needs a reason. |
| Support agent | Find accounts, lock or unlock sign-in, resend expired invitations and check whether emails were sent. Cannot lock an administrator, decide applications or cases, or deactivate accounts. |
| Business owner | Manage one business: dashboard, CNIC search, all of the business's cases, payments on any of them, team invitations, switching employees off, and the business profile. |
| Business employee | CNIC search, submit cases and view the business's cases. Can edit or record payments only on cases they submitted. Cannot manage the team or edit the profile. |

## Workflows

### Business application
1. A visitor fills in the three-step form: business details, representative, and one to three documents (PDF, JPG or PNG, 2 MB each).
2. The application is saved as Pending. One registration number can have only one open application.
3. A business verifier opens it, checks the documents and approves or rejects it. A rejection needs a reason.
4. On approval, the system creates the business and an owner invitation in the same transaction, then emails the link.
5. The representative opens the link within 48 hours, chooses a name and password, and becomes the business owner.

### Employee invitation
1. The owner enters an employee's name and email on the Team page.
2. The system stores only a hash of the invitation token and emails the link.
3. The employee completes the account. The owner sees each invitation as Pending, Used, Expired or Revoked and can revoke a pending one.
4. If a link expires, a support agent or the admin can send a replacement. The old link stops working.

### Case submission and review
1. The owner or an employee enters the person (name, CNIC, optional phone and address), the purchase (product, category, invoice, date, amount), contact attempts, a description, and up to three evidence files.
2. The system checks every field, rejects a duplicate invoice number for the same business, encrypts the CNIC and stores a keyed hash for searching.
3. The case is Pending and visible only to the reporting business and verification staff. The submitter or the owner can still edit it, including its evidence.
4. A case verifier approves or rejects it. If the case was edited after the verifier opened it, the decision is refused and the verifier must read it again.
5. An approved case appears in search. A rejected case never does.

### Payments and later updates
- On an approved case, the business enters the total paid so far. The status follows from the amount: Active at 0, Partially paid in between, Cleared when everything is paid. "Mark fully paid" does it in one click, and every change is kept in the history.
- After approval, the name, CNIC, product, invoice, date and amount are locked, because a verifier approved exactly those. Phone, address, contact attempts and description can still be updated, and each update is audited.
- Saving from a page that is out of date is refused, so two people cannot overwrite each other.

### Search
- **Business CNIC search:** every approved case from every business, with the reporting business, invoice, amounts, payment status and number of evidence files. Every search is recorded in the audit log.
- **Public lookup:** search by CNIC or phone. Only approved records are shown, the name is masked, and the business, invoice and contact details are hidden. Cleared debts stay visible with their status.
- When nothing matches, the page says "No approved defaulter record found in this system." That only describes this system, not every lender.

## Case statuses

| Status | Meaning |
|---|---|
| Pending | Submitted, waiting for a case verifier. Editable by the submitter or the owner. |
| Approved | Accepted by a case verifier. Appears in search. Verified facts are locked, and payments and contact details can be updated. |
| Rejected | Not accepted. Visible only to the reporting business and staff. Never in search. |

Payment status (Active, Partially paid, Cleared) applies only to approved cases.

## Architecture

The solution has six projects:

| Project | Contents |
|---|---|
| `Models` | Entities, input and view models, and the shared rules for CNICs, phone numbers, text fields, evidence and roles |
| `Interfaces` | Repository and service contracts |
| `Services` | Business logic: role checks, validation, encryption, workflow and payment rules |
| `DataAccess` | Repositories, the SQL scripts in `DataAccess/Sql`, database setup and email sending |
| `UI` | The single web host: Blazor pages and components, MVC controllers for form posts, layouts, middleware and CSS |
| `Tests` | Unit tests and integration tests against PostgreSQL |

A request travels: page or controller → service → repository → PostgreSQL function → database, and back the same way. Pages never contain SQL. Permissions are checked in the service and again inside each SQL function, and every database call runs as a single transaction.

### Differences from the original course plan

The first plan had separate API and client projects, a separate representative verifier, and no payments. During development:
- The API and the Blazor client became one host. Pages post to controllers in the same app, which keeps sign-in simpler and safer.
- The business verifier and representative verifier became one role, because the applicant is the representative.
- Payment tracking was added at the user's request, so a cleared debt stays visible with its status.
- Data access uses PostgreSQL functions through Npgsql instead of SQL Server stored procedures.

## Data

Main tables: `business_applications`, `businesses`, `project_users`, `project_invitations`, `defaulter_cases`, `case_people`, `project_evidence`, `case_reviews`, `business_application_reviews`, `case_settlement_history`, `email_notifications`, `password_resets`, `user_sessions` and `project_audit_log`.

- Every record has a GUID key. Foreign keys, unique rules (for example one invoice number per business), check constraints and length limits are enforced in the database.
- Cases, payments and audit rows are never deleted when something else is removed.
- CNICs are encrypted with ASP.NET Core Data Protection and searched through an HMAC-SHA256 hash. Passwords are stored only as PBKDF2 hashes.

## Security

- Cookie sign-in with sessions recorded on the server. Signing out ends the session even if the cookie was copied, and a session is refused in a different browser. A session ends after an hour without activity and after 8 hours in any case.
- New passwords need 8 to 128 characters with a letter, a number and a symbol. Very common passwords are refused.
- Five wrong passwords lock an account for 15 minutes. Staff can unlock it early, or lock an account for 24 hours if it may be stolen.
- Password reset and invitation links are random, single use and stored only as hashes.
- Anti-forgery tokens on every form, a Content Security Policy, rate limits on sign-in and public search, and text fields that refuse script tags.
- Error pages for 400, 403, 404, 429, 500 and 503 that never show technical details, and a `/health` endpoint.

## How it was checked

- 137 automated tests (MSTest), most of them against a real PostgreSQL database. They cover validation, every role's permissions, payments, sessions, paging and concurrent updates.
- A role-by-role run of the live site, about 490 checks: which pages each role can open, which actions are refused, and every action each role is allowed to take.
- A load test with 20,000 cases and 100 people at once. The case list loaded in about 0.2 seconds, and search answered in about 0.08 seconds with no wrong results.

Real email delivery and deployment to a public server have not been tested yet.

## What could be added next

- Real email. Until an SMTP account is configured, emails are saved as files.
- Two-step sign-in for administrator accounts.
- Virus scanning of uploaded evidence.
- A privacy policy and terms page, needed before storing real people's data.
- Automatic daily backups of the database, the CNIC search key and the encryption keys.
- A way to correct verified facts by sending an approved case back to a verifier.
- A public home page, which would help search engines more than the sign-in page does.

Left out on purpose: a payment gateway (the site records payments but never takes money), disputes, complaint tickets, SMS, risk scoring and AI features.

## Design

The sign-in and registration pages use this artwork. The site serves a compressed copy at `UI/wwwroot/images/auth-side.webp`.

![Sign-in artwork](images/sign-in-artwork.png)
