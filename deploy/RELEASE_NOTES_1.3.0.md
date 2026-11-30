# Release 1.3.0 — client `client-v1.3.0` and server `server-v1.3.0`

PUBLISHED 2026-12-01 (`git push` b63bf78; releases `server-v1.3.0` then `client-v1.3.0`, non-draft, installers attached in a second step; GitHub asset digests equal the SHA-256 values below). Update the **server first**, then the clients (the new client needs the new server).

## Release notes text (for `client-v1.3.0`)

**New**
- **Choose the printer.** *Print receipt* on an invoice now offers **Normal printer (A5 paper)**, **Normal printer (A6 paper)** or **Thermal printer (receipt)**. The paper versions open the Windows print window with that paper already chosen and print the clinic header and the invoice with no border; a long invoice is shrunk to fit one page. The thermal option works as before (Receipt Printing settings).
- **Referring physicians** now have an **Address**, and a **Print** button (same three choices) to hand a doctor's details to a patient.
- **Colours from the clinic's logo.** The header of reports (editor, preview, print), the PDF report, A5/A6 invoices and the physician card is drawn in the logo's colours; all other text stays black. Table lines and label backgrounds are light teal.
- **"My logo already includes the clinic name"** (Clinic Settings > Logo). When ticked, paper printouts show the logo larger and do not type the name again. The small receipt printer still prints the name as text.

**Fixed**
- The "Trusted certificate" text in Server Settings is no longer cut off.
- The buttons of several windows (New referring physician, patient, user, payment, discount and others) are always fully visible, whatever the screen scaling.

**Notes**
- The server update adds two database columns by itself (the doctor's address and the logo setting); the setup takes a safety backup first.
- The logo upload limit is still 300 KB (PNG or JPEG).
- Not tested on real printers yet: A5/A6 paper printing and the thermal physician print should be checked once at the clinic.

## Release notes text (for `server-v1.3.0`)
Server for Diagnostic Clinic Manager 1.3.0. Adds the referring physician **Address** and the clinic **logo includes name** setting (two small database changes, applied automatically after a safety backup). Install it on the server PC before updating the client PCs.

## Files and checksums (SHA-256)
```
581CFA296C90E00FE566562FB73D8A36EAE3F49484A205733167127B7BE6DB36  DiagnosticClinicManager_Setup_v1.3.0.exe  (59,879,005 bytes; NasimXray.Client\installer_output)
04F1121A4827692D3747CF8DFA6C50B82AC3782A6C9E97E05DAF1A4931B85579  DiagnosticClinicManager_Server_Setup_v1.3.0.exe  (38,360,711 bytes; deploy\installer_output)
```

## Publishing recipe (when approved)
`git push origin master`; then `gh release create server-v1.3.0 --target master --title "Server 1.3.0" --notes-file …` (no file), `gh release upload server-v1.3.0 <server installer>`; same for `client-v1.3.0` ("Client 1.3.0"); confirm GitHub's asset digests equal the SHA-256 values above. Never delete and recreate a tag that has a release.
