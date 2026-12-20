# Defaulter Detection and Verification System

A web application where registered businesses report customers who did not pay for goods bought on credit or in instalments. Staff verifiers check every report and its evidence before it becomes searchable. Any business can then check a CNIC before giving credit, and anyone can check a CNIC or phone number on a public page that shows verified records with the name partly hidden.

It was built as a semester project for a .NET course.

## Main features

**Public (no account)**
- Check a CNIC or phone number. Only verified records are shown, with the name masked and no business, invoice or contact details.
- Apply for a business account in three steps: business details, representative, documents.

**Business owner and employees**
- Submit a case with up to three evidence files (PDF, JPG or PNG, 2 MB each).
- Edit a case while it waits for review. After approval, the person's name, CNIC, product, invoice and amount are locked, but phone, address, contact attempts and description can still be updated.
- Record payments by entering the total paid. The status changes from Active to Partially paid to Cleared on its own, and every change is kept in the history.
- Search a CNIC to see all approved cases from every business.
- The owner invites employees, switches their access off and edits the business profile. An employee can change only the cases they submitted.

**Staff**
- Business verifier: reviews business applications and their documents. Approval creates the business and emails the owner an invitation.
- Case verifier: approves or rejects cases. A rejection needs a reason, and only approved cases appear in search.
- Support agent: finds accounts, locks or unlocks sign-in, resends expired invitations and checks whether emails were sent.
- Platform admin: creates staff, resets staff passwords, deactivates accounts, suspends businesses and reads the audit history. The admin can view cases and applications but cannot decide them.

## Technologies

- .NET 11 (SDK 11.0.100), C#
- ASP.NET Core with Blazor Web App (server rendering, interactive only for the forms that upload files) and MVC controllers for form posts
- PostgreSQL 18, accessed through Npgsql 10 and stored functions (no ORM)
- ASP.NET Core cookie authentication with server-side sessions, `PasswordHasher` (PBKDF2-HMAC-SHA512, 220,000 iterations) and Data Protection for CNIC encryption
- MSTest for unit and integration tests
- Plain CSS, with no UI framework

Npgsql is the only NuGet package the application uses.

For what is finished, how it was tested and what could come next, see [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md).

## Architecture

The solution has six projects, and each layer depends only on the layers below it:

| Project | Contents |
|---|---|
| `Models` | Entities, input models, view models and validation rules (CNIC, phone, text, evidence) |
| `Interfaces` | Repository and service contracts |
| `Services` | Business logic: role checks, validation, encryption, payment and review rules |
| `DataAccess` | Repositories, the SQL scripts in `DataAccess/Sql` and database setup |
| `UI` | The single web host: Razor pages, controllers, layouts, middleware, CSS |
| `Tests` | Unit tests and integration tests against a real PostgreSQL database |

Every request goes from a page or controller to a service, then to a repository that calls a PostgreSQL function. Permissions are checked twice: once in the service and again inside the SQL function, so a mistake in one layer cannot leak another business's data. Each database call runs as one transaction, so it saves completely or not at all.

Security measures include anti-forgery tokens on every form, a Content Security Policy, rate limits on sign-in and public search, account lockout after five wrong passwords, single-use reset and invitation links, and an audit log of every important action.

## Setup

You need:
- the .NET SDK 11.0.100 or newer
- PostgreSQL 18 (other recent versions should work)
- Visual Studio 2026 or the `dotnet` command line

1. Clone the repository and open `DefaulterDetectionSystem.slnx` in Visual Studio, or open a terminal in the repository folder.

2. Store the database connection and the CNIC search key as user secrets. They are kept outside the project, so `appsettings.json` stays empty:

   ```powershell
   dotnet user-secrets set "ConnectionStrings:PostgreSQL" "Host=localhost;Port=5432;Database=defaulter_detection;Username=postgres;Password=YOUR_PASSWORD" --project .\UI
   dotnet user-secrets set "CnicProtection:LookupKey" "PASTE_A_RANDOM_BASE64_KEY" --project .\UI
   ```

   To make a key, run this in PowerShell and paste the result into the second command:

   ```powershell
   [Convert]::ToBase64String((1..32 | ForEach-Object { Get-Random -Maximum 256 }))
   ```

   Never change the key once data exists. CNIC and phone search depend on it.

3. Create the database and its tables (see the next section).

4. Run the site from Visual Studio (F5) or with:

   ```powershell
   dotnet run --project .\UI
   ```

   It opens at `https://localhost:64233`. At startup the log says whether the database schema is current.

## Database configuration

All SQL lives in `DataAccess/Sql` and runs in name order (`01` to `06`): tables, keys, indexes, check constraints and the stored functions the app calls. The scripts can be run again safely.

Create or update the database:

```powershell
dotnet run --project .\UI -- --setup-database
```

This creates the database named in the connection string if it does not exist, applies all scripts in one transaction and records a fingerprint of the scripts. If the scripts change later, the app warns at startup until you run the command again.

Create the first administrator. Set three environment variables, then run:

```powershell
$env:SetupAdmin__Email = "admin@example.com"
$env:SetupAdmin__DisplayName = "Your Name"
$env:SetupAdmin__Password = "Choose-a-strong-1"
dotnet run --project .\UI -- --create-admin
```

Main tables: `business_applications`, `businesses`, `project_users`, `project_invitations`, `defaulter_cases`, `case_people`, `project_evidence`, `case_reviews`, `case_settlement_history`, `email_notifications`, `password_resets`, `user_sessions` and `project_audit_log`. CNICs are stored encrypted, with a keyed hash used for searching. Passwords are stored only as hashes.

### Sample data

For a demonstration, fill the database with invented businesses, staff and about 240 cases:

```powershell
dotnet run --project .\UI -- --seed-sample
```

The command needs an administrator to exist first (see `--create-admin` above). Every sample account uses the password `Demo@2026!`. All names, businesses and numbers are invented.

| Role | Email |
|---|---|
| Business verifier | `hina.qureshi@defaulterdetection.example` |
| Business verifier | `imran.yousafzai@defaulterdetection.example` |
| Case verifier | `saad.mehmood@defaulterdetection.example` |
| Case verifier | `rabia.anwar@defaulterdetection.example` |
| Support agent | `maham.iqbal@defaulterdetection.example` |
| Business owner, Zarbano Electronics | `ayesha.siddiqui@zarbanoelectronics.example` |
| Employee, Zarbano Electronics | `bilal.hashmi@zarbanoelectronics.example` |
| Business owner, Mehrvan Motors | `khurram.warraich@mehrvanmotors.example` |
| Employee, Mehrvan Motors | `adnan.lashari@mehrvanmotors.example` |
| Business owner, Karwanex Mobiles | `shayan.jatoi@karwanexmobiles.example` |
| Employee, Karwanex Mobiles | `areeba.soomro@karwanexmobiles.example` |

The administrator is the account you created with `--create-admin`. Rehvora Traders is suspended on purpose, so its people cannot sign in.

CNICs to try on the public search page (`/lookup`) or in a business account's CNIC search:

| CNIC | Result |
|---|---|
| `30214-8124488-7` | Has a record |
| `30666-5989508-5` | Has a record that was paid in full |
| `30999-0000000-1` | No record |

Before using real data, switch all sample accounts off with:

```powershell
dotnet run --project .\UI -- --disable-demo
```

### Email

Without mail settings, emails (invitations and password resets) are saved as `.eml` files in `UI/App_Data/mail`. To send real email, fill the `Email` section of `UI/appsettings.json` (host, port, sender) and store the mail password as a user secret:

```powershell
dotnet user-secrets set "Email:Password" "YOUR_APP_PASSWORD" --project .\UI
```

## Tests

The integration tests need a separate, disposable database, never the real one:

```powershell
$env:DDS_TEST_DB = "Host=localhost;Port=5432;Database=defaulter_detection_test;Username=postgres;Password=YOUR_PASSWORD"
$env:ConnectionStrings__PostgreSQL = $env:DDS_TEST_DB
dotnet run --project .\UI -- --setup-database
Remove-Item Env:ConnectionStrings__PostgreSQL
dotnet test --project .\Tests\Tests.csproj
```

There are 137 tests covering validation, every role's permissions, payments, sessions, paging and concurrent updates.
