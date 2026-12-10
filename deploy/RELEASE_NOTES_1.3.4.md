# Release 1.3.4 — SERVER ONLY: `server-v1.3.4` (the client stays 1.3.2)

PREPARED 2026-12-10 (local commits only; **not pushed, not tagged, not published**). A repair in the server setup, found on a real clinic server PC.
No database change, no program (API) behaviour change, no client change: the clinic PCs do **not** need to be updated and there is no `client-v1.3.4`.
Install the server setup on top of the existing server as usual (it takes a safety backup first).

## What happened (why this release exists)
On the clinic's server PC an older "DiagnosticClinicManagerServer" entry was removed from the Windows Apps list. Both entries use the same service name, so the removal also deleted the service of the newer version. Running the 1.3.3 setup again created a new service as *Local Service*; on that PC Local Service is refused the certificate's private key, so the service started and listened on port 5443 but every secure connection failed ("SSL/TLS handshake failed", server log: "HTTPS certificate loaded using memory only"). The setup already knew how to fall back to the Windows System account, and remembered that choice - but only in the service registration, which had just been deleted, and it only reacted when the service could not *start*.

## Release notes text (for `server-v1.3.4`)

Repair for the server setup of Diagnostic Clinic Manager. No database change; install the setup on top of the existing server as usual (it takes a safety backup first). The programs on the clinic PCs do not need to be updated.

**Fixed**
- **The setup repairs a service that starts but cannot answer over HTTPS.** On some PCs the service account *Local Service* cannot use the certificate's private key: the service shows *Running* and the port is open, yet nobody can connect (clients show a failed connection test; `curl` says "SSL/TLS handshake failed"). After starting the service the setup now checks that the server really answers over HTTPS; if not, it switches the service to the Windows System account, restarts it and checks again. If nothing listens at all (a different problem) it reports the failure as before.
- **The setup remembers the account choice in the data folder** (`service-account.txt`), so installing again after the service was removed no longer brings the problem back.

**Notes**
- **Do not remove entries of the server from the Windows Apps list.** Removing an older entry also removes the service of the newer one. Install the newest setup on top instead. The administrator's guide (Troubleshooting) now says this.
- If a server PC is already affected, installing this setup repairs it. Without it: open PowerShell as administrator and run `sc.exe config DiagnosticClinicManagerServer obj= LocalSystem`, then `Restart-Service DiagnosticClinicManagerServer`.
- The installer carries the updated administrator's guide in the server's `docs` folder.

## File and checksum (SHA-256)
```
24635C7E4D69A8F62693AFF77A364B35E71F1B10120A3DEFDB651A1ABD350068  DiagnosticClinicManager_Server_Setup_v1.3.4.exe  (39,440,520 bytes; deploy\installer_output)
```

## What was verified
* `tools\SecurityTests\06_test_installer_fallback.ps1`: **7 checks, 0 failed** - the installer script parses; `Wait-ServerHealthy` (taken out of the real script) reports a port that is open but breaks the handshake as NOT healthy and a healthy server as healthy; the "something is listening" test used to decide on the fallback works (and says so when nothing listens); the certificate-check callback is restored afterwards.
* The **published** server (version `1.3.4.0`) on a throw-away database: starts, first sign-in flagged "must change", an administrator call before the change is refused (403). The server program itself is unchanged from 1.3.3 (the security test scripts were not re-run).
* **Not** verified: a full run of the installer with the real fallback (Windows cannot be made to refuse a certificate key on the development PC), and an upgrade of a real server with this setup. The first real proof is a PC that behaves like the clinic server.

## Compatibility numbers (`NasimXray.Shared\Compatibility.cs`) - unchanged
Required server 1.2.0 · Recommended server 1.3.3 · Oldest client 1.2.0. A 1.3.2 client shows no version note against server 1.3.4.

## Publishing recipe (when approved)
`git push origin master`; `gh release create server-v1.3.4 --target master --title "Server 1.3.4" --notes-file … --latest=false` (no file; `--latest` stays with `client-v1.3.2`), then `gh release upload server-v1.3.4 <installer>`; compare GitHub's asset digest with the SHA-256 above.
Never delete and recreate a tag that has a release. Checklist: `deploy\RELEASE_CHECKLIST.md`.
