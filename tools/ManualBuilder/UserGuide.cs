using QuestPDF.Fluent;

// The English user guide for the people who work with the program every day (reception, technicians, radiologists,
// cashiers, supervisors). The administrator's installation guide is the other document built by this tool.
static class UserSections
{
    public static readonly (string Title, string Anchor)[] All =
    {
        ("1   Welcome", "u1"),
        ("2   Getting started", "u2"),
        ("3   Reception: patients and check-in", "u3"),
        ("4   Invoices, payments and printing", "u4"),
        ("5   Technicians: performing exams", "u5"),
        ("6   Radiologists: writing reports", "u6"),
        ("7   Dashboard and statistics", "u7"),
        ("8   Good habits", "u8"),
        ("9   If something goes wrong", "u9"),
        ("10  Quick reference", "u10"),
    };

    public static void Render(ColumnDescriptor col, string img, string version)
    {
        // ===================================================================================== 1
        Doc.H1(col, "Welcome", "u1", "1");
        Doc.P(col, "Diagnostic Clinic Manager keeps the clinic's daily work in one place: **patients**, the **exams** they have (X-ray, ultrasound, echocardiography and others), the **reports** the radiologist writes, and the **invoices and payments**. Everyone in the clinic signs in with their own user name, and the program shows each person only what their job needs.");
        Doc.P(col, "The program stores records and reports only. It does not store or show X-ray or ultrasound images; a picture can be added to a report when the radiologist wants it there.");

        Doc.H2(col, "1.1  The day of a patient, in short");
        Doc.Steps(col,
            "**Reception** checks the patient in: finds or registers the patient, chooses the exams, makes the invoice and takes the payment (chapter 3).",
            "The **technician** sees the exam waiting, clicks **Start**, performs the exam and clicks **Complete** (chapter 5).",
            "The **radiologist** opens the exam, writes the report and **finalizes** it (chapter 6).",
            "**Billing** can take a later payment, print a receipt or an invoice, and correct a mistake by voiding the invoice (chapter 4).");

        Doc.H2(col, "1.2  Who can do what");
        Doc.P(col, "Every user has a **role**. The usual roles are below; the clinic's administrator can also create custom roles, so your own list may differ a little. If you cannot see a button or a menu item, your role does not include it - ask the administrator.");
        Doc.Table(col, new[] { "Role", "Usually works with", "Can" }, new[]
        {
            new[] { "**Receptionist**", "Patients, check-in, exams, invoices, referring physicians", "Register patients and book exams; create invoices and take payments; give a discount or a free exam; keep the list of referring doctors." },
            new[] { "**Technician**", "Exams", "See patients, exams and reports; move an exam forward (Start, Complete)." },
            new[] { "**Radiologist**", "Exams and reports", "See patients and exams; write, finalize and amend reports." },
            new[] { "**Administrator**", "Everything", "All of the above, plus users, roles, prices (exam types), clinic details, backups and the audit log. The administrator's own guide covers the set-up." },
        }, new[] { 1.5f, 2.6f, 4.4f });
        Doc.Note(col, "Voiding an invoice and discounts",
            "Two sensitive actions have their own permission: **voiding an invoice** (undoing it and refunding the patient) and **giving a discount**. Administrators have both; receptionists have the discount by default.", "info");

        // ===================================================================================== 2
        Doc.H1(col, "Getting started", "u2", "2");

        Doc.H2(col, "2.1  Signing in");
        Doc.Block(col, c =>
        {
            Doc.P(c, "Start the program from the desktop icon. Type your **Username** and **Password**, then click **Sign In** (or press Enter). The server the PC is connected to and the version of the program are shown at the bottom of the window.");
            Doc.Picture(c, img, "01_login.png", "The sign-in screen", 30);
        });
        Doc.Bullets(col,
            "The first time you sign in, or after the administrator resets your password, the program asks you to **choose a new password** before you continue.",
            "After **5 wrong passwords in a row** the program blocks sign-in **from that PC for 15 minutes** (the message says *Too many failed sign-in attempts from this PC*). Wait, try again from another PC, or ask the administrator to click **Unlock** for you.",
            "The **Server Settings** button is for the administrator. You should not need it.");

        Doc.H2(col, "2.2  The yellow and red notes on the sign-in screen");
        Doc.P(col, "The program and the server are updated separately, so one can be a little ahead of the other. Each time you sign in the program compares the two and, if they do not fit together, tells you in a coloured box:");
        Doc.Table(col, new[] { "Note", "What it means", "What to do" }, new[]
        {
            new[] { "**Yellow**: \"The server is on version ... Some new features will not work until the server is updated\"", "The server is a little older than this program. Everything keeps working; only the newest features may not.", "Sign in as usual. Tell the administrator so the server can be updated." },
            new[] { "**Red**: \"This PC cannot work with the server ... The server must be updated first\"", "The server is too old for this program. Sign-in is switched off so that nothing is saved wrongly.", "Tell the administrator. Do not try to work around it; sign in again after the server is updated." },
            new[] { "**Red**: \"The server needs this program to be version ... or newer\"", "This PC's program is too old for the server.", "Click **Check for updates** in the red box and install the update; ask the administrator if it does not offer one." },
        }, new[] { 2.8f, 3.2f, 3f });
        Doc.Pictures(col, img, new[]
        {
            ("18_login_yellow.png", "A yellow note: sign-in still works"),
            ("19_login_red.png", "A red note: sign-in is switched off until the server (or this PC) is updated"),
        }, 38);

        Doc.H2(col, "2.3  The main window");
        Doc.Picture(col, img, "03_main.png", "The main window: the menu (sidebar) on the left, your name above it, small icons and Sign Out at the bottom", 90);
        Doc.P(col, "The **sidebar** lists the parts of the program. It shows only what your role may use.");
        Doc.Table(col, new[] { "Sidebar item", "What it is for" }, new[]
        {
            new[] { "**Dashboard**", "Today's numbers and the work queues. Click a queue to open it." },
            new[] { "**+ New Check-in**", "Register a visit: patient, exams, invoice and payment in one window (reception)." },
            new[] { "**Exams**", "The register of all exams and their progress (technicians and radiologists work here)." },
            new[] { "**Statistics**", "Counts and income for a period; can be exported to Excel." },
            new[] { "**Patients**", "Find and open patients." },
            new[] { "**Invoices**", "All invoices; take payments, print, void." },
            new[] { "**Receipt Printing**", "Choose this PC's receipt printer (people who may see billing)." },
            new[] { "**Exam Types, Referring Physicians**", "The price list and the doctors who refer patients." },
            new[] { "**Users, Custom Roles, Audit Log, Backup & Restore, Clinic Settings**", "Administration (administrators)." },
        }, new[] { 2.6f, 5.4f });

        Doc.H2(col, "2.4  The small icons at the bottom of the sidebar");
        Doc.Table(col, new[] { "Icon", "What it does" }, new[]
        {
            new[] { "**Calendar**", "Switches the dates between the **Gregorian** and the **Shamsi** calendar." },
            new[] { "**Globe**", "Switches the program between **English** and **Dari** (دری). Dari is written right-to-left." },
            new[] { "**Key**", "**Change your password** (see 2.5)." },
            new[] { "**Book**", "Opens the guide." },
            new[] { "**Circular arrow**", "**Check for updates** (see 2.7)." },
        }, new[] { 2f, 6f });
        Doc.P(col, "Hold the mouse over an icon to see its name. Your choice of language and calendar is remembered on this PC. **Sign Out** is the button below the icons.");

        Doc.H2(col, "2.5  Changing your password");
        Doc.Steps(col,
            "Click the **key icon**.",
            "Type your **Current Password**, then the **New Password** twice (**Confirm New Password**).",
            "Click **Change Password**. A good password has **at least 8 characters**, is not the same as your user name or your old password, is not an obvious one such as *12345678* or *password1*, and is not shared with anyone.");

        Doc.H2(col, "2.6  Locking and signing out");
        Doc.Bullets(col,
            "After **10 minutes without using the mouse or keyboard** the program locks itself and shows **Session Locked**. Type your password and click **Unlock** to continue where you were, or choose **Sign Out Instead**.",
            "Always click **Sign Out** when you leave the PC for longer than a moment. Everything you do is recorded under your name.");

        Doc.H2(col, "2.7  Updates");
        Doc.P(col, "When a newer version is available, an **Update Available** window opens when the program starts. It shows what is new. **Later** closes it; **Update Now** downloads the installer, closes the program and starts the installation. You can also click the circular-arrow icon at any time.");
        Doc.Note(col, "\"Update Now\" is switched off",
            "If the window says that the update **needs the server to be on a newer version**, the server has not been updated yet. Leave it for now and tell the administrator; the update becomes available as soon as the server is updated.", "warn");

        Doc.H2(col, "2.8  Lists update by themselves");
        Doc.P(col, "The lists (exams, patients, invoices and so on) refresh every few seconds while they are open, so work done on another PC appears without any action from you. Nothing refreshes while a menu is open or while you are dragging something. The **Exams** screen also has a **Refresh** button.");

        // ===================================================================================== 3
        Doc.H1(col, "Reception: patients and check-in", "u3", "3");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "3.1  Finding a patient", 0);
            Doc.Picture(c, img, "11_patients.png", "The Patients list: search at the top, one row per patient, an Open button on each row", 92);
        });
        Doc.Steps(col,
            "Click **Patients** in the sidebar.",
            "Type part of the **name**, the **patient code** or the **phone number** in the search box. The list narrows as you type.",
            "Click **Open** (or double-click the row) to see the patient's exams and invoices.");
        Doc.P(col, "Every patient gets a **patient code** automatically, for example `P-00239`. The list also shows how many exams the patient has had and the date of the last visit.");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "3.2  Registering a new patient", 0);
            Doc.Picture(c, img, "12_new_patient.png", "The New Patient window", 44);
        });
        Doc.Steps(col,
            "Click **+ New Patient** (in the Patients list) - or **+ New patient** inside a check-in.",
            "Type the **Full Name** (required). Fill in the **date of birth**, **sex**, **phone number** and **address** if you have them; the date of birth gives the age printed on reports.",
            "Click **Save**.");
        Doc.Note(col, "Avoid duplicates",
            "Always search before you register. During a check-in the program also warns you in yellow if a patient with the **same name or phone number** already exists - use **Use this patient** instead of creating a second record.", "warn");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "3.3  Checking a patient in", 0);
            Doc.Picture(c, img, "07_checkin.png", "New Check-in: 1. Patient, 2. Exams, 3. Billing and payment", 68);
        });
        Doc.P(col, "**+ New Check-in** is the quickest way to register a visit. Everything is on one screen, in three parts.");
        Doc.Steps(col,
            "Click **+ New Check-in**. In **1. Patient** search for the patient by name, patient ID or phone number, or click **+ New patient**. Click **Change** or **Back to search** if you picked the wrong one.",
            "In **2. Exams** use **Find exam** to search the clinic's price list and add every exam the patient needs. Choose the **referring physician** if the patient was sent by a doctor.",
            "In **3. Billing & payment** keep **Create an invoice for these exams** ticked. Type the **Amount received now** (or click **Full amount**) and choose how it was paid (cash, card or other). The screen shows the **Total** and the **Balance after payment**.",
            "Click **Check in**.");
        Doc.P(col, "The **Check-in complete** screen shows the invoice number with **Total**, **Paid** and **Balance**, and three buttons: **Print receipt** (see 4.3), **Open patient** and **Next check-in**. The exams now wait in the technician's queue.");
        Doc.Bullets(col,
            "A patient may pay part of the amount now and the rest later; the invoice then stays **Partially Paid** (see 4.2).",
            "Leave **Create an invoice** unticked only if the exams must be invoiced later; they then appear under **Needs billing** in the Exams register.");

        Doc.H2(col, "3.4  Adding an exam or an invoice later");
        Doc.P(col, "Open the patient (see 3.1). The window lists the patient's exams and has two buttons at the top:");
        Doc.Bullets(col,
            "**+ New Exam Order** books another exam: choose the **Exam Type**, optionally the **Referring Physician**, and click **Create**.",
            "**+ New Invoice** makes an invoice for exams that are not invoiced yet: tick the exams to include and click **Create Invoice**.");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "3.5  Discounts and free exams", 0);
            Doc.Picture(c, img, "14_discount.png", "Discount / free exam: the charge, and the reason", 40);
        });
        Doc.P(col, "A receptionist may lower what a patient pays for an exam, or make it free. This must be done **before the exam is invoiced**.");
        Doc.Steps(col,
            "In a check-in, change the exam's **Charge**: lower than the list price is a discount, **0** (or the **Free** button) is a free exam. Later, use the **Discount** button on the exam in the patient's window.",
            "Type the **reason** - it is required whenever the charge is below the list price.",
            "Click **Save**. To undo it, open the same window and click **Remove discount**.");
        Doc.P(col, "Every discount is recorded with your name and the reason, and appears in the statistics and the audit log.");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "3.6  Cancelling an exam", 0);
            Doc.Picture(c, img, "15_cancel_exam.png", "Cancel exam: a reason is required", 40);
        });
        Doc.P(col, "In the **Exams** register click the **...** button at the end of the row and choose **Cancel exam**. Type the **reason** and click **Cancel exam** (or **Keep exam** to go back).");
        Doc.Bullets(col,
            "Only an exam that is **Pending** or **In Progress** can be cancelled. A cancelled exam **cannot be reopened, invoiced or reported**.",
            "An exam that is already on an invoice cannot be cancelled directly. **Void the invoice** first (see 4.4) and tick *Also cancel the exams on this invoice* if they will not be done.");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "3.7  Referring physicians", 0);
            Doc.Picture(c, img, "20_physicians.png", "Referring Physicians: the doctors who send patients to the clinic", 92);
        });
        Doc.P(col, "Open **Referring Physicians** to keep the list of doctors. Click **+ New Physician** to add one, or double-click a doctor to change the details: **name**, **clinic**, **phone**, **address** and whether the doctor is **active** (inactive doctors are no longer offered when booking exams).");
        Doc.Block(col, c =>
        {
            Doc.P(c, "To give a patient the doctor's details, select the doctor and click **Print**. A small menu asks where to print:");
            Doc.Bullets(c,
                "**Normal printer (A5 paper)** or **Normal printer (A6 paper)** - the Windows print window opens with that paper already chosen. The page shows the clinic's header and the doctor's name, clinic, phone and address.",
                "**Thermal printer (receipt)** - prints on this PC's receipt printer (see 4.3).");
            Doc.Picture(c, img, "17_physician_card.png", "The doctor's details as printed on A5 or A6 paper", 40);
        });

        // ===================================================================================== 4
        Doc.H1(col, "Invoices, payments and printing", "u4", "4");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "4.1  The invoice list", 0);
            Doc.Picture(c, img, "06_invoices.png", "Invoices with the totals of everything that matches the filters", 92);
        });
        Doc.Bullets(col,
            "**Search** by patient name, patient ID or invoice number, and filter by **status** (all, unpaid, partially paid, paid or voided).",
            "Each invoice is **Unpaid**, **Partially Paid**, **Paid** or **Voided**.",
            "The bar above the list shows **Total**, **Paid** and **Balance** for **all** invoices that match the filters, not only the page you see. Red means money still owed.",
            "**Export to Excel** saves the list as a spreadsheet. All amounts are in **AFN**.");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "4.2  Taking a payment", 0);
            Doc.Picture(c, img, "13_record_payment.png", "Record Payment: the amount, the method and the remaining balance", 40);
        });
        Doc.Steps(col,
            "Open the invoice (**Invoices**, then **Open**).",
            "Click **Record Payment**. The window shows the **Remaining balance**.",
            "Type the **Amount**, choose the **Payment Method** (cash, card or other) and click **Record**.");
        Doc.P(col, "The invoice lists every payment with the date, the method and **who received it**. When the balance is zero it shows *This invoice is fully paid* and the button disappears. You cannot record more than the balance.");

        Doc.H2(col, "4.3  Printing receipts and invoices");
        Doc.P(col, "**Print Receipt** (inside an invoice) and **Print receipt** (after a check-in) open a small menu. Choose where to print:");
        Doc.Table(col, new[] { "Choice", "Use it for", "What happens" }, new[]
        {
            new[] { "**Normal printer (A5 paper)**", "An ordinary office printer, half-A4 paper", "The Windows print window opens with **A5 portrait** already chosen; the invoice page is laid out for it." },
            new[] { "**Normal printer (A6 paper)**", "Small paper", "The same, with **A6** chosen and the page made smaller." },
            new[] { "**Thermal printer (receipt)**", "The roll printer at the desk", "Prints at once on this PC's receipt printer, using the settings in **Receipt Printing**." },
        }, new[] { 2.4f, 2.6f, 4f });
        Doc.Block(col, c =>
        {
            Doc.P(c, "On paper the invoice shows the clinic header, the patient and date, a table of the exams (price, discount and amount), the payments, the totals and a thank-you line:");
            Doc.Picture(c, img, "16_invoice_a5.png", "The invoice as printed on A5 paper", 54);
        });
        Doc.Bullets(col,
            "If the printer has no A5 or A6 paper, the print window opens on the printer's own paper - you can still change the paper size in that window.",
            "A very long invoice is shrunk so that it fits on one page.",
            "A **voided** invoice cannot be printed as a receipt.",
            "The thermal printer is chosen **once per PC**: open **Receipt Printing**, choose the printer and the paper width (58 or 80 mm), check the preview, click **Test print** and **Save**. If no printer has been chosen, the program tells you so.");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "4.4  Correcting a mistake: voiding an invoice", 0);
            Doc.Picture(c, img, "10_void_invoice.png", "Void invoice: the reason, how to refund, and whether to cancel the exams too", 50);
        });
        Doc.P(col, "An invoice cannot be edited or deleted. If it was made by mistake, or the patient did not have the exam, it can be **voided** - only by people who have the **VoidInvoice** permission (administrators by default).");
        Doc.Steps(col,
            "Open the invoice and click **Void invoice**.",
            "Write the **reason** (required).",
            "If the patient had paid, choose how the money goes back: **the same way it was paid** (cash back as cash, card back as card) or one method.",
            "Tick **Also cancel the exams on this invoice** if the exams will not be done. Only exams that are still Pending or In Progress are cancelled.",
            "Click **Void invoice**.");
        Doc.P(col, "The invoice stays in the list marked **Voided**, with who, when and why, and the refund is shown on it as a red negative payment. It no longer counts in the totals. Exams that were not cancelled go back to **Needs billing**, so they can be invoiced again.");

        Doc.H2(col, "4.5  At the end of the day");
        Doc.Bullets(col,
            "The **Dashboard** shows **Collected today**, with a bar splitting it by payment method, and **Refunded today**.",
            "**Statistics** can show the money **collected by each staff member** for any period - useful for closing the cash drawer.",
            "Cash and card are listed separately, so the cash in the drawer can be compared with the cash received.");

        // ===================================================================================== 5
        Doc.H1(col, "Technicians: performing exams", "u5", "5");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "5.1  The Exams register", 0);
            Doc.Picture(c, img, "05_exams.png", "The Exams register: queues and filters on top, the workflow buttons on each row", 92);
        });
        Doc.P(col, "**Exams** is the list of all exams. A technician's list opens on **Waiting for technician**, a radiologist's on **Waiting for report**. The **queue buttons** at the top show how many exams are waiting and filter the list with one click:");
        Doc.Table(col, new[] { "Queue", "Shows" }, new[]
        {
            new[] { "**Waiting for technician**", "Booked exams nobody has started yet" },
            new[] { "**In progress**", "Exams being performed now" },
            new[] { "**Waiting for report**", "Completed exams without a final report" },
            new[] { "**Needs billing**", "Exams not on an invoice yet" },
            new[] { "**Unpaid**", "Exams whose invoice is not fully paid" },
        }, new[] { 2.6f, 5.4f });
        Doc.P(col, "You can also search (patient name, patient ID, phone or exam number) and filter by **period** (Today, Yesterday, This week, This month, All time or a custom range), **exam type**, **modality**, **status**, **referring physician** and **billing**. **Reset** clears all filters.");

        Doc.H2(col, "5.2  The steps of an exam");
        Doc.Table(col, new[] { "Status", "Meaning", "Button on the row" }, new[]
        {
            new[] { "**Pending**", "Booked, waiting for the technician", "**Start**" },
            new[] { "**In Progress**", "Being performed", "**Complete**" },
            new[] { "**Completed**", "Done, waiting for the report", "**Reopen** (if it was completed by mistake)" },
            new[] { "**Reported**", "The report is finalized", "-" },
            new[] { "**Cancelled**", "Cancelled with a reason", "-" },
        }, new[] { 1.6f, 3.4f, 3f });
        Doc.Steps(col,
            "Find the patient's exam (the list is newest first). Check the name and the exam type with the patient.",
            "Click **Start**. The status changes to **In Progress**.",
            "When the exam is done click **Complete**. The program records **who performed it** and when.");
        Doc.Bullets(col,
            "**Reopen** puts a completed exam back to **In Progress** and clears the *Performed by* record; the program asks you to confirm.",
            "The **...** button at the end of the row opens **Report**, **Patient**, **Discount** and **Cancel exam** (see 3.5 and 3.6). Double-clicking a row opens the patient.",
            "**Export to Excel** saves the filtered list.");

        // ===================================================================================== 6
        Doc.H1(col, "Radiologists: writing reports", "u6", "6");

        Doc.Block(col, c =>
        {
            Doc.H2(c, "6.1  Opening a report", 0);
            Doc.P(c, "In the **Exams** register (your list opens on **Waiting for report**) click **...** at the end of the row and choose **Report**. From a patient's window use the **Report** button next to the exam. The report window works like a word processor on an A4 page.");
            Doc.Picture(c, img, "08_report_editor.png", "The report window: the tabs and tools on top, the page below", 92);
        });
        Doc.P(col, "The **patient and exam details** at the top (name, ID, age, sex, exam date and type, referring physician, exam number), the clinic's **letterhead** and the **page numbers** are added automatically from the records. You only write the body. If the exam type has **measurement fields**, the values entered for it are printed in a **Measurements** table under the patient details.");

        Doc.H2(col, "6.2  Writing");
        Doc.Bullets(col,
            "**Templates** (Home tab): start from a ready text for radiology, X-ray, ultrasound or echocardiography, in English or Dari, or from your own. A radiologist can change a built-in template to the clinic's own wording with **Customize built-in templates...**. Patient details are never stored in a template.",
            "**Formatting**: font, size, bold, italic, underline, colour, lists, alignment, line and paragraph spacing, undo and redo, find and replace.",
            "**Dari text**: use the **Ltr / Rtl** buttons to set the direction of a paragraph (Dari is right-to-left).",
            "**Tables, page breaks and lines** are on the **Insert** tab; margins and portrait / landscape are on the **Page layout** tab.",
            "A **draft is saved automatically every 30 seconds**. **Save Draft** saves it at once.");

        Doc.H2(col, "6.3  Adding a picture");
        Doc.Steps(col,
            "On the **Insert** tab click **Picture...**, **paste** an image (Ctrl+V) or **drag** a picture file into the report. A report can hold up to **30 pictures**; large ones are reduced automatically.",
            "**Click** the picture to select it. Drag a **corner handle** to resize it.",
            "Use **Picture position** to place it: left, centre or right, **wrap the text** around it, or give it its **own line**; **Caption** adds a caption.",
            "Use the **rotate**, **flip** and **Crop** buttons to straighten or trim it (scanned films are often sideways).");
        Doc.Note(col, "Crop, rotate, flip and resize cannot be undone",
            "**Ctrl+Z does not bring back** a cropped, rotated, flipped or resized picture. Keep the original file. Moving a picture, wrapping and deleting can be undone.", "warn");

        Doc.H2(col, "6.4  Finishing the report");
        Doc.Table(col, new[] { "Button", "What it does" }, new[]
        {
            new[] { "**Save Draft**", "Saves your work. The report stays editable." },
            new[] { "**Finalize**", "Makes the report final and **read-only**; the exam becomes **Reported**. The program asks you to confirm." },
            new[] { "**Amend**", "Needed to change a finalized report. It asks for a **reason**; the original wording is kept." },
            new[] { "**Amendment History**", "Shows the earlier versions with who changed them and why." },
            new[] { "**Print / Export PDF**", "Opens a preview of the real pages first; from there you print, or save a PDF." },
        }, new[] { 2.6f, 5.4f });
        Doc.Bullets(col,
            "A finalized report shows a banner: *This report is finalized and read-only. Use Amend to make a change.*",
            "The PDF is made of page pictures, so its text cannot be selected or copied.",
            "If the clinic prints on **pre-printed letterhead paper**, set **Print on** to *Pre-printed letterhead paper* on the **Page layout** tab and use **Paper setup...** and **Test print...** (this setting belongs to each PC).");

        // ===================================================================================== 7
        Doc.H1(col, "Dashboard and statistics", "u7", "7");
        Doc.H2(col, "7.1  The dashboard");
        Doc.P(col, "**Dashboard** is meant for a quick look during the day (it is shown to people who may see exams):");
        Doc.Bullets(col,
            "**Today**: exams, patients and new patients today.",
            "**Work queues**: the same queues as in the Exams register - click one to open it.",
            "**Money** (people who may see billing): collected today, refunded today, outstanding balance of all invoices, and a bar showing cash, card and other.",
            "**Exams by type** and **by status** for today. Free and discounted exams are counted separately.");
        Doc.H2(col, "7.2  Statistics");
        Doc.P(col, "**Statistics** answers questions about a **period** (a preset such as *Today*, *Last 30 days* or *This year*, or your own dates): how many exams and patients, billed value, what was collected, and breakdowns **by exam type, modality, referring physician and day**, **payments by staff member** and **discounts by staff member**. **Export to Excel** saves everything.");
        Doc.Note(col, "How the numbers are counted",
            "Exam counts exclude cancelled exams. *Billed value* is what invoiced exams were charged (the booked price minus any discount); *Collected* is the money actually received in the period.", "info");

        // ===================================================================================== 8
        Doc.H1(col, "Good habits", "u8", "8");
        Doc.Bullets(col,
            "**Use your own account** and never share your password. The audit log records who did what, and it only helps if everyone signs in as themselves.",
            "**Sign out** when you leave, even for a few minutes, and never leave a patient's report open on an unattended screen.",
            "**Search before you register** a patient, and check the **name and patient ID** with the patient before starting an exam or writing a report.",
            "**Write a real reason** for every discount, cancellation and void. These reasons are what a supervisor reads later.",
            "**Check the amount** and the payment method before you click Record. A payment cannot be deleted; a mistake is corrected by the administrator or by voiding the invoice.",
            "**Finalize** a report only when you have re-read it; later changes need an amendment with a reason.",
            "**Tell the administrator** about yellow or red notes at sign-in, an update that is switched off, or anything that looks wrong. Do not try to fix settings yourself.");

        // ===================================================================================== 9
        Doc.H1(col, "If something goes wrong", "u9", "9");
        Doc.Table(col, new[] { "Problem", "What to do" }, new[]
        {
            new[] { "I cannot sign in: *wrong user name or password*", "Check Caps Lock and the language of the keyboard. After 5 wrong tries sign-in is blocked from that PC for 15 minutes: wait, try another PC, or ask the administrator to click **Unlock** (and to set a new password if you have forgotten it)." },
            new[] { "A red note says the server or this PC must be updated", "See 2.2. Tell the administrator, or install the update if the note offers **Check for updates**." },
            new[] { "*Your session has expired. Please sign in again*", "Sign in again. Work that was not saved (for example an unsaved report) may need to be repeated - use **Save Draft** often." },
            new[] { "The program cannot connect to the server", "Check that the server PC is on and that this PC is on the clinic network, then try again. If it still fails, tell the administrator." },
            new[] { "I cannot find a patient", "Try fewer letters, or search by phone number or patient code. The name may have been written differently - check for duplicates (see 3.2)." },
            new[] { "I cannot cancel an exam", "An exam that is on an invoice must be freed first by **voiding the invoice** (see 4.4). Only Pending or In Progress exams can be cancelled." },
            new[] { "I cannot change a discount", "A discount can only be set or removed **before the exam is invoiced**." },
            new[] { "The report cannot be edited", "It has been **finalized**. Use **Amend** and give a reason." },
            new[] { "*No receipt printer has been chosen on this PC*", "Open **Receipt Printing**, choose the printer and click **Save** (see 4.3)." },
            new[] { "The receipt does not print", "Check that the printer is on, has paper and is connected. If it prints but does not cut, the administrator can change the *Cut the paper* option in Receipt Printing." },
            new[] { "A5 / A6 comes out on the wrong paper", "In the Windows print window choose the paper size and the tray before you print. If the printer has no such paper, load it or use the other size." },
            new[] { "A list is not up to date", "Lists refresh by themselves (see 2.8). On the Exams screen you can also click **Refresh**." },
            new[] { "Dari text appears in the wrong direction", "In the report window select the paragraph and click **Rtl**." },
            new[] { "**Update Now** is switched off", "The update needs a newer server. Tell the administrator and try again after the server is updated." },
        }, new[] { 3f, 5.5f });

        // ===================================================================================== 10
        Doc.H1(col, "Quick reference", "u10", "10");
        Doc.H2(col, "10.1  Where do I do ...?");
        Doc.Table(col, new[] { "I want to ...", "Go to" }, new[]
        {
            new[] { "register a visit", "**+ New Check-in**" },
            new[] { "find a patient or add an exam to one", "**Patients**, then **Open**, then **+ New Exam Order**" },
            new[] { "give a discount or a free exam", "In the check-in, change the exam's **Charge**; later the **Discount** button on the exam" },
            new[] { "start or finish an exam", "**Exams**: **Start**, then **Complete**" },
            new[] { "write or finalize a report", "**Exams**, **...**, **Report**" },
            new[] { "take a payment", "**Invoices**, **Open**, **Record Payment**" },
            new[] { "print a receipt or an invoice", "In the invoice or after the check-in: **Print receipt** and choose the printer" },
            new[] { "undo an invoice", "**Invoices**, **Open**, **Void invoice**" },
            new[] { "print a doctor's details", "**Referring Physicians**, select the doctor, **Print**" },
            new[] { "see today's figures", "**Dashboard**" },
            new[] { "see figures for a period or export to Excel", "**Statistics**, **Export to Excel**" },
            new[] { "change my password", "The **key** icon in the sidebar" },
        }, new[] { 3.5f, 5f });

        Doc.H2(col, "10.2  Statuses");
        Doc.Table(col, new[] { "Exam", "Invoice" }, new[]
        {
            new[] { "**Pending** - booked", "**Unpaid** - nothing received yet" },
            new[] { "**In Progress** - being performed", "**Partially Paid** - part received, a balance remains" },
            new[] { "**Completed** - done, waiting for the report", "**Paid** - nothing left to pay" },
            new[] { "**Reported** - report finalized", "**Voided** - cancelled, with a record of who, when and why" },
            new[] { "**Cancelled** - cancelled with a reason", "" },
        }, new[] { 4f, 4f });

        Doc.H2(col, "10.3  Words used in the program");
        Doc.Table(col, new[] { "Word", "Meaning" }, new[]
        {
            new[] { "**Check-in**", "Registering a visit: patient, exams, invoice and first payment." },
            new[] { "**Exam / exam order**", "One examination booked for a patient, with its own number such as `E-000041`." },
            new[] { "**Modality**", "The kind of exam: X-ray, ultrasound, echo and so on." },
            new[] { "**Referring physician**", "The doctor who sent the patient to the clinic." },
            new[] { "**Finalize / Amend**", "Make a report final; change it afterwards with a recorded reason." },
            new[] { "**Void**", "Cancel an invoice after it was issued, and refund what was paid." },
            new[] { "**AFN**", "Afghani, the currency used for all amounts." },
            new[] { "**Audit log**", "The record of important actions: who, what and when (administrators read it)." },
        }, new[] { 2.4f, 6f });
        Doc.Note(col, "Need more help?",
            "Ask your administrator. The administrator's **Installation and Configuration Guide** explains the set-up, the backups, the updates and the troubleshooting of the whole system.", "info");
    }
}
