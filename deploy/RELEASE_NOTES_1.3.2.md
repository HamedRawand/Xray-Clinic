# Release 1.3.2 — SERVER ONLY: `server-v1.3.2` (the client stays 1.3.1)

PUBLISHED 2026-12-10 (`git push` 2515ed7..650255b; release `server-v1.3.2`, non-draft, created with `--latest=false`, installer attached in a second step; GitHub's asset digest equals the SHA-256 below). Security patch for the server. No database change, no client change: the clinic PCs do **not** need to be updated,
and there is no `client-v1.3.2` release. Install the server setup on top of the existing server as usual (it takes a safety backup first).

## Release notes text (for `server-v1.3.2`)

Security update for the server of Diagnostic Clinic Manager (found in a security audit; the clients stay at 1.3.1).

**Fixed**
- **Sessions end when they should.** A user who is deactivated, whose password is reset by an administrator, or who changes their own password is signed out (a password change ends the user's *other* sessions; the one that changed it carries on). Before, a deactivated user could stay signed in for as long as they kept the program open.
- **A stranger can no longer lock the administrator out.** Wrong passwords no longer lock an account for good. After 5 wrong passwords for a user name, *that PC* is blocked for that user name for 15 minutes; the real user can still sign in from another PC, the block ends by itself, and **Unlock** (Users) lifts it at once. One PC making 30 wrong attempts for different names is blocked as a whole, and the unlock-screen password check is limited to 10 wrong answers.
- **Password rules are enforced everywhere.** At least 8 characters, not the user name, not an obvious password (such as `12345678` or `password1`), and, when changing it, different from the old one - for a new user, an administrator's reset and a user's own change. A user who has a temporary password can do nothing else until it has been changed (before, only the sign-in window forced this).
- **Backup restore** accepts only the name of a backup file inside the backup folder; any other input gets the same "Backup file not found." answer.
- A JSON library with a known denial-of-service weakness (`System.Text.Json` 10.0.0) was replaced by the patched 10.0.16.

**Notes**
- With the 1.3.1 clients a blocked sign-in still shows "Account is locked. Contact an administrator." - it now clears by itself after 15 minutes. A rule-breaking new password shows the client's general "The server rejected that request." (the rules are in the guide).
- Old permanent locks (shown as *Locked* in Users) still exist until someone clicks **Unlock**.
- Not part of this update: moving the server and the client to a supported .NET version, limits on what a user manager may grant, log content, and further input checks (see `SECURITY_AUDIT_2026-12-10.md`).
- The installer also carries the updated English guides (administrator's guide and user guide) in the server's `docs` folder.

## File and checksum (SHA-256)
```
01BCC77984F1117A8D052A99B5C40321A219E0EE719563DA27A4A3568BDA6762  DiagnosticClinicManager_Server_Setup_v1.3.2.exe  (39,423,689 bytes; deploy\installer_output)
```

## What was verified
* `tools\SecurityTests\04_tests_security_fixes.ps1` on a throw-away server and database: **69 checks, 0 failed**; scripts 02 and 03 re-run, the five findings now pass, everything else unchanged.
* The **published** server (not the Debug build) was started on a throw-away database: version `1.3.2.0`; first sign-in works and is flagged "must change"; before the change an administrator call is refused (403); after the change it works (200); a weak password is refused (400).
* **Not** verified: the installer itself and an upgrade of a real clinic server; the real WPF client against the 1.3.2 server (the sign-in, first-password change, idle-lock and "session expired" screens) - please try these once after updating the server PC.

## Compatibility numbers (`NasimXray.Shared\Compatibility.cs`) - unchanged
Required server 1.2.0 · Recommended server 1.3.1 · Oldest client 1.2.0. A 1.3.1 client shows no version note against server 1.3.2.

## Publishing recipe (when approved)
`git push origin master`; `gh release create server-v1.3.2 --target master --title "Server 1.3.2" --notes-file …` (no file), then `gh release upload server-v1.3.2 <installer>`;
compare GitHub's asset digest with the SHA-256 above. Do **not** mark it as the latest *client* release (`--latest` belongs to `client-v1.3.1`); the client updater looks only at `client-v` tags.
Checklist: `deploy\RELEASE_CHECKLIST.md`. Never delete and recreate a tag that has a release.
