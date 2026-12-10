# Security audit - Diagnostic Clinic Manager (client 1.3.1 / server 1.3.1)

Date: 2026-12-10 · Scope: the whole solution (`NasimXray.Api`, `NasimXray.Client`, `NasimXray.Shared`, `deploy\`, `tools\`, the git history)
Method: source review of every controller, service, model and the installer script; dependency check against the NuGet advisory
database; **live tests against a throw-away server and database with synthetic patients** (scripts in `tools\SecurityTests\`).
**No application code, configuration, database or setting was changed.** The only things added are this report and `tools\SecurityTests\`.

> **Your checklist describes a different stack.** It assumes SQLite, a single-PC offline desktop app and .NET 10. This system is a
> **client/server** system: a WPF client (`net6.0-windows`) talks over HTTPS to an ASP.NET Core 8 service (Windows service) that owns a
> **PostgreSQL 17** database. I audited what actually exists. The SQLite-specific items are answered by their PostgreSQL equivalents in
> section C.

---

## Remediation status (added 2026-12-10, after the audit)

At your request five findings were fixed in the source as one **server-only patch (planned as server 1.3.2 - built and tested, not yet released)**. No database change, no screen change, no client change.

| Finding | What was done | Where |
|---|---|---|
| **SEC-01** sessions survive deactivation/reset | Refresh is refused (and the token revoked) for an inactive or locked user; refresh tokens are revoked when a user is deactivated, when an administrator resets a password and when a user changes their password (the session that made the change carries on, the user's other sessions end); every request checks that the account is still active (cached for at most 15 s and cleared at once by the change), so an already-issued access token stops working immediately. | `AuthService.cs`, new `UserStatusCache.cs`, `Program.cs` (`OnTokenValidated`), `UsersController.cs` |
| **SEC-02** lock-out by strangers, no throttling | Wrong passwords no longer lock the account. Failures are counted per **user name + network address**: 5 failures block *that PC for that user name* for 15 minutes (the real user from another PC is unaffected, the block ends by itself, the administrator's Unlock lifts it at once); 30 failures from one address for any names block that address; the unlock-screen password check is limited to 10 wrong answers (then 429) per user and address. Settings in an optional `Security` section (defaults as described). | new `LoginThrottle.cs`, `AuthController.cs`, `UsersController.cs` (Unlock) |
| **SEC-03** vulnerable `System.Text.Json` | Explicit reference to `System.Text.Json 10.0.16`; `dotnet list package --vulnerable --include-transitive` now reports no vulnerable packages. | `NasimXray.Api.csproj` |
| **SEC-06** password rules / forced change | One rule set (`PasswordPolicy`: at least 8 characters, at most 72 bytes, not blank, not one character repeated, not the user name, not a short list of common passwords such as `12345678`, `password1`, `Admin@1234`) used by create, administrator reset **and the user's own change** (which must also differ from the current password). Until the password has been changed, the server refuses every call except sign-in, refresh, the password change and the public system information. | new `PasswordPolicy.cs`, `AuthService.cs`, `AuthController.cs`, `UsersController.cs`, `Program.cs` (middleware) |
| **SEC-07** restore path traversal / oracle | Restore accepts only a plain `*.nxb` file name that exists inside the backup folder; every other input (paths, UNC, drive or stream markers, wrong extension, missing file) gets the same "Backup file not found." answer; size capped at 1.5 GB. | `BackupService.cs` |

**Verified** with `tools\SecurityTests_tests_security_fixes.ps1`: **69 checks, 0 failed** (second source address available: 1, sessions: 12, throttling and unlock-screen limit: 12 including the timed block expiry, password rules and forced first change: 21, backup restore: 19 including a real backup created and restored with the data intact, regression of normal work: 4 - technician still refused billing, reception check-in with payment, technician dashboard, token refresh). Scripts 02 and 03 were re-run: the old `VULN` results for these five items are now `PASS`, and every other result is unchanged.

**Behaviour changes users and administrators will notice**
* After 5 wrong passwords the message is the old clients' "Account is locked. Contact an administrator." (the server answers 403 so the 1.3.1 clients keep working), but it now clears by itself after 15 minutes, or at once when an administrator clicks Unlock. A client release can later show the exact text the server sends.
* A password change that breaks the rules shows the client's generic "The server rejected that request." (the client does not show the server's explanation yet); the rules are in the user guide.
* Changing a password signs the user's *other* sessions out; deactivating or resetting signs out all of that user's sessions at once.
* Old permanent locks (`IsLocked`) still work and are lifted with Unlock.
* The initial administrator password from the installer must be changed at the first sign-in, as before - but now the server enforces it.

**Still open (not part of this patch):** SEC-04 (runtimes), SEC-05, SEC-08 to SEC-12 and the low items. SEC-11 is only partly improved (the throttle treats real and made-up user names the same, but the timing and message differences remain).

---

## A. Executive summary

**Overall assessment: a sound foundation with a small number of real, fixable weaknesses. No critical vulnerability was found.**

What is done well (verified, not assumed):

* **No SQL injection.** There is no raw SQL anywhere (`FromSql`, `ExecuteSql`, `NpgsqlCommand`: none). Every query is LINQ/EF Core with parameters;
  injection payloads in every search/filter parameter changed nothing (test I-01).
* **Permissions are enforced on the server for every endpoint**, not only by hidden buttons: all 15 forbidden calls tried as a technician, all 3 as a
  receptionist and the 1 as a radiologist were refused with 403; the check-in endpoint re-checks the extra permission of each part; the dashboard hides money
  server-side.
* **Passwords**: BCrypt, work factor 12. **Tokens**: HS256, issuer/audience/lifetime/signature validated, 30-second clock skew; a token with `alg=none` or a
  damaged signature is refused. Refresh tokens are stored hashed, rotated on use, and re-use is refused.
* **Report documents (XAML)** pass a strict whitelist on the server before they are stored (10 attack documents refused, the valid one accepted).
* **The server installer is well hardened**: random secrets, settings folder restricted to Administrators/System, firewall rule limited to the local subnet,
  the service runs as Local Service.
* **No secrets in the repository or its history** (only the documented development password `Admin@1234`, which a production server refuses to use).
* **Production errors do not leak**: a server error returns an empty body, no stack trace or SQL.

What needs attention (details in section B):

| # | Finding | Severity |
|---|---|---|
| SEC-01 | Deactivating a user or resetting a password **does not end that user's session** - the refresh token keeps working indefinitely | **High** |
| SEC-02 | **Anyone on the network can lock any account, including the only administrator,** with 5 requests; no rate limiting anywhere | **High** |
| SEC-03 | The server runs a **vulnerable `System.Text.Json 10.0.0`** (denial of service by crafted JSON, no sign-in needed) | **High** |
| SEC-04 | Both runtimes are **out of support**: .NET 8 (server, ended 10 Nov 2026) and .NET 6 (client, ended Nov 2024) | **High** |
| SEC-05 | A user who may "manage users" can create an **Administrator** (and lock out the real ones) | Medium |
| SEC-06 | Password rules are **not enforced when a user changes their own password** (1 character and empty were accepted); the forced first-change is enforced only by the client window | Medium |
| SEC-07 | **Backup restore** accepts any file path on the server (path traversal) and reveals which files exist | Medium |
| SEC-08 | **Patient names and phone numbers are written to the server log** (search text in the URL) together with the SQL text | Medium |
| SEC-09 | **Sign-ins, failed sign-ins, lock-outs and password changes are not recorded** in the audit log | Medium |
| SEC-10 | Updates are **installed without a signature or checksum check**; the installers are unsigned | Medium |
| SEC-11 | User names can be **enumerated** (timing, lock-out message); the unlock-screen password check can be **guessed without limit** | Medium |
| SEC-12 | Missing **server-side input validation** (empty names, lengths, dates, undefined values, 0.00 payments) | Medium |
| SEC-13 – 20 | Eight low-risk items (secrets file left on disk, HTTP allowed, backup encryption details, LocalSystem fallback, dead code, error pop-up, bulk export, wildcards) | Low / Info |

**Areas requiring immediate attention:** SEC-01, SEC-02, SEC-03 (all quick to fix, none needs a database change or a UI change). SEC-04 is
the larger piece of work and should be scheduled.

---

## B. Vulnerability register

Severity reflects real risk for a clinic LAN with a server PC, not theoretical risk. "Test" refers to the scripts in `tools\SecurityTests\`.

### High

#### SEC-01 - A deactivated user or a reset password does not end existing sessions
* **Where:** `NasimXray.Api/Services/AuthService.cs:76-90` (`RefreshAsync`), `:54-73` (`ChangePasswordAsync`, `AdminResetPasswordAsync`),
  `NasimXray.Api/Controllers/UsersController.cs:48-62` (`Update`).
* **Explanation:** `RefreshAsync` only checks that the refresh token is unexpired and not revoked. It never checks `user.IsActive` or `user.IsLocked`, and
  nothing revokes a user's refresh tokens when the user is deactivated, when an administrator resets the password, or when the user changes it. The access token
  also carries its permissions inside it for 30 minutes.
* **Exploit:** an employee who has left (or whose account is deactivated because a laptop was lost) keeps working: the client refreshes silently, each refresh issues a
  new 14-day token, so access continues **indefinitely** as long as the program stays open or the token is kept. An administrator has **no way to end a running session.**
* **Test:** A-10, A-11, A-11b, A-13 - deactivated user: the old access token worked (200), the refresh returned **new tokens (200)** and the new token worked; after an
  administrator password reset the old refresh token still worked. (Re-use of a used refresh token is correctly refused: A-14 PASS.)
* **Impact:** loss of control over who can read and change patient records; a removed user remains inside.
* **Fix:** in `RefreshAsync` refuse (and revoke) when the user is missing, inactive or locked; revoke all of a user's refresh tokens on deactivate, password reset and
  password change; optionally re-check `IsActive` on each request with a short cache so that deactivation takes effect within a minute.

#### SEC-02 - Unauthenticated account lock-out of any user, including the only administrator; no rate limiting
* **Where:** `AuthService.cs:27-35` (lock after 5 wrong passwords), `AuthController.cs:13-24` (`Login`), `AuthController.cs:42-47` (`verify-password`).
* **Explanation:** five wrong passwords for a *named* account lock that account permanently until an administrator unlocks it. Nothing is tied to the caller (no IP, no
  delay, no throttle). 40 rapid login attempts were all processed (A-05).
* **Exploit:** anyone who can reach the server's HTTPS port on the LAN sends five requests for `admin` and the administrator account is locked. If there is only one
  administrator there is nobody left who can unlock it (the unlock endpoint needs an administrator); recovery means editing the database. The same works for every
  clinic user, stopping all work. A locked-account answer also confirms that the name exists (SEC-11).
* **Test:** A-03 (victim locked by 5 wrong attempts, then refused with the correct password), A-05.
* **Impact:** denial of service for the whole clinic by any device on the network; no sign-in needed.
* **Fix:** make the lock **temporary** (for example 10-15 minutes) instead of permanent, count attempts per user **and** per source address, add a short delay after
  failures, and keep the permanent administrator unlock as an option. Never lock an account because of unauthenticated attempts for longer than a few minutes.

#### SEC-03 - Vulnerable `System.Text.Json 10.0.0` on the server (CVE-2026-128145 / GHSA-jhxf-6qff-p2jg, CVSS 7.5)
* **Where:** `NasimXray.Api/NasimXray.Api.csproj:34` - `Serilog.AspNetCore 10.0.0` pulls `System.Text.Json 10.0.0` into a .NET 8 application (found with
  `dotnet list package --vulnerable --include-transitive`).
* **Explanation:** validating crafted JSON can consume excessive CPU; patched in 10.0.16.
* **Exploit:** an unauthenticated request with a crafted JSON body to any endpoint (for example the login) can pin the server's CPU. The firewall rule limits this to the
  local subnet, which lowers but does not remove the risk.
* **Fix:** add an explicit `PackageReference` to `System.Text.Json` **10.0.16 or newer** (or move Serilog.AspNetCore to a version built for .NET 8). Rebuild and re-run
  `dotnet list package --vulnerable`.

#### SEC-04 - Both runtimes are out of support
* **Where:** `NasimXray.Api.csproj:4` (`net8.0`), `NasimXray.Client.csproj:27` (`net6.0-windows`); the client is published self-contained.
* **Explanation:** .NET 6 support ended in November 2024; .NET 8 support ended on 10 November 2026 (Microsoft's published lifecycle). Neither receives security fixes any more; a
  self-contained program carries its own runtime, so it never gets fixes through Windows Update either.
* **Impact:** every runtime vulnerability published from now on stays open in both programs. The client is on net6 so that old Windows PCs (Windows 7) can still run it; those PCs
  cannot run a supported .NET and are themselves out of support.
* **Fix:** move the server to **.NET 10 (LTS)** first (small change: target framework and package versions; check Npgsql/EF Core 10), then the client to .NET 10 once
  no Windows 7/8 PC remains. Both are mechanical upgrades; keep the migrations as they are.

### Medium

#### SEC-05 - "Manage users" is equal to Administrator (privilege escalation)
* **Where:** `UsersController.cs:24-45` (`Create`) and `:48-62` (`Update`); `CustomRolesController.cs:25-60`.
* **Explanation:** the endpoints take `Role` and `IsActive` from the request without checking what the caller may grant. A custom role that has only *ManageUsers*
  can create an Administrator account, promote itself, or deactivate every real administrator. Likewise *ManageRoles* can give a role every permission.
* **Test:** Z-ESC - a user whose role had only `ManageUsers` created an account that held **20 of 20 permissions**.
* **Impact:** a custom role meant to be limited ("can add staff") quietly becomes full control. Default roles are not affected.
* **Fix:** only an Administrator may create, promote or deactivate an Administrator; nobody may grant a permission they do not hold; refuse to deactivate the last active administrator
  or oneself.

#### SEC-06 - Password rules are not enforced on change; forced change is client-side only
* **Where:** `AuthService.cs:54-64` and `AuthController.cs:34-40` (`ChangePassword`: no length or content check); `UsersController.cs:29` and `:67` (the 8-character rule exists only
  here); `AuthController`/all controllers (nothing blocks a token whose `MustChangePassword` is still true).
* **Test:** A-08 / A-08b - a **one-character** and an **empty** password were accepted on change-password (204); A-07b - `aaaaaaaa` is accepted (length 8 is the only rule);
  A-09 - an account that *must* change its password could call administrator endpoints.
* **Impact:** the policy that protects against weak passwords can be bypassed by the user (or by anyone who knows the temporary one); the installer's random admin password is
  protected only because the client window forces a change.
* **Fix:** one shared password check (minimum 8-10 characters, not equal to the user name, not in a short list of common passwords) used by create, reset **and change**; the server
  refuses every call except change-password while `MustChangePassword` is true.

#### SEC-07 - Backup restore accepts any path; reveals which files exist
* **Where:** `NasimXray.Api/Services/BackupService.cs:65-71` (`Path.Combine(ResolvedFolder, fileName)` with `fileName` from the request), `BackupController.cs:37-58`.
* **Explanation:** a rooted or `..\` file name escapes the backup folder (`Path.Combine` returns an absolute second argument unchanged). The error text differs for a missing file
  ("Backup file not found", 404) and an existing non-backup file ("Not a recognized .nxb backup file", 400).
* **Test:** F-01b / F-02 - `..\` x 10 + `Windows\win.ini` was opened (400 "not a backup"), a missing file gave 404; a UNC path was also opened.
* **Exploit:** needs the `ManageBackup` permission (Administrators by default). It lets such a user probe the server's file system as the service account, make the service read a huge
  file into memory, or restore a crafted dump that sits anywhere the service can read (including a network share) - a restore replaces the whole database.
* **Fix:** accept only a plain file name (`Path.GetFileName(x) == x`, ends with `.nxb`, exists inside the backup folder); return one generic error for every failure; cap the file size.

#### SEC-08 - Patient names and phone numbers are written to the server log; SQL text is logged
* **Where:** `NasimXray.Api/Program.cs:49-53` (Serilog reads its levels from a "Serilog" section that does not exist, so `appsettings.json` `Logging:LogLevel` is ignored) and `:153`
  (`UseSerilogRequestLogging`); effect seen in `C:\ProgramData\DiagnosticClinicManager\Logs\api_*.log`.
* **Explanation:** at the default level (Information) ASP.NET logs **the full URL including the query string**: `GET /api/patients?search=Synthetic%20Patient%20One` appeared in the file;
  searches are made by name and phone number. Every SQL statement is also logged (parameter *values* are masked as `?`, which is good).
* **Impact:** patient identities accumulate in a plain-text log, one file per day for 31 days. The folder is administrator-only on a normal install, so the exposure is to
  administrators and backups of the server disk - but it is patient data the audit log's own rules would not allow.
* **Fix:** set the minimum level of `Microsoft.AspNetCore*` and `Microsoft.EntityFrameworkCore*` to Warning in the Serilog configuration; keep the one-line request summary (path only).

#### SEC-09 - Authentication events are not audited
* **Where:** `AuthService.cs`, `AuthController.cs` (no `AuditService` call); the audit log in the test database held only `CustomRoleCreated, ExamOrderCreated, ExamTypeCreated, InvoiceCreated,
  PatientCreated, PaymentRecorded, UserCreated, UserPasswordReset, UserUnlocked, UserUpdated`.
* **Impact:** a break-in attempt, a lock-out attack (SEC-02), a successful sign-in at 3 a.m. or a user changing their own password leaves no trace the clinic can read. The server log shows
  only "POST /api/auth/login responded 401" with no user name.
* **Fix:** write audit entries for sign-in success and failure (user name, time, source address), lock-out, unlock, password change and session refresh failures.

#### SEC-10 - Updates are installed without verifying them; installers are unsigned
* **Where:** `NasimXray.Client/Services/UpdateService.cs:93-131` (`DownloadInstallerAsync` saves to a predictable `%TEMP%\DiagnosticClinicManager_Setup_<version>.exe`, then `RunInstallerAndExit` starts
  it); both installers report `NotSigned` (`Get-AuthenticodeSignature`).
* **Explanation:** the download comes over HTTPS from GitHub (good), but the program does not compare the file with the SHA-256 digest that GitHub publishes for each asset, and the installer
  has no code-signing signature. Anyone who controls the GitHub account or the release assets could ship code that runs with administrator rights on every clinic PC. The predictable temp path
  allows a local user to swap the file between download and launch.
* **Fix:** verify the asset digest from the GitHub API before running; sign both installers with a code-signing certificate and verify the signature before launch; download to a fresh random
  folder under the user's own profile; protect the GitHub account with two-factor authentication.

#### SEC-11 - User-name enumeration and unlimited password guessing on the unlock screen
* **Where:** `AuthService.cs:24-34`; `AuthController.cs:42-47`.
* **Test:** A-02 - an unknown user answers in ~3 ms, an existing user with a wrong password in ~329 ms (BCrypt), so valid user names can be found by timing; A-04 - the locked-account message
  differs from the unknown-user message; A-06 - 25 wrong guesses at the signed-in user's own password through `verify-password` were all processed with no lock or delay.
* **Impact:** low on its own, but it feeds SEC-02 and makes targeted guessing easier.
* **Fix:** do the same amount of work for unknown users (verify against a dummy hash), return one message for "wrong", "locked" and "inactive" when unauthenticated, and apply the SEC-02 throttle to
  `verify-password` too.

#### SEC-12 - Missing server-side input validation
* **Where:** `PatientsController.cs:142-185` (`Create`, `Update`), `InvoicesController.cs:141-177` (`RecordPayment`), `UsersController.cs:24-45`; DTOs in `NasimXray.Shared/Dtos`.
* **Test results:** V-01 empty patient name accepted (201); V-02/V-04b an over-long value goes to PostgreSQL and fails with a **500** instead of a 400; V-03/V-03b birth dates in the year 3000
  and year 1 accepted; V-04 free text in sex/phone accepted; V-06 a payment of 0.0000001 is accepted and stored as a **0.00 payment**; V-07 payment method 99 (not Cash/Card/Other) accepted and stored;
  V-11 user names `Dupe` and `dupe` both created, `dupe ` (trailing space) fails with a 500; E-01 a NUL character in a search term gives a 500.
* **Good:** negative and absurdly large payments are refused (V-05, V-08), the charge/discount rules are checked against the price list on the server, malformed and deeply nested JSON gives 400 (V-09, V-10).
* **Impact:** data integrity and noisy 500 errors; the client form hides most of it, but the server is the only real gate.
* **Fix:** `[Required]`, `[StringLength]`, `[Range]`/date limits and enum checks on the DTOs (`[ApiController]` then returns a clean 400 automatically); trim and normalise the user name before the uniqueness check
  and compare case-insensitively; reject payments below 0.01; one global handler that turns database errors into 400/409 instead of 500.

### Low / Informational

| ID | Finding | Where | Note / fix |
|---|---|---|---|
| SEC-13 | **A plain-text file with every installation secret stays on disk**: first admin password, backup encryption password, PostgreSQL superuser password. The backup password is also in `server.settings.json`. | `deploy/Install-Server.ps1:52,123-137` | Folder is administrator-only and the file tells the admin to move and delete it. Make the setup offer to delete it after the admin confirms, and warn on the dashboard while it exists. |
| SEC-14 | **Plain HTTP is supported** (`ListenAnyIP(httpPort)`) and a client can be pointed at `http://`; tokens and passwords would then travel unencrypted. | `Program.cs:36`, `ServerSettingsWindow` | The installer's firewall rule opens only the HTTPS port, so remote PCs normally cannot use HTTP. Add an "HTTPS only" setting (default on) that closes the HTTP listener. |
| SEC-15 | **Backup file format:** AES-CBC without authentication (no MAC), PBKDF2 with 100,000 iterations (current guidance is higher), the whole database dump is held in memory and written unencrypted to the service's temp folder for a moment. | `BackupService.cs:38-45,82-103,154-190` | Use AES-GCM (or encrypt-then-MAC), 600,000 PBKDF2 iterations, stream the dump; keep reading the old format so existing backups still restore. |
| SEC-16 | **Service falls back to `LocalSystem`** when Local Service cannot load the certificate key. | `Install-Server.ps1:355-406` | A compromise of the API then owns the PC. Prefer importing the certificate into the machine store and granting Local Service the key. |
| SEC-17 | **Dead code writes patient PDFs to `%TEMP%` and never deletes them** (`PdfService.GenerateAndOpen`, file name contains patient code). Not called from anywhere today. | `NasimXray.Client/Services/PdfService.cs:47-56` | Remove it (or delete the file after opening). |
| SEC-18 | **Client crash dialog shows the raw exception message.** | `NasimXray.Client/App.xaml.cs:38` | Show a generic text; the detail already goes to the log file. |
| SEC-19 | **Reading patient data and bulk export are not audited**; `exam-orders/export` has no row limit; patient/exam lists allow paging through every record. | `ExamOrdersController.cs:96`, controllers generally | For healthcare practice, log exports and consider logging opening a patient record. |
| SEC-20 | **Search wildcards** `%` and `_` are not escaped (a `%` search returns everyone); `AllowedHosts` is `*`; `System.IO.Packaging 6.0.0` (client, via ClosedXML) has two denial-of-service advisories - exploitable only by opening a crafted Office file, which the client never does (it only writes Excel files). | `PatientsController.cs:20-30`, `appsettings.json:8`, `NasimXray.Client.csproj:18` | Escape wildcards; pin `System.IO.Packaging` >= 6.0.1 or update ClosedXML. |

---

## C. Database security assessment

**SQL injection - assessment: not vulnerable.** No raw SQL exists in the solution. All searching uses `EF.Functions.ILike(column, $"%{term}%")`, which EF sends as a **parameter**
(the interpolated string is a value, not SQL). Sorting is fixed in code (no user-supplied column or direction), paging is clamped (`Paging.MaxPageSize = 200`). Test I-01: `' OR '1'='1`, `'; DROP TABLE "Patients"; --`, `pg_sleep`, `%`, `_`, `\`
and a Robert-Tables string were sent to the patient search, duplicate check and exam search - no error, no delay, tables intact.
Residual: a NUL character in a search term makes PostgreSQL reject the value and the API answers 500 (SEC-12), and `%`/`_` act as wildcards (SEC-20) - neither is injection.

**Entity Framework Core usage:** correct and consistent: transactions where several rows must change together (check-in, void), optimistic concurrency tokens (`RowVersion`) on patients, invoices (void), reports, clinic profile.
Gaps: `RecordPayment` has no transaction/concurrency token. Test B-02 (8 simultaneous payments of 600 on a 1000 invoice, six rounds) **never recorded more than the balance** - the database refused the
rest - but the losers returned **500** instead of a clean 409.

**Constraints:** unique indexes on user name, patient code, exam number, role name; 23 foreign keys; money columns `numeric(10,2)`; text columns have lengths. Missing: no check constraints on enums (undefined values can be
stored - V-07) and no date range checks (V-03).

**SQLite-specific items, answered for PostgreSQL:**

| Your item | Here |
|---|---|
| Database file permissions / exposure | The PostgreSQL data folder is owned by the PostgreSQL service account; the app's own files are in `C:\ProgramData\DiagnosticClinicManager` which the installer restricts to System, Administrators and Local Service (read on a **development** PC showed `BUILTIN\Users` read access because that folder was not created by the installer - not the case on an installed server). |
| Unauthorized direct database access | PostgreSQL listens on localhost only (the installer does not change `listen_addresses`); the application login is a least-privilege role with a random 32-character password stored only in `server.settings.json`. **Verify on the real server** (see "not verified"). |
| WAL / journal exposure | WAL lives inside the PostgreSQL data folder with the same protection; nothing in the app writes it elsewhere. |
| Backups | Encrypted `.nxb` files (AES-256, password-derived key), retention 14; weaknesses in SEC-07 and SEC-15. |
| Corruption handling, integrity | `pg_restore --clean` into the same database, safety dump before upgrades by the installer; no integrity check on the backup content (SEC-15). |
| Foreign keys | Enforced (23). |
| Secure deletion | There is no delete for patients, exams, invoices or reports (voiding and cancelling keep the records) - by design, and good for audit; a "right to erasure" request would need a manual procedure. |
| **Is extra database encryption necessary?** | **Not in the application.** The realistic threat is theft or loss of the server PC or its disk. Turn on **BitLocker (or equivalent) on the server PC** and on the disks that receive backup copies; backups are already encrypted. Application-level column encryption would add complexity (searching by name/phone would break) for little extra protection. |

## D. Authentication and authorization assessment

| Area | Result |
|---|---|
| Password hashing | BCrypt work factor 12 - appropriate. Verify uses constant-time comparison inside BCrypt. |
| Default / hard-coded credentials | None in production: the server **refuses to start without a seeded admin password** unless the environment is Development (`DbSeeder`). The development default is public but harmless on a real install. |
| Password policy | 8 characters only, and not enforced on change (SEC-06). |
| Login | Correct generic message for unknown/wrong; lock-out design is abusable (SEC-02); timing and message differences (SEC-11). |
| Tokens | HS256, 64-byte random secret from the installer, issuer/audience/lifetime/signature validated, `alg=none` and tampered tokens refused (Z-xx PASS). 30-minute access / 14-day refresh. Refresh tokens hashed (SHA-256), rotated; re-use refused. **Not revoked on deactivation/reset (SEC-01).** |
| Session management | Idle lock exists only in the client window (it asks the server to verify the password). A stolen token works until it expires or - with SEC-01 - is refreshed. |
| RBAC | Every endpoint carries a policy; the matrix test confirmed the intended refusals for technician, receptionist, radiologist, unauthenticated and garbage tokens. Check-in re-checks the permission of each action inside it. Money in stats is hidden server-side. **Weak point: what a user manager may grant (SEC-05).** |
| Object-level access | Any user with *view patients* can open any patient - by design for a clinic; there is no per-doctor or per-patient restriction. Not a defect, but it means reading is unrestricted within the role (SEC-19). |
| Disabling / deleting a user | A deactivated user cannot sign in again with the password, but existing sessions survive (SEC-01). Users cannot be deleted. |

## E. Patient data protection assessment

* **Where patient data sits:** PostgreSQL; encrypted backups; the server log (names/phones in URLs - SEC-08); the audit log (patient names appear in `PatientCreated`/`PatientUpdated` details - expected and administrator-only).
* **Local unauthorized user on the server PC:** cannot read the settings, certificate, backups or logs on a normal install (ACL), cannot read the database without the app role's password. On a **client PC** a local user can read that user's own files only: `client_settings.json` (server address, certificate thumbprint, receipt printer settings - no password or token; tokens are kept in memory only), the client log (no patient data was found: only error messages and print failures) and anything the user exports.
* **Exports and temporary files:** Excel exports and PDF reports are saved where the user chooses; nothing is deleted afterwards (clinic policy matter). Excel export is **safe from formula injection** (a name such as `=HYPERLINK(...)` is stored as text - verified with ClosedXML 0.102.3). The only automatic temp file with patient data is the dead code in SEC-17; the backup dump in the server's temp folder exists for seconds (SEC-15).
* **Exception messages:** the server returns an empty body for unhandled errors and detailed text only for deliberate 400 messages. The client's crash dialog shows the raw message (SEC-18).
* **Insecure data deletion:** none possible from the app; see the table above.

## F. Dependency and configuration assessment

**Packages (checked against the NuGet advisory data on 2026-12-10)**

| Project | Package | Finding |
|---|---|---|
| API | `System.Text.Json 10.0.0` (transitive via `Serilog.AspNetCore 10.0.0`) | **High**, CVE-2026-128145 (SEC-03) - patched 10.0.16 |
| Client | `System.IO.Packaging 6.0.0` (transitive via ClosedXML) | 2 x High (CVE-2024-43484, CVE-2024-43483, denial of service) - low practical risk (SEC-20); patched 6.0.1 |
| Shared | - | none |
| API (outdated) | JwtBearer 8.0.11, EF Core/Npgsql 8.0.11, Hosting.WindowsServices 8.0.1, System.IdentityModel.Tokens.Jwt 8.0.2 | update to the latest 8.0.x patch now; to 10.x with the .NET 10 move (SEC-04) |
| Client (outdated) | ClosedXML 0.102.3 (0.105.1), QuestPDF 2024.10.4 (2026.9.2), Serilog 4.4.0, Serilog.Sinks.File 7.0.0 (8.0.0) | update after the .NET move; QuestPDF is used under its Community licence (a licensing, not a security, matter) |
| both | deprecated packages | none |

Unnecessary dependency: `Swashbuckle.AspNetCore` is shipped in production although Swagger is only switched on in Development; harmless, but it can be removed from the Release build.
Supply chain: updates arrive from GitHub releases (SEC-10); NuGet packages come from nuget.org with no lock file - consider `packages.lock.json` and a pinned list.

**Configuration and secrets**

* `appsettings.json` contains only placeholders (`CHANGE_ME`, empty secrets); the real values are in `%ProgramData%\DiagnosticClinicManager\server.settings.json` written by the installer (random 64-byte JWT key, random database, backup and certificate passwords) with an administrator-only ACL.
* No hard-coded keys, tokens or passwords in source; git history contains only the documented development password.
* Development vs production: Swagger and the development admin password work only in the Development environment; `launchSettings.json` is development-only; `AllowedHosts: *` (SEC-20).
* Certificate: self-signed RSA-2048/SHA-256, valid 5 years, pinned by thumbprint in each client on first use (a sound design for a LAN); remember the **expiry date** and the re-issue procedure.

## G. Recommended remediation plan (in order)

Everything below keeps the database schema, the screens, the reports and the business rules as they are; **no migration is needed** for any step (login throttling can live in memory).

| Step | Fixes | Size | Notes |
|---|---|---|---|
| 1 | **SEC-03** pin `System.Text.Json >= 10.0.16`; **SEC-01** check active/locked in refresh, revoke tokens on deactivate/reset/change; **SEC-02** temporary lock + per-source throttle; **SEC-11** same message and equal work for unknown/locked | small (a few hours) | Server-only. Release as a **server** patch; clients unchanged. |
| 2 | **SEC-06** one password policy used by create/reset/change + server-side "must change first"; **SEC-05** limits on granting Admin / own permissions / last administrator; **SEC-07** file-name-only restore | small | Server-only. |
| 3 | **SEC-08** logging levels; **SEC-09** audit sign-in/lock/password events; **SEC-12** DTO validation + a global handler (400/409 instead of 500) | medium | Server-only; audit entries use the existing table. |
| 4 | **SEC-10** digest check + code signing + random download folder; **SEC-17/18** remove dead code, generic crash text | medium | Client release. Buy/arrange a code-signing certificate first. |
| 5 | **SEC-04** .NET 10 for the server, then the client; update packages; **SEC-15** AES-GCM backups (read old format too); **SEC-14** HTTPS-only switch; **SEC-16** certificate-store fix; **SEC-13** secrets-file clean-up | larger | Plan with the next feature release; test restore of an old backup. |
| 6 | **SEC-19** audit exports/record opens; **SEC-20** wildcard escaping, package pins | small | Optional. |

## H. Final recommendations

**1. Must be fixed immediately**
* SEC-01 (sessions survive deactivation/reset)
* SEC-02 (anyone can lock the administrator out)
* SEC-03 (vulnerable System.Text.Json on the server)
* Practical stop-gap until step 1 is released: keep at least **two administrator accounts**, so a locked one can be unlocked by the other; and if someone leaves and must be cut off at once, **change the JWT secret in `server.settings.json` and restart the server service** - that signs every user out (they sign in again), which is the only way to end a running session today.

**2. Recommended improvements**
SEC-04 (supported runtime), SEC-05, SEC-06, SEC-07, SEC-08, SEC-09, SEC-10, SEC-11, SEC-12, then SEC-13 to SEC-20 as time allows. Also operational: BitLocker on the server PC; a second copy of the encrypted backups on a different disk; two-factor authentication on the GitHub account that publishes updates.

**3. Issues that do not require changes (verified secure)**
* SQL injection resistance and the use of EF Core parameters; BCrypt work factor 12; JWT validation settings; refresh-token hashing, rotation and re-use refusal.
* Server-side permission enforcement on all endpoints, including the check-in and statistics rules; no unauthenticated data endpoints except clinic name/logo and version (intended).
* Report-document whitelist (no scripts, markup extensions, remote fonts, external entities, hyperlinks, file images); clinic-logo upload validation; Excel export safety.
* Installer hardening (random secrets, ACLs, firewall scope, Local Service); certificate pinning in the client; no secrets in the repository; production error responses without stack traces; the money columns' precision.
* No path or file name from a client is used anywhere except the restore name (SEC-07); the external tools (`pg_dump`, `pg_restore`) are launched with configuration values only, never request data.

**4. Proposed implementation sequence** - steps 1 to 6 in section G. Steps 1-3 can be done and released as a single **server 1.3.2** patch (no client change, no database change); step 4 is a client release; step 5 is a planned upgrade release.

**5. Security tests to repeat after the fixes**
Run `tools\SecurityTests` (README there): every `VULN` line should become `PASS` - especially A-03/A-05 (lock-out, throttling), A-10/A-11/A-13 (sessions), A-08/A-09 (password rules), Z-ESC (escalation), F-01b/F-02 (restore path), V-01 to V-12 (validation), E-01. Then by hand: `dotnet list package --vulnerable --include-transitive` on all projects, the installer signature check, a look into the server log for patient names after a few searches, `icacls`/firewall/`pg_hba.conf`/`listen_addresses` on the real server, and a restore test of an old backup after any change to the backup format.

---

## Appendix 1 - Test results (live, throw-away server, Production mode, synthetic data)

`PASS` secure behaviour observed · `VULN` insecure behaviour observed · `INFO` fact. (Four of the first script's results were wrong because of my test inputs - report URL, date format, over-length values, path depth - and were re-run; the table shows the corrected results.)

| Test | Result | Observation |
|---|---|---|
| I-01 SQL-injection payloads (4 endpoints x 8 payloads) | PASS | no error, no delay, data intact |
| I-02 `%` search | INFO | returns everyone (wildcard) |
| E-01 NUL character in search | VULN (Low) | 500 |
| A-02 login timing | VULN | unknown ~3 ms vs existing ~329 ms |
| A-03 lock-out by 5 wrong attempts | VULN | account locked, message confirms it exists |
| A-04 messages | INFO | "Invalid username or password" vs "Account is locked" |
| A-05 40 rapid logins | VULN | all processed, no throttle |
| A-06 25 guesses at verify-password | VULN | no limit |
| A-07a 3-char password on create | PASS | 400 |
| A-07b `aaaaaaaa` on create | VULN | 201 |
| A-08 / A-08b 1-char and empty password on change | VULN | 204 |
| A-09 admin endpoint with a must-change-password token | VULN | 200 |
| A-10 / A-11 / A-11b deactivated user: old token, refresh, renewed token | VULN | all 200 |
| A-12 deactivated user, password sign-in | PASS | refused |
| A-13 refresh after admin password reset | VULN | 200 |
| A-14 refresh-token re-use | PASS | 401 |
| Z-xx 22 permission checks (technician x 15, receptionist x 3, radiologist x 1, anonymous, garbage token) | PASS | all refused as intended |
| Z-xx dashboard / stats money for a technician | PASS | hidden (null) |
| Z-xx JWT `alg=none`, damaged signature | PASS | 401 |
| Z-ESC role with only *ManageUsers* creates an Administrator | VULN | 201, 20/20 permissions |
| F-01b / F-01c restore with `..\` x 10 / UNC path | VULN | file opened ("not a backup", 400) |
| F-02 existing vs missing file | VULN | 400 vs 404 (oracle) |
| V-01 empty patient name | VULN | 201 |
| V-02 / V-04b over-long values | VULN | 500 |
| V-03 / V-03b birth year 3000 / year 1 | VULN | 201 |
| V-04 free text in sex/phone | VULN | 201 |
| V-05 negative payment | PASS | 400 |
| V-06 payment 0.0000001 | VULN | 200, stored as 0.00 |
| V-07 payment method 99 | VULN | 200, stored |
| V-08 payment 1e30 | PASS | 400 |
| V-09 / V-10 malformed / deeply nested JSON | PASS | 400 |
| V-11 `Dupe`/`dupe`/`dupe ` | VULN | 201 / 201 / 500 |
| V-12 5 MB password in login | INFO | 401 in 367 ms |
| X-xx report XAML: 1 valid + 9 attack documents + tech/receptionist access | PASS | 200 / 400 x9 / 403 x2 |
| B-02 simultaneous payments (6 rounds x 8 requests) | PASS (integrity) | never over-paid; losers got 500 |
| Excel formula injection | PASS | stored as text |
| Log content | VULN (SEC-08) | URLs with names, SQL text; no passwords or tokens found |
| Dependency scan | VULN | SEC-03, SEC-20 |
| Installer signatures | VULN (SEC-10) | NotSigned |

## Appendix 2 - What this audit did not verify

* **The real clinic servers and PCs.** I read the installer script but did not inspect an installed server: its actual folder permissions (`icacls`), the Windows firewall rules, PostgreSQL's `listen_addresses`/`pg_hba.conf`, whether BitLocker is on, the certificate's real expiry, or whether `INSTALL-SECRETS.txt` was deleted. These should be checked on site (README in `tools\SecurityTests`).
* **The WPF screens as a user clicks them** - client-side validation and the idle-lock window were reviewed in code, not by hand.
* **Denial-of-service strength** (SEC-03) was reasoned from the advisory and the package version, not exploited.
* **Network-level attacks** (traffic capture, ARP spoofing) - the design (pinned HTTPS) was reviewed, not attacked.
* **Windows 7/8 behaviour and printers** are not security questions and were not tested.
* The tests ran against a **Debug build of the current source** (the server reported `1.3.0.0`, which is only a stale assembly number) in Production mode. The test server also wrote to the shared development log file under `C:\ProgramData\DiagnosticClinicManager\Logs\` (synthetic data only).

**Waiting for your approval.** Nothing will be changed until you say which findings to fix; when you do, the fixes will keep the database, screens, reports and business rules unchanged.
