# Release 1.2.0 — client `client-v1.2.0` and server `server-v1.2.0`

Prepared 2026-12-01 (NOT yet published). Update the **server first**, then the client PCs.

## Client 1.2.0 (release notes text for `client-v1.2.0`)

**New**
- **Report editor**: write reports like in a word processor — fonts, lists, tables, templates (built-in templates can be customized by radiologists), find and replace, page preview and PDF export, auto-save every 30 seconds.
- **Pictures in reports**: insert, paste or drag in pictures; resize by dragging a corner; align, own line, caption, **wrap text around a picture**, rotate / flip, **crop**, move with the arrow keys. Ctrl+Z restores a deleted picture.
- **Pre-printed letterhead paper**: print only the report text inside the clear area of your own letterhead paper.
- **Receipt printing** on a thermal printer (58 / 80 mm), set up per PC, with a live preview and a test print.
- **Void invoice with refunds**: cancel an invoice made by mistake — the invoice stays on record as *Voided*, what the patient paid is refunded and recorded, and the exams go back to "needs billing" (or are cancelled in the same step). Dashboard and statistics show **Refunded**. Needs the new *VoidInvoice* permission (administrators have it; tick it in Custom Roles for others).
- The built-in PDF guide has new chapters on all of the above.

**Notes**
- Needs server 1.2.0 or newer.
- Crop, rotate, flip and resize of a picture are permanent and not undone by Ctrl+Z.

## Server 1.2.0 (release notes text for `server-v1.2.0`)
- Stores the new report format (tables, pictures, text wrapping), report templates and voided invoices / refunds.
- **Database upgrade by itself** (three additive migrations: `AddReportEditor`, `AddBuiltInTemplateOverrides`, `AddInvoiceVoid`); the setup takes a safety backup first.
- Run the setup on top of the existing installation; settings, passwords and certificate are kept.

## Files and checksums (SHA-256)
```
706c6df1b50d417d0de90875b3bab4575802215b71520e53e21a15a19ee5cddc  DiagnosticClinicManager_Setup_v1.2.0.exe          (NasimXray.Client\installer_output)
401c2e65fc85290e8cf1005b544caeef1fdbb5f8a0c8e0928f159a07b3085895  DiagnosticClinicManager_Server_Setup_v1.2.0.exe   (deploy\installer_output)
```

## Publishing recipe (only after the owner says "publish")
1. `git push origin master`
2. `gh release create server-v1.2.0 --title "Server 1.2.0" --notes-file <server notes>` then `gh release upload server-v1.2.0 deploy\installer_output\DiagnosticClinicManager_Server_Setup_v1.2.0.exe`
3. `gh release create client-v1.2.0 --title "Client 1.2.0" --notes-file <client notes>` then `gh release upload client-v1.2.0 NasimXray.Client\installer_output\DiagnosticClinicManager_Setup_v1.2.0.exe`
4. Verify the SHA-256 of the downloaded assets. Never delete + recreate a tag that has a release (use `git tag -f`).
