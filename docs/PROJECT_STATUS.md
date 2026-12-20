# Project status

What the system does today, how it was checked, and what could be added next. Setup steps are in the [README](../README.md).

## What is built

### Accounts and sign-in
- Six roles: platform admin, business verifier, case verifier, support agent, business owner and business employee. Each permission is checked in the service layer and again inside the PostgreSQL function.
- Businesses apply on a public form. Owners and employees join through emailed invitation links that work once and expire after 48 hours.
- New passwords need 8 to 128 characters with a letter, a number and a symbol, and very common passwords are refused. Passwords are stored as PBKDF2-HMAC-SHA512 hashes (220,000 iterations), and older hashes are upgraded at the next sign-in.
- Five wrong passwords lock an account for 15 minutes. Support or the admin can unlock it early, or lock an account for 24 hours if it may be stolen.
- Forgotten passwords are reset through a one-hour, single-use link. The page answers the same way, equally fast, whether or not the email has an account.
- Sessions are recorded on the server. Signing out ends the session even if the cookie was copied, and a session is refused from a different browser. It ends after an hour without activity, and after 8 hours in any case.

### Cases and payments
- A case holds the person (name, CNIC, optional phone and address), the purchase (product, invoice, date, amount), contact attempts, a description and up to three evidence files.
- A case stays private until a case verifier approves it. Rejected cases never appear in search.
- While a case is pending, the business can edit it, including its evidence. After approval, the verified facts are locked. Phone, address, contact attempts and description can still be updated, and every update is audited.
- Payments are recorded as a total paid. The status follows from the amount (Active, Partially paid, Cleared) and every change is kept in the history.
- Saving from an outdated page is refused, so two people cannot overwrite each other. A verifier also cannot approve a case that changed after they opened it.

### Search
- Businesses search a CNIC and see every approved case from every business.
- The public page searches a CNIC or a phone number, shows verified records only, masks the name and hides the business, invoice and contact details.
- CNICs must have 13 digits starting with 1 to 8. Phone numbers are checked against 25 country codes, and the different ways of writing the same Pakistani number all match.
- CNICs are encrypted at rest and searched through a keyed hash, so a searched number never appears in a web address or a log.

### Security and quality
- Anti-forgery tokens on every form, a Content Security Policy, and headers against framing and content-type sniffing.
- Text fields refuse script tags and hidden control characters. The database enforces the same length limits as the forms.
- Rate limits: 10 account requests and 15 public searches per minute per visitor, and 300 requests per minute for everything else.
- Proper error pages for 400, 403, 404, 429, 500 and 503, and a `/health` endpoint for uptime checks.
- Lists are paged in the database (25 rows a page), and dashboard numbers are counted by the database.
- Search-engine tags, `robots.txt` and `sitemap.xml` on the three public pages. Private pages are marked "noindex".

## How it was checked

- 137 automated tests (MSTest), most of them running against a real PostgreSQL database.
- A role-by-role check of the running site with 490 steps: which pages each role can open, which actions are refused, and every action each role is allowed to take.
- A load test with 20,000 cases and 100 people at once. The case list loaded in about 0.2 seconds, and record search answered in about 0.08 seconds with no wrong results.
- No known vulnerable NuGet packages at the time of the check.

Real email delivery and deployment to a public server have not been tested yet.

## What could be added next

- Real email: emails are saved as files until an SMTP account is configured.
- Two-step sign-in for administrator accounts.
- Virus scanning of uploaded evidence files.
- A privacy policy and terms page, needed before real people's data is stored.
- Automatic daily backups of the database, together with the CNIC search key and the encryption keys.
- Sending logs and alerts to a monitoring service.
- A public home page, which would help search engines more than the sign-in page does.
- A way to correct verified facts on an approved case by sending it back to a verifier.

Some ideas were left out on purpose. The site records that a debt was paid but never takes money, so it has no payment gateway. It uses PostgreSQL functions through Npgsql rather than Entity Framework.

## Design

The artwork on the sign-in and registration pages comes from this image:

![Sign-in artwork](design/sign-in-artwork.png)

Source file: [docs/design/sign-in-artwork.png](design/sign-in-artwork.png). The site serves a compressed copy at `UI/wwwroot/images/auth-side.webp`.
