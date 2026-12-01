# Release 1.3.1 — client `client-v1.3.1` and server `server-v1.3.1`

PUBLISHED 2026-12-01 (`git push` b63bf78..2515ed7; releases `server-v1.3.1` then `client-v1.3.1`, non-draft, installers attached in a second step; GitHub asset digests equal the SHA-256 values below). Update the **server first**, then the clients.
This is the first release with the client/server compatibility check, so it needs the usual order: PCs still on 1.3.0 do not have the check.

## Release notes text (for `client-v1.3.1`)

**New**
- **The programs now check each other.** When someone signs in, the program compares its version with the server's. If the server is too old, the sign-in screen says so and waits until the server is updated. If the server is only a little older, a yellow note warns that some new features will not work yet, and signing in still works. If the server needs a newer program than the one on the PC, the screen tells the user to update the PC and offers *Check for updates*.
- **Updates wait for the server.** A client release can say which server version it needs; its *Update now* button stays switched off, with an explanation, until the server has been updated.
- **A new A5 / A6 invoice page.** Clinic header, a boxed patient and date block, a proper items table (exam, exam number, price, discount, amount), payments and totals, and the thank-you line. The thermal receipt is unchanged.

**Notes**
- Until the server is updated to 1.3.1, a 1.3.1 PC shows the yellow note at sign-in (everything still works).
- The built-in PDF guide explains the check in the "Updates" chapter.

## Release notes text (for `server-v1.3.1`)
Server for Diagnostic Clinic Manager 1.3.1. The server now reports its version and the oldest program version it works with, so the programs on the clinic PCs can tell when one side needs updating. No database change. Install it on the server PC before updating the client PCs.

## Files and checksums (SHA-256)
```
A5F6D745004CF7E93B5256060B844FC7BCAC01EF198EE1D1FA9F3B97A79B273D  DiagnosticClinicManager_Setup_v1.3.1.exe  (59,905,509 bytes; NasimXray.Client\installer_output)
386497BC895A21CF36430D3AFD3CC9F2C14DA2D5C34BB25154166EAB855733E9  DiagnosticClinicManager_Server_Setup_v1.3.1.exe  (38,368,847 bytes; deploy\installer_output)
```

## Compatibility numbers in this build (`NasimXray.Shared\Compatibility.cs`)
Required server 1.2.0 · Recommended server 1.3.1 · Oldest client 1.2.0. No `Requires server:` line in the client notes (the 1.3.1 client works with a 1.3.0 server; it only warns).

## Publishing recipe (when approved)
`git push origin master`; `gh release create server-v1.3.1 --target master --title "Server 1.3.1" --notes-file …` (no file), then `gh release upload server-v1.3.1 <server installer>`; same for `client-v1.3.1` ("Client 1.3.1", `--latest`); compare GitHub's asset digests with the SHA-256 values above. Never delete and recreate a tag that has a release. Checklist: `deploy\RELEASE_CHECKLIST.md`.
