# Release 1.2.1 — client `client-v1.2.1` only (server stays 1.2.0)

Published 2026-12-01. Client-only patch; no database or server change.

## Release notes text (for `client-v1.2.1`)

**Fixed**
- **Lists now update by themselves.** Exam Types, Referring Physicians, Patients, Exams, Invoices, Audit Log, Users, Custom Roles and Backup used to load only when you opened the tab, so a change made on another PC did not appear until you clicked another tab and came back. They now refresh every 10 to 30 seconds while the screen is open (the dashboard every 30 seconds). Your selected row and scroll position stay where they are, nothing happens while a menu or drop-down is open, and a refresh never shows an error pop-up.

**Notes**
- Client-only update. The server stays at 1.2.0; client 1.2.1 works with server 1.2.0.
- The built-in PDF guide mentions the automatic refresh.

## File and checksum (SHA-256)
```
3ae362076546227df587c729f9102feb4ab8c44cf66ce037b77cd405fa509118  DiagnosticClinicManager_Setup_v1.2.1.exe  (NasimXray.Client\installer_output)
```
