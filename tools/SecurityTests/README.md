# Security tests (repeat after every security change)

These scripts were used for the 2026-12-10 security audit (`SECURITY_AUDIT_2026-12-10.md`). They only ever talk to a
**throw-away test server and a throw-away PostgreSQL cluster with synthetic data** - never the real database.

| Step | File | What it does |
|---|---|---|
| 1 | `01_setup_test_server.ps1` | Creates a temporary PostgreSQL cluster on port **5433** (data in `%TEMP%\dcm_audit_pg`) and writes `audit.settings.json` next to the script (own JWT secret, own backup folder, HTTP port **5099**, initial admin `Audit-Admin-2026x`). |
| 2 | start the API | `$env:DCM_SERVER_SETTINGS = "<this folder>\audit.settings.json"; $env:ASPNETCORE_ENVIRONMENT = "Production"` then run `NasimXray.Api\bin\Debug\net8.0\DiagnosticClinicManager.Server.exe` (build the API first). |
| 3 | `02_tests_auth_authz_input.ps1` | SQL-injection payloads, login behaviour (timing, lock-out, throttling), password policy, session revocation, the authorization matrix per role, JWT tampering, privilege escalation, backup-restore paths, input validation, error handling. |
| 4 | `03_tests_corrections_and_races.ps1` | Re-runs the cases that script 02 got wrong (the report URL, date formats, over-length values, path depth) and the concurrent-payment race. **Where the two disagree, 03 is right.** |
| 5 | `04_tests_security_fixes.ps1` | Proves the five fixes of the 2026-12 server patch (sessions end on deactivate/reset/change, throttled and temporary sign-in blocks, password rules, forced first change, backup-restore names) and that normal work still works. Needs the test server started with `Security:BlockMinutes = 1` (script 01 sets it) and uses a second source address of this PC for the lock-out tests. Takes about 4 minutes (timed waits). |
| 6 | clean up | `pg_ctl stop -D %TEMP%\dcm_audit_pg -m fast`, delete `%TEMP%\dcm_audit_pg`, `%TEMP%\dcm_audit_backups` and `audit.settings.json`. |

Run the scripts in the order 02, 03, 04 (each one changes the administrator's first password if it still has the installer one: the server now refuses everything else until that is done).

Result words: `PASS` = the secure behaviour was observed, `VULN` = the insecure behaviour was observed, `INFO` = a fact worth knowing.
After the fixes in the audit are made, every `VULN` line should turn into `PASS` (some lines, such as V-03 and I-01, are labelled
by what they test, so read the text, not only the word).

Also repeat, by hand:

* `dotnet list <project> package --vulnerable --include-transitive` for the three projects.
* `Get-AuthenticodeSignature` on both installers (after they are signed).
* On a real server PC: `icacls C:\ProgramData\DiagnosticClinicManager`, `Get-NetFirewallRule` for the server rule, and a look into
  `C:\ProgramData\DiagnosticClinicManager\Logs` for patient names, phone numbers or tokens.
