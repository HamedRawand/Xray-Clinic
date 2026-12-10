# Release 1.3.3 / 1.3.2 — server `server-v1.3.3` and client `client-v1.3.2`

PUBLISHED 2026-12-10 (`git push` 650255b..f05c1ce; releases `server-v1.3.3` (created without `--latest`) then `client-v1.3.2` (`--latest`), non-draft, installers attached in a second step; GitHub's asset digests equal the SHA-256 values below). Second security patch. No database change.
Update the **server first**, then the clients. The new client also works with the previous server (it only shows the yellow "some new features will not work yet" note).

## Release notes text (for `server-v1.3.3`)

Second security update for the server of Diagnostic Clinic Manager (from the security audit). No database change; install the setup on top of the existing server as usual (it takes a safety backup first).

**Fixed**
- **Who may give which rights.** A person who can manage users can only give out rights they have themselves. They can no longer create an administrator, raise a role (or their own account) above their own rights, or change, unlock or reset the password of a user who has more rights than they do. Nobody can deactivate their own account, and at least one active user who can manage users always remains. The Administrator can do all of this as before. User names and role names are now unique regardless of capital letters.
- **Sign-in history is recorded.** The Audit Log now shows successful sign-ins, failed sign-ins (also for names that do not exist), the moment a PC is blocked after repeated wrong passwords, and password changes (own change, failed change). Changes to a user say what changed (name, role, active).
- **Patient names and search words no longer reach the server log.** The log keeps one summary line per request (method, path, result, time); search texts, phone numbers and SQL are no longer written.
- **Entries are checked on the server.** Patient, exam type, payment, refund-method, check-in and user data are validated (required names, maximum lengths, birth dates that are not in the future, amounts of at least 0.01 with at most two decimals, valid payment methods, allowed characters). A wrong value now gets a clear message instead of a general error, and database errors (duplicate, too long, conflict) are reported as such instead of a blank "500".
- **Two PCs recording a payment at the same moment can no longer record more than the invoice total.** The second one is told that the record was changed by someone else.

**Notes**
- Existing users and roles are not changed. A user manager who previously created or edited accounts above their own level will now be refused (the message says why).
- The installer carries the updated English guides in the server's `docs` folder.
- Still open from the audit: moving to a supported .NET version, signature checks on downloaded updates (see `SECURITY_AUDIT_2026-12-10.md`).

## Release notes text (for `client-v1.3.2`)

**New**
- **Clear messages from the server.** When a password is rejected (too short, too common, same as the old one) or something cannot be saved, the window now shows the server's own explanation instead of only "The server rejected that request". A blocked sign-in says how many minutes to wait.
- **The book icon opens the user guide.** People who manage users get a small menu with the user guide and the installation and administration guide.
- The guides were updated (who may give which rights; what is new).

**Notes**
- Works with server 1.3.2 and 1.3.3; update the server first to get the new checks (against an older server the new messages simply do not appear).

## Files and checksums (SHA-256)
```
25BF300F1FC77B5DBBAC336547004AC898DC69B2E9FC5BEAA41A395C406D1E9B  DiagnosticClinicManager_Setup_v1.3.2.exe  (60,946,558 bytes; NasimXray.Client\installer_output)
7195ECF7E628D884531C522B7E5E20C11532D75F04520658E5D0B3F887D32001  DiagnosticClinicManager_Server_Setup_v1.3.3.exe  (39,434,603 bytes; deploy\installer_output)
```

## Compatibility numbers (`NasimXray.Shared\Compatibility.cs`)
Required server 1.2.0 · **Recommended server 1.3.3 (was 1.3.1)** · Oldest client 1.2.0. No `Requires server:` line in the client notes (the new client works with older servers).

## What was verified
* `tools\SecurityTests\05_tests_patch2.ps1` (new): **64 checks, 0 failed** on a throw-away server and database — who-may-grant-what (create/update/reset/unlock/role edits, own promotion, last user manager), sign-in and password audit rows, validation cases, NUL characters, simultaneous payments, log content, and regular reception/technician work.
* `04_tests_security_fixes.ps1` on a fresh database with the final build: **69 of 69**. `03`: no overpayment in 6 rounds of 8 simultaneous payments (it overpaid before the last fix). `02`: the escalation and user-name cases now pass; its remaining flags are the known login-timing item and wrong report URLs already corrected in script 03.
* The **published** server (not the Debug build) on a throw-away database: version `1.3.3.0`; first sign-in flagged "must change"; before the change an administrator call is refused (403); weak password refused (400); after the change it works (200); the audit log shows the sign-in and password events.
* Both installers built (Inno Setup); the published client reports 1.3.2.0 and carries both guides.
* **Not** verified: the installers themselves and an upgrade of a real clinic server; the client screens on a real PC (the new messages in the password and user dialogs, the blocked-sign-in text after 5 wrong passwords, and the book-icon menu for an administrator versus a receptionist); the Dari wording of the new messages.

## Publishing recipe (as used)
`git push origin master`; `gh release create server-v1.3.3 --target master --title "Server 1.3.3" --notes-file …` (no file, **without `--latest`**), then `gh release upload server-v1.3.3 <server installer>`;
then `gh release create client-v1.3.2 … --latest` and upload the client installer; compare GitHub's asset digests with the SHA-256 values above.
Never delete and recreate a tag that has a release. Checklist: `deploy\RELEASE_CHECKLIST.md`.
