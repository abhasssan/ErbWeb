# NGO ERP – web app (Blazor, .NET 10, EF Core, MudBlazor)

Phases so far: login, projects (with currency and exchange rate), the master budget and quarterly sub-budgets,
suppliers, locations, users and roles, the fixed asset register with photos and a report, accounting
(chart of accounts, accounting settings, journal entries, and journal entries made from paid vouchers),
goods receipts, purchase requests and purchase orders, the approval inbox with signatures, advances and their settlement, and payment vouchers.
Database: SQL Server, database name **ERB6**.

## 1. Prepare the database

- **New database:** run `Database/ERB6_01_full_database.sql`, once. It creates ERB6 and every table, relation, view, trigger and the starter data,
  with all changes up to alter_14, plus alter_17, alter_18 and alter_19. **Run no alter script after it** except alter_15 and alter_16 (see below). Its last result must say `SUCCESS`; any `NOT COMPLETE` rows name what is missing.
  It changes nothing if ERB6 already has tables. For another database name, replace every `ERB6` in the file and in the connection string.
  Needs SQL Server 2016 SP1 or later and permission to create a database.
  Optional demo data: run `Database/ERB6_02_sample_data.sql` afterwards (nine users, one per role, all with the password `Demo@12345` and a signature image;
  three projects with budget lines, suppliers, locations and three fixed assets). Do not use the sample data on a live database.
  Without the sample data, set `Seed:AdminEmail` and `Seed:AdminPassword` in user secrets (section 3): the first run creates the administrator.
- Database already created from an earlier version of the script: run the alter scripts you have not run yet,
  in order: `alter_01` ... `alter_19` (`alter_09` only repairs hand-made sub-budget tables; see its header). Each is safe to run twice. Take a backup first.
  `alter_05` adds the chart of accounts, currencies and exchange rates, goods receipts and journal entries;
  `alter_06` adds the fixed asset register;
  `alter_07` adds the advance settlement (tables, the SE approval route, the Settlement journal entry type). After running it, generate the data model again (section 4);
  `alter_08` adds Budget group and Sub-activity to the budget lines, and the sub-budgets. The data model in this folder already includes it.
- Units and frequency (existing database): run `Database/upgrade_scripts/ngo_procurement_alter_11_units_frequency.sql` after `alter_10` (stock).
  Take a backup first. The script has `USE ERB6`; change the name there to run it on a copy. It is safe to run twice. Its last result lists old unit names that
  need linking on Administration > Units. The application needs this script before it can save or open these records.
- Access by location (existing database): run `Database/upgrade_scripts/ngo_procurement_alter_12_locations_access.sql` after `alter_11`.
  Take a backup first. The script has `USE ERB6`; change the name there to run it on a copy. It is safe to run twice. The application needs it to run at all
  (it reads the new columns and table). The location rule starts off; see "Access by location".
- Office on journal lines and branch cash boxes (existing database): run `Database/upgrade_scripts/ngo_procurement_alter_13_office_cash.sql` after `alter_12`.
  Take a backup first and run it when nobody is using the system. The script has `USE ERB6`; change the name there to run it on a copy. It is safe to run twice.
  It fills the office of existing journal lines from their voucher or settlement. The database protects the lines of posted entries (`TR_JEL_Protect`), so the script
  switches that one trigger off and on again inside a single transaction for this one-time fill; no amount is changed. Its last result must show
  `PostedLineProtection = ON`. The application needs this script to run.
- Supplier group and contact person position (existing database): run `Database/upgrade_scripts/ngo_procurement_alter_14_supplier_group_position.sql` after `alter_13`.
  Take a backup first. The script has `USE ERB6`; change the name there to run it on a copy. It is safe to run twice. It adds two empty, optional columns
  to `Suppliers` (`SupplierGroup`, `ContactPosition`). The application needs this script before it can open suppliers, purchase orders or vouchers.
- Budget line details (existing database): run `Database/upgrade_scripts/ngo_procurement_alter_17_budget_line_details.sql` after `alter_14`.
  Take a backup first. The script has `USE ERB6`; change the name there to run it on a copy. It is safe to run twice. It adds optional columns to `BudgetLines`
  (`LocationId`, `FundCode`, `Activity`, `UnitId`, `UnitQuantity`, `Duration`, `UnitCost`, `Note`) used by the Excel upload and shown on the master budget.
  The application needs this script to open budget lines.
- Saved column maps of the budget upload (existing database): run `Database/upgrade_scripts/ngo_procurement_alter_18_budget_import_formats.sql` after `alter_17`.
  Take a backup first. Safe to run twice. It adds the empty table `BudgetImportFormats` and the optional group levels
  `BudgetGroup2` and `BudgetGroup3` on `BudgetLines`. The upload and master budget pages need it to open.
- Over-budget mark on purchase requests (existing database): run `Database/upgrade_scripts/ngo_procurement_alter_19_over_budget_flag.sql` after `alter_18`.
  Take a backup first. Safe to run twice. It adds the optional column `OverBudgetNote` to `PurchaseDocuments`. A request that goes over the budget amount
  or the budgeted quantity is no longer blocked: it is saved with this note and shows "Over budget" to the approvers. Purchase orders and payments still check the budget.
  The purchasing pages need this script to open.
- Indicator tracking (existing **and** new database): run `Database/upgrade_scripts/ngo_procurement_alter_15_itt.sql`. It is the one alter script that is also
  needed after `ERB6_01_full_database.sql`. It only adds three tables, does not need `alter_14`, and is safe to run twice. Take a backup first. The script has `USE ERB6`;
  change the name there to run it on another database. Only the Indicator tracking pages need it.
- Budget transactions report (existing **and** new database): run `Database/upgrade_scripts/ngo_procurement_alter_16_budget_transactions.sql`, also after
  `ERB6_01_full_database.sql`. It only creates one view and is safe to run twice. The script has `USE ERB6`; change the name there to run it on another database.
  Only the Budget transactions page needs it.
- Budget transactions with accounts (existing **and** new database): run `Database/upgrade_scripts/ngo_procurement_alter_20_budget_transactions_accounts.sql`,
  also after `ERB6_01_full_database.sql`. It replaces the view of alter_16 (alter_16 is then not needed) and adds the journal entry, the debit and credit
  accounts, the source type, pay to, the voucher details and the open commitments (PRs and POs not yet on a voucher). It only creates one view and is safe
  to run twice. The script has `USE ERB6`; change the name there to run it on another database. The Budget transactions page needs it.
- Base currency: `AccountingSettings.BaseCurrency` (starter value USD). Change it in the table before you enter rates.

## 2. Install the tools

```
dotnet tool install --global dotnet-ef
```
You need the .NET 10 SDK.

## 3. Configure secrets (never commit these)

Run inside the project folder:

```
dotnet user-secrets set "ConnectionStrings:Erb" "Server=YOUR_SERVER;Database=ERB6;Trusted_Connection=True;TrustServerCertificate=True"
dotnet user-secrets set "Seed:AdminEmail" "admin@yourngo.org"
dotnet user-secrets set "Seed:AdminPassword" "choose-a-long-password"
```
The admin account is created on the first start, only if the Users table is empty.
After you have signed in and created real users, you can remove the two Seed secrets.

## 4. Generate the data model from the database

```
dotnet ef dbcontext scaffold "Name=ConnectionStrings:Erb" Microsoft.EntityFrameworkCore.SqlServer --context ErbDbContext --context-dir Data --output-dir Data/Entities --no-onconfiguring --force
```
This creates `Data/ErbDbContext.cs` (namespace ErbWeb.Data) and one class per table in
`Data/Entities` (namespace ErbWeb.Data.Entities). The pages and services expect exactly those names.
Run the command again whenever the schema changes.
A new scaffold names the class of the `Units` table `Unit`, but the code uses `UnitOfMeasure` (the `Units` set): remove the scaffolded class and its mapping.
After a new scaffold, delete the block that starts with "Sub-budgets" in `Data/ErbDbContext.Custom.cs`, because the scaffold then maps those tables itself.
If the scaffold adds navigation properties or one-to-one relationships for them, check them against that block first.
For access by location, `Data/ErbDbContext.Custom.cs` also maps `AccessSettings` and the link from `Users` to `Locations`. After a new scaffold,
remove those two parts if the scaffold maps them itself, and keep one `AccessSetting` class and one `AccessSettings` set.

## 5. Where uploaded files go

Asset photos and documents are saved as files, not in the database (the database keeps only the
relative path). `Storage:Mode` in `appsettings.json` chooses where:

- `Local` (default): the folder `Storage:UploadPath`; when empty it is `App_Data/uploads` next to the
  application. Back this folder up together with the database, and give the application account write access to it.
- `Ftp`: an FTP or FTPS server, configured under `Storage:Ftp`:

  | Setting | Meaning |
  |---|---|
  | `Host`, `Port` | Server name or IP, and port (21 for FTP / explicit FTPS, usually 990 for implicit FTPS) |
  | `Username`, `Password` | FTP account; it needs read, write, delete and create-folder rights under `RootFolder` |
  | `RootFolder` | Folder on the server that holds the uploads (created on first upload), e.g. `/erb-uploads` |
  | `Encryption` | `None` (plain FTP), `Explicit` or `Implicit` (FTPS). Use FTPS when the server supports it |
  | `ValidateCertificate` | `false` accepts a self-signed FTPS certificate |
  | `Passive` | `true` (passive mode) works through most firewalls |

  Do not put the password in `appsettings.json`. In development use user secrets:
  `dotnet user-secrets set "Storage:Ftp:Password" "..."`; on the server use the environment variable
  `Storage__Ftp__Password` (double underscores). Username and host can go the same way.

  Files uploaded before switching to FTP stay in the local folder and are still found there. To move them,
  copy the contents of the local upload folder into `RootFolder` on the FTP server, keeping the sub-folders.

## 6. Run

```
dotnet run
```
Open the address shown in the console and sign in with the seeded administrator.

## What is where

- `Services/AuthService.cs` – password check, lockout after 5 failed attempts (15 minutes), per-request check that the user is still active.
- `Services/MasterDataService.cs` – projects, master budget lines, suppliers, locations, roles.
- `Services/BudgetImportService.cs` and `BudgetImportExcel.cs` – the checks, saving, Excel reading and template of the budget line upload
  (screen: `Components/Pages/BudgetLineImport.razor`).
- `Services/SubBudgetService.cs` – sub-budgets: pull lines from the master budget, save, open, close, reopen, delete a draft.
- `Services/BudgetLookups.cs` – the sub-budget line lists and labels used on the document screens.
- `Services/BudgetPickerRules.cs` – what the budget line picker shows (filter, search, group headers).
  The screens are `Components/Shared/BudgetFilterBar.razor` and `BudgetLinePicker.razor`; their styles are in `wwwroot/app.css`.
- `Services/LocationAccess.cs` – the one set of rules for access by location, and the "MainOffice" policy for pages and downloads.
- `Services/LocationAdminService.cs` – the Location access page: review, fill blank locations, turn the rule on or off.
- `Services/Offices.cs` – the office on journal lines, and which cash box a cash payment or refund uses.
- `Services/OfficeReportService.cs` – the office expense report and the branch cash report, with their CSV files.
- `Services/UserService.cs` – users, password hashing, signature image, last-administrator guard.
- `Services/AssetService.cs` – asset register, photos and documents, asset report and its CSV file.
- `Services/AccountingService.cs` – chart of accounts, accounting settings, journal entries (draft, post, reverse) and the "Create journal entry" action for paid vouchers.
- `Services/ReceiptService.cs` – goods receipts: draft, receiver's signature (confirm), cancel, delivery note files; updates the order's received quantities.
- `Services/WorkflowService.cs` – the approval engine (PR, PO, PV, AD, SE): submit, approve and sign, return, reject, reassign, inbox, trail.
- `Services/PurchasingService.cs` – purchase requests and orders: save, submit, cancel, direct purchase, procurement details and bids.
- `Services/BudgetCommitments.cs` – the budget rules (what is committed when).
- `Services/AttachmentService.cs` – files attached to a request, order, payment voucher, advance or settlement.
- `Services/WorkflowAdminService.cs` – approval route templates: list, edit steps and roles, amount ranges, duplicate, switch on or off.
- `Services/AdvanceService.cs` – advances: save, submit, cancel (approval only, no budget effect).
- `Services/SettlementService.cs` – advance settlement: save, submit, cancel, close (records the refund, moves the budget).
- `Services/PaymentVoucherService.cs` – payment vouchers for orders and advances: save, submit, cancel, record the payment (moves the budget for orders).
- `Services/PaymentRules.cs` – what can still be paid on an order and when an order counts as paid or closed.
- `Services/FileStore.cs` – saves and serves uploaded files (JPG, PNG, WEBP, GIF, PDF; 10 MB; content is checked, not only the extension).
- `Components/Shared` – shared pieces (document and voucher editors, lists, approval trail, attachments).
- `Components/Pages` – one page per screen. Login is plain server-rendered HTML because it sets the cookie.
- Every save checks the RowVersion, so two people editing the same record cannot silently overwrite each other.
- Committed and spent amounts on budget lines are read-only in the pages; the approval workflow updates them (see "Purchasing and approvals").

## Who can do what

| Area | View | Edit |
|---|---|---|
| Projects, master budget, sub-budgets | everyone signed in | Administrator, Finance Officer |
| Asset register, asset report | everyone signed in | add, edit, upload photos: Administrator, Finance Officer, Procurement Officer; delete: Administrator, Finance Officer |
| Goods receipts | everyone signed in | anyone signed in creates a receipt (they are the receiver); only the receiver edits or deletes their draft; Administrator may also edit, delete and cancel a confirmed receipt |
| Chart of accounts | everyone signed in | Administrator, Finance Officer |
| Journal entries, paid vouchers, accounting settings | Administrator, Finance Officer | Administrator, Finance Officer (an entry must be posted by someone other than its preparer) |
| Office expenses, branch cash, journal datasheet | Administrator, Finance Officer | view and CSV only |
| Purchase requests | everyone signed in | anyone signed in prepares one; only its preparer (or Administrator) edits, deletes or cancels it; only the preparer submits it |
| Purchase orders | everyone signed in | prepare, edit, record a direct purchase: Administrator, Procurement Officer; cancel: its preparer or Administrator |
| Payment vouchers | Administrator, Finance Officer, Procurement Officer see all; anyone else sees vouchers they prepared or that were sent to them | prepare, edit, submit: Administrator, Finance Officer, Procurement Officer (edit and delete by the preparer or Administrator); record the payment and create the journal entry: Administrator, Finance Officer |
| Advances | Administrator, Finance Officer see all; anyone else sees their own or ones sent to them | anyone signed in asks for an advance for themselves; only the requester (or Administrator) edits, deletes or cancels it; only the requester submits it |
| Advance settlements | Administrator, Finance Officer see all; anyone else sees their own or ones sent to them | only the employee who received the advance starts, edits, submits and cancels its settlement; close and create the journal entry: Administrator, Finance Officer (never the requester) |
| Approval routes | Administrator | Administrator |
| Inbox, approval | the person a task is assigned to | whoever holds one of the step's roles |
| Suppliers | everyone signed in | Administrator, Finance Officer, Procurement Officer |
| Locations | everyone signed in | Administrator, Finance Officer, Procurement Officer (main office only); only an Administrator marks the main office |
| Location access | Administrator | Administrator |
| Users, roles | Administrator | Administrator |

The role names Administrator, Finance Officer and Procurement Officer are used by the code and are protected from renaming or deletion.
Administrator is for system administration only. The approval routes use Budget Approver, Project Manager and Admin Manager.
Each user has one role, so a person who administers and also approves needs two accounts.

Already have roles named Finance / Procurement in ERB6? Run `ngo_procurement_alter_04_roles.sql` to rename them.

## Access by location

With the location rule on, this applies **on top of** the table above.

- Each user has one location (Users page). Locations marked **Main office** (Locations page) have no limit for their users. Administrators have no limit.
- Everyone else works with their own location only: lists, single pages, attached files, downloads and the choices on the screens.
  People still see documents they made or asked for, and documents that were sent to them for approval, also after they move.
  Doing a job on a document (pay, close, record a purchase, receive goods, prepare a voucher, change an asset or stock) needs its location.
- A document belongs to one location. A request, advance or asset takes its creator's location; main office users may choose another.
  An order made from requests takes their location, and **one order serves one location**.
  Receipts, vouchers, settlements and files follow the order or advance. Stock follows the store, and a branch user has only their own store.
  "Received at" on a goods receipt does not control access. A blank location counts as the main office's.
- Approvers must work at the document's location or at a main office (administrators always may). Before turning the rule on, check that every
  approval step has such a person for every location that makes documents; otherwise submitting stops because nobody can take the step.
  Tasks that were already waiting stay with their person.
- **Budgets:** all budgets and sub-budgets are created and changed in the main office. Sub-budgets have no location: all offices can view and use all of them,
  so the system does not stop one office from choosing a sub-budget meant for another.
- **Shared setup** is for the main office only: projects, master budget and its Excel upload, chart of accounts, accounting settings, locations.
  Everyone can still view the chart of accounts; the accounting settings page opens only for the main office.
- **Budget report:** open to everyone signed in. The budget figures (approved, committed, spent, available) are for all offices together.
  A branch user also gets what their own office paid in the chosen period, by budget line and sub-budget: payment vouchers for orders and direct purchases
  (by payment date) and closed advance settlements (by closing date). Advances not yet settled are not included. For a branch user the spending by month,
  expense account and supplier counts their office's posted journal lines only. The CSV file follows the same rule.
- **Office reports:** branch finance officers read their own office's figures (see "Offices in the accounts and branch cash").
- **For the main office only:** paid vouchers, journal entry pages, accounting settings and finance reports (trial balance, income and expenditure,
  balance sheet, general ledger, cash and bank book).
- Budget checks, quantity totals, stock counts and document numbers always use all locations.

To turn it on: (1) mark the main office on the Locations page; (2) set each user's location on the Users page; (3) open Administration > Location access,
read the counts and notes, and use **Fill blank locations** if needed (check assets afterwards); (4) turn the rule on. It can be turned off again.
Turning it off does not undo filled locations. A change of the rule or of a user's location applies from the next action; the menu changes after the page is reloaded.

Two checks apply even when the rule is off: attached files and approval pages now open only for people whose role or involvement lets them see the document.

The sample data tools (`--sample-payments`, `--sample-stock`) are meant to be run with the rule off.

## Offices in the accounts and branch cash

- There is one set of books, kept by the main office. There are no accounts between offices. Branch finance officers do not post journal entries.
- **Office of a journal line:** blank means the main office. An entry made from a voucher or settlement takes the office of the order or advance;
  its cash line takes the office whose cash was used. A reversal copies the original. On a manual entry the main office chooses the office of each line.
- **Branch cash boxes:** each branch needs its own cash account (one per currency, or one account for each) under 1100 Cash and Bank.
  Bank transfer, cheque and mobile money accounts stay shared. The main office's cash is the Cash row with no branch.
  - Set up: (1) add the account in the chart of accounts under 1100; (2) Accounting settings > Cash, choose the branch, currency and account;
    (3) count the cash and post a manual journal entry for that amount into the box account. Choose the other account according to where the money
    came from (for money already booked in the main office cash account, credit that account), so it is not counted twice.
  - Money sent to a branch later is a manual journal entry by the main office (debit the branch cash account).
  - **When recording a cash payment or a cash refund**, choose whose cash. The default is the user's own office; a user limited to a branch can use only that
    branch's cash. The main office can pay from its own cash or a branch box for any office's document.
  - If the office has no cash box in the currency, the payment is blocked. It never uses the main office's cash instead.
    So with the location rule on, a branch cannot record cash until its box is set up.
  - A box can be removed only when its balance is zero and nothing is waiting to be posted.
- **Branch cash report** (Accounting > Branch cash): opening, received, paid out, remaining and line details in the cash's own currency, from posted entries;
  a separate list of cash payments and refunds not posted yet, and the expected cash after them. It does not stop a payment larger than the cash.
- **Office expenses** (Accounting > Office expenses): posted expense lines by month, expense account, project and budget line, and supplier, with line details.
  The main office can choose any office. Figures appear after posting, so they can differ from "Paid by your office" in the budget report.
- **Journal datasheet:** a branch finance officer sees only their office's lines of posted and reversed entries, so a shared entry may not balance there.
- Cash payments recorded before this change stay in the accounts they use; they are not moved to a branch box.

## Master budget and sub-budgets

- **Master budget:** the budget lines of a project (Master data > Master budget). Each line has a budget code, budget group, sub-activity, description and approved amount.
- **Master budget screen:** a data sheet. Type in the cells, use "Add row" for new lines, then **Save changes**. All changed rows are saved together, or none;
  rows with errors show the reason. Deleting a row asks first and happens at once. Use a point for decimals. There is no paste from Excel
  (use "Upload from Excel" for many new lines). Other users see the same sheet read-only.
- **Sub-budget:** Master data > Sub-budgets > New. Choose the project, enter a name (unique in the project), the year and the quarter.
  "Pull lines from the master budget", then enter a partial amount for each line.
- **Status:** Draft (being prepared) > Open (offered on documents) > Closed. Several sub-budgets can be open at the same time. There is no approval route for them.
- **Limit:** a draft or open sub-budget reserves its full amounts on the master line. All reservations together, plus what older documents used,
  cannot be more than the approved amount. Closing keeps only what is committed and spent, so the rest can go into a later quarter.
  Nothing is carried forward automatically.
- **Choosing a line:** on requests, orders and settlements, tick the sub-budgets to show at the top (none ticked shows all open ones).
  Each row's list opens with collapsed budget group headers and has a search box. Opened groups stay open for the next row.
  "Only lines with money left" hides the others. The filter never changes a line already chosen, and it is not saved with the document.
  A new document starts with the only open sub-budget ticked, or none; a reopened one with the open sub-budgets it uses.
  Budget group names on the Master budget page are suggested from existing ones, because they become the headers.
- **Documents:** requests, orders and advance settlements choose a line of an open sub-budget. An order made from a request stays on the request's sub-budget line.
  An extra charge on a payment voucher goes on one of the order's sub-budget lines. Committed and Spent are recorded on the sub-budget line and on its master line.
- **Closing** is refused while documents from the sub-budget are in approval, or while settlements or extra voucher charges are not yet booked.
  Commitments already approved can still be paid. Cancelling an order always gives the request its commitment back, even on a closed sub-budget.
  Reopening lowers a line when its money has since been allocated elsewhere.
- **Over the estimate:** a direct purchase can cost more than its estimate (as before). It can be paid only after the sub-budget line is large enough.
- **Older documents** (made before sub-budgets) have no sub-budget. Ones already in approval or approved continue against the part of the master line that is not allocated,
  so leave room for them. Drafts and returned ones need a sub-budget line before they are submitted again; an order made from an old request is the exception.
  A settlement already submitted or approved without a sub-budget also needs that unallocated room to be closed.
- Journal entries and fixed assets still point to master budget lines.

## Upload budget lines from Excel

Master budget > **Upload from Excel** (Administrator and Finance Officer). It only adds new lines to the project chosen on the screen.

1. Choose the project, download the template and fill the "Budget lines" sheet. Budget code and Approved amount are required.
2. Choose the .xlsx file. Its rows are shown as a data sheet; nothing is saved yet. Rows with errors are red.
3. **Confirm** is enabled only when every row is ready. It checks the rows again and adds all of them, or none.

- A code that already exists in the project, or is repeated in the file, is an error. To correct a row, change the Excel file and choose it again.
- A blank currency means the project's currency. A blank rate is accepted for the base currency (1) and the project's currency (the project's rate).
- Headings are matched by name, in any order. Columns that are not recognised are listed as a warning and are not uploaded. A "Project" column is ignored in this way.
- If the file has no sheet called "Budget lines", the first visible sheet is read. Limits: 1,000 rows and 5 MB.
- Needs the NuGet package ClosedXML (restored on build). No database change.

## Passwords

- An administrator sets or resets any password on the Users page (the Password column shows who has none yet).
- Every user can change their own password under My account (click the name at the top right).
- Passwords are stored only as hashes; five wrong attempts lock the account for 15 minutes.

## Accounting in short

- Cash basis: the expense is recorded when a payment voucher is paid.
- Recording a payment also prepares the voucher's journal entry as a draft (`AccountingService.CreateDraftForPaymentAsync`), with the payer
  as its preparer, and opens it (main office; branch staff see its number on the voucher). A different person posts it.
- If the draft could not be prepared (no expense account on a budget line, no cash or bank account for the method), the payment still
  stands; fix the setup, then use "Create journal entry" on Accounting > Paid vouchers or on the voucher page (`CreateFromVoucherAsync`).
- A posted entry is never edited. Use "Reverse this entry", post the reversal, then make the corrected entry.
- Before the first entry: set each budget line's expense account and rate, and under Accounting settings the advances and tax accounts and the cash or bank account of each payment method.
- The journal tables have triggers. `Program.cs` therefore turns off the OUTPUT clause (`UseSqlOutputClause(false)`).
  If your EF version does not have that option, add `.ToTable(t => t.HasTrigger("TR_JE_Protect"))` and `.ToTable(t => t.HasTrigger("TR_JEL_Protect"))` for the two entities in a partial `OnModelCreatingPartial`.

## Units, quantity and frequency

- Units come from the `Units` table. An administrator manages them on Administration > Units. A unit in use cannot be renamed or deleted; it can be made inactive.
  Request and order items, advance settlement lines and stock items choose a unit from the list. An order item taken from a request keeps the request's unit.
- Old records keep the unit text that was typed. The upgrade script links the names that match the list; link the others on the Units page.
  An old draft with an unlinked unit asks for a unit the next time it is saved.
- Total units = quantity x frequency (for example 2 vehicles x 6 = 12). Amount = total units x unit price, rounded once to 2 decimals.
  Total units can have at most 3 decimals. Older items have frequency 1.
- Ordered, received, outstanding, "left on the request" and the voucher's quantities are all in total units.
- Quantities warn and do not block: ordering more than the request asked for, and receiving more than was ordered.
  Money limits still block (budget line, sub-budget, an item's payable amount, an advance's amount), and stock issues are still limited to the stock on hand.
- Advance settlement lines have unit, quantity, frequency and unit cost; the amount is calculated. Older lines show only their amount.

## Purchasing and approvals

- **Route (starter data):** step 1 the preparer signs when submitting; step 2 a Budget Approver; step 3 a Project Manager or Admin Manager.
  The preparer picks who receives the next step from the people who hold the step's role.
- Nobody approves their own document and nobody signs twice in one round of approval.
  Signing needs a signature image on the user record (Users page); without it the step cannot be signed.
- **Return** sends the document back to its preparer (status Returned for a request, Draft for an order or voucher); the preparer edits and submits again.
  **Reject** ends the route (a rejected PO becomes Cancelled).
- **Budget (amounts in the budget line's currency; one document uses one currency):**
  request approved: its estimate is committed; PO issued: the committed amount of the request for the ordered quantities is released and the agreed amount is committed;
  direct purchase recorded: the estimate is replaced by the actual amount; cancelled: the commitment is given back.
  Submitting and the final approval both refuse a document that would go over the approved amount of a budget line.
  When a payment voucher is paid, Spent goes up and, for order items, Committed goes down by the same amount.
- A PO can be made from one or several approved requests (the units not yet ordered are filled in; ordering more shows a warning), or without a request.
  The request list is at the top of the Items section, above the table; "Add item without a request" is below it.
  A PO needs a procurement method; the method's minimum number of quotations, a justification for sole-source or emergency, and the winning bid (which must be the PO's supplier) are checked on submit.
  Only approved suppliers can be chosen on a PO.
- The methods (Direct Purchase, Three Quotations, RFQ, Open Tender, Restricted Tender, Sole Source, Emergency) are inserted on the first start when the table is empty; edit them in the database.
- `WorkflowStepRoles` is a pure link table, so the scaffold makes no class for it; the code reads it with SQL.
- Times are stored in the server's local time, like `SYSDATETIME()` in the inbox view, so keep the web server and the database in the same time zone.

## Approval routes (Administration > Approval routes, Administrator only)

- One route per kind of document (request, order, voucher, advance, advance settlement) is used when a document is submitted: the active route whose amount range and currency fit.
  Leave the range and currency empty for a route that fits everything; a range needs a currency. The range includes the lowest amount and excludes the highest.
- Step 1 is always the preparer's signature and takes no roles. Every later step needs at least one role. The Administrator role is not offered.
  A route needs at least two steps, at most ten. A step can have a time allowed (hours), which sets the due date in the inbox.
- While any document is in approval on a route, its steps are locked (name, amounts and the on/off switch can still change).
  To change the steps: Duplicate, edit the copy, switch the copy on and the old route off.
- Two active routes of the same kind cannot start at the same amount for the same currency, and the last active route of a kind cannot be switched off or deleted.
  A route that has been used by documents cannot be deleted, only switched off.
- Roles are shown with their number of active users; a role with none would leave documents stuck at that step.

## Advances

- Anyone signed in asks for an advance for themselves (Advances > New): amount, purpose, optional project (its currency and rate are used; without a project the amount is in the base currency), location, needed-by date.
- Same three-step route as a request (Requester signs on submit, Budget Approver, Project Manager or Admin Manager). Approval does not change the budget.
- Once approved, Finance, Procurement or Administrator prepares its payment voucher (Advances > Prepare payment voucher, or Payment vouchers > New); one live voucher per advance.
  When that voucher is paid the advance becomes Paid and the journal entry debits Employee Advances.
- A paid advance must be settled (see below). The view `vPaidAdvances` lists what each employee has received and the state of its settlement.

## Advance settlement

- The employee who received a paid advance opens it and chooses "Settle this advance" (or Advance settlements list). One live settlement per advance.
- Expense lines: date, what it was for, receipt number, budget line, unit, quantity, frequency, unit cost and the calculated amount. The line comes from an open sub-budget in the advance's currency (and of the advance's project, if it has one).
  The expenses cannot be more than the advance. The rest is the refund (advance minus expenses). Overspending is not supported yet.
- Receipts are attached to the settlement; at least one file is needed when there are expenses. Then the employee submits it on the settlement route (same steps as a request).
- Approval only makes it ready to close. Finance or Administrator (never the requester) closes it: if there is a refund they record how and when it came back
  (reference required for bank transfer and cheque, and the method needs a cash or bank account under Accounting settings).
  Closing copies each budget line's current rate, adds the expenses to Spent, and marks the settlement and the advance Closed.
- "Create journal entry" on a closed settlement makes a draft: debit each expense account, debit cash or bank for the refund, credit Employee Advances.
  Any difference caused by exchange rates goes to the foreign exchange gain/loss account, which must be set under Accounting settings. The entry date is the closing date.
- Like other entries, it is posted by someone other than its preparer, and it cannot be edited by hand.

## Payment vouchers

- Start from Payment vouchers > New (or "Prepare payment voucher" on an order). A voucher pays a purchase order (status Issued to Invoiced) or a direct purchase (PR Purchased).
  Lines come from the order items: each item can be paid up to its agreed value (actual value on a direct purchase), counted across all vouchers that are in approval, approved or paid.
  Extra charges (freight, fees) can be added on one of the order's budget lines. The voucher uses the budget line's currency, which must be the order's currency.
- Route (starter data): Prepared By signs when submitting, then Budget Approver, then Project Manager or Admin Manager. Approval only makes the voucher ready for payment; the budget does not move yet.
- Finance (or Administrator) records the payment: method, date, reference (required for bank transfer and cheque). The method and currency need a cash or bank account under Accounting settings.
  Payment copies the budget line's current rate onto each line, adds to Spent, and lowers Committed for order items.
  A charge that is not an order item must fit in what is left of the budget line.
- A PO that is delivered and fully paid becomes Paid; a direct purchase that is fully paid and fully received becomes Closed (goods receipts check this too).
- A draft can be deleted; a voucher that has been through approval can only be cancelled. Cancelling a paid voucher is not possible; reverse its journal entry and ask for a correction.
- An advance voucher (from an approved advance) has no lines; its amount and currency are the advance's. Paying it marks the advance Paid and does not touch the budget.
  Nobody prepares or pays the voucher of their own advance.

## Indicator tracking (from NgoIttApp)

- Menu: Monitoring > Indicator tracking. `/itt` lists the projects, `/itt/{id}` is the ITT matrix, `/itt/{id}/setup` edits the LogFrame. Code: `Components/Pages/Itt`.
- It uses the existing `Projects` table, and `LogFrameNodes`, `Indicators` and `ProgressEntries` (alter_15). Mapping: end of `Data/ErbDbContext.Custom.cs`.
- Everyone signed in can view. Administrator, Finance Officer and Project Manager edit the LogFrame (main office only when the location rule is on) and record progress
  (any office). Adding a project follows the rules of the Projects page. The rules are in `Services/LogFrame.cs` (`IttRules`).
- A project with a LogFrame cannot be deleted. Deleting a LogFrame item or an indicator also deletes the progress entries under it.
- "Actual" is the sum of all entries; the baseline is not used in it. Summing is wrong for percentages, rates and running totals.
- The pages keep their Bootstrap look. In `wwwroot/css/ngoitt.css` every rule is limited to `.ngoitt` (`Components/Layout/IttLayout.razor`), so the other pages are not affected.

## Activity tracker (alter_28)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_28_activity_tracking.sql` after `alter_27`. Take a backup first; safe to run twice.
  It only adds the tables `TrackingTemplates` (7 starter templates), `ActivityTracking`, `ProjectTeamMembers`, `ActivityFollowers`, the view
  `vActivityProcurement`, and the page ticks of the two new pages. A new database made with `ERB6_01_full_database.sql` already has it.
- **For reporting only:** nothing on these pages changes the accounts, the budget amounts or a document.
- Master data > **Activity tracker** (`/activity-tracker`): a project's budget lines as a tree Output (budget group) > Activity (level 2) > Sub-activity (level 3) > line;
  empty levels are skipped. Approved, committed, spent and burn ((committed + spent) / approved) in the line's currency, added up at each level, and the furthest
  procurement and payment stage read from the documents (requests, orders, confirmed receipts, vouchers, advance settlements; rejected and cancelled ones are left out).
  Each line lists its documents with links to their pages (only what the user may open under the location rule). Budget lines are read live: new lines show at once.
- Templates say which tracks a line needs (procurement, payment, stock, logistics). A line with documents but no template shows "Template not set".
  Setting templates: Edit on the page and the main office. Following: Edit on the page; only active team members can follow. Following a group covers the lines added to it later.
- Master data > **Project team** (`/project-team`): the employees of a project, their role on it and their supervisor (Edit and the main office to change).
- A project whose end date has passed is "ended": hidden from the tracker's project list unless "Show ended projects" is ticked, and read only.
- Deleting a budget line or a project removes its tracking rows, team and followers (ON DELETE CASCADE).

## Activity plan, status and progress reports (alter_29)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_29_activity_plan_status.sql` after `alter_28`. Take a backup first; safe to run twice.
  It only adds the tables `ActivityWeeks`, `ActivityReports`, `ActivityReportLines`, `ActivityNotes`, new nullable columns on `ActivityTracking`
  (baseline date, status, reason, who and when, achieved quantity, actual start and end, at-risk flag) and the ticks of the two new pages.
  **This build needs alter_28 and alter_29:** until both are run, the tracker and the report pages show which script is missing.
- **Weekly plan:** weeks run Sunday to Thursday (a week is stored by its Sunday). In the tracker's side panel (click a line's code or title), the Plan tab
  ticks the weeks of a quarter, with an optional quantity, location and note. "Save the plan as baseline" copies the whole plan once; saving it again needs a reason
  (kept in the audit log with the old and new weeks).
- **Status:** the app proposes Not planned, Not yet started, Delayed start, Started, Ongoing or Delayed from the plan, the documents and the reviewed reports
  (Delayed = the last planned week is over and the target is not reached, a purchase order is past its delivery date, or progress is more than 20 points behind
  the share of planned weeks over). A user with Edit on the tracker may set any status; On hold, Postponed, Cancelled, Partially completed and Completed need a reason,
  and Completed needs every track of the template finished (procurement delivered, payment paid). The choice stays until cleared; every change is in the audit log
  (Status tab, History). Groups roll up: Completed when all lines are closed, otherwise the most serious status of their open lines, with the share of each status
  weighted by the approved budget.
- **Timeline** (the tracker's default view, a quarter at a time, the current week highlighted): planned weeks still to come are outlined; past planned weeks are green
  when something happened, orange when it happened later, red when nothing happened; hatched = done in an unplanned week; faint = a baseline week moved away.
  Markers PR, PO, GRN, PV and Paid show the documents the user may open in the week of their date. "Money and documents" switches back to the step-1 columns.
- **Notes** on a line or a group (the speech-bubble icon on a group row): any active team member may write them; only the writer may change one.
- Monitoring > **My progress reports** (`/my-reports`): a team member starts a weekly or monthly report; it lists the lines they follow. They fill in what was achieved
  and a comment, save a draft, and send it to their supervisor (set on the Project team page). Monitoring > **Reports to review** (`/reports-review`): the supervisor
  reviews it or returns it with a comment. Reviewing sets each line's achieved quantity (the sum of its reviewed reports) and, if empty, its actual start.
- Ended projects stay read only (plan, status, notes and reports).

## Human resources (alter_36, alter_37, alter_38)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_36_company_budget.sql`, then `..._alter_37_hr_module.sql`, then `..._alter_38_hr_page_access.sql`, after `alter_35`. Take a backup first; each is safe to run twice. A new database runs them last too: `ERB6_01_full_database.sql`, `alter_15`, `alter_20`, `alter_21`, `alter_32`, `alter_35`, then `alter_36` to `alter_38`, then `alter_41` and `alter_42`. Until they are run the HR pages show which scripts are missing; everything else works.
- **Who has an HR record.** Users without one are listed at the top of the Employees page, with a button that adds them all. A user who presses "My timesheet" or sends a leave request gets a record too, with only a code. HR then enters the supervisor, hire date and salary; until there is a supervisor, HR staff approve. A timesheet submitted before the salary was entered takes it when it is approved.
- **Company budget (alter_36).** A permanent project `COMPANY` with one budget line, `SALARIES`, for salaries no project pays. The project and its salary line cannot be deleted, in the app or in the database, and the project's code and currency are fixed. Its approved amount starts at 0: enter it on the Master budget page. It is not shown in the tracking tools.
- **Employees** are the rows of `Users` with a row in `HrEmployeeProfiles`. HR can add an employee without an email: they get a placeholder address ending in `@no-login.invalid`, have no password, and cannot sign in. Name, email, office and active state of a person who can sign in are changed on the Users page only.
- **Who sees what.** Everybody sees their own file, leave, timesheets and salary. An HR supervisor (not the project supervisor of the Project team page) sees their people and decides on their leave and timesheets, without salaries. The rest is on the Roles page; "See salaries" is a tick of its own. Nobody changes their own salary or decides on their own request.
- **Timesheets.** One per employee and month: the split of the salary between projects, the company budget taking the rest, and the hours of each day. While the hours are typed the page shows each project's share next to its percent and warns when the total of a week differs by more than the tolerance of HR settings, once the last working day of that week has hours. A week is only a warning. The sheet cannot be submitted when the hours of a project over the whole month differ from its percent by more than that tolerance; a draft can always be saved. The salary is the one valid on the last day of the month.
- **Leave in the timesheet (alter_42).** Rows for annual leave, sick leave and leave without pay (and the other kinds when used) are under the projects. They are read only and come from the approved leave requests: each working day of leave counts as a normal day (standard monthly hours over the working days of the month). Leave counts in the totals of the day and the month, not in the project percentages. The leave is copied to `TsLeaveEntries` when the sheet is submitted; if a request is approved or cancelled later, the sheet stays as it was and the page says what changed.
- **Files of a timesheet (alter_42, `TsTimesheetFiles`).** The employee's supervisor attaches PDF, JPG or PNG files with a type: signed timesheet, leave request, sick leave or other. HR staff do it when there is no active supervisor; the employee only opens them. A signed timesheet can be added after approval and locks the sheet. The supervisor or HR (Edit on Employees) deletes files; deleting the last signed timesheet makes the sheet Approved again, and only then can it be reopened. A deleted file is removed from the storage, but its row stays with who deleted it and when.
- **Printing the files of a month.** Timesheets > Print signed files (`/hr/timesheets/files`): choose the month, the type and one or all employees; the files are put in one PDF (library PDFsharp). The page also lists who has no signed timesheet.
- **Project salary costs.** Finance charges the salaries of approved timesheets to budget lines, converted to the currency of the line. A charge above what is left on the line is refused. Charged salaries can get one journal entry (cash basis, no names on its lines); another person posts it. To reverse a charge, first delete the draft entry, or reverse the posted one.

## Payroll (alter_41)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_41_payroll.sql` after `alter_38`. Take a backup first; safe to run twice. A new database runs it last. Until it is run the payroll pages show that the script is missing.
- **Steps of a month.** Payroll: add the month (exchange rate, zakat nissab, basic needs), Calculate, then another person approves. Approval calculates again and refuses if anything changed. Reopening needs a reason and is refused while the month is charged to projects.
- **Pay rules** (Payroll settings) have a start month. Finance must confirm them before a payroll can be approved; rules of an approved payroll cannot be changed.
- **Pay.** Salary by paid days of 30 (start date, last day, unpaid leave in calendar days). Cost of living and transport are parts of the gross salary. Zakat is taken off the tax. Pay below zero stops the approval.
- **Allowances and deductions** count from a month on, or for one month only. Nobody can change their own amounts or bank details.
- **Project salary costs** charges the full cost (salary, allowances, employer insurance) when the month has a payroll, after its approval. The journal entry credits the bank with the net pay and the account chosen on Payroll settings with what is held back.
- **Pay slips**: every employee sees the own slips after approval. There is no email.
- Roles: `hr-payroll`, `hr-payroll-approve`, `hr-payslips`, `hr-payroll-settings`; the payroll pages also need "See salaries" and the main office.
## Not built yet

Reimbursing an employee who spent more than the advance; attachments and automatic reversal on journal entries; fiscal period, ledger and trial balance screens;
fixed asset category screens; custody history; blocking a new advance while an earlier one is unsettled.

## Not yet tested

The combined database script was checked against the change scripts and the data model by reading and by text checks only. It has not been run on a SQL Server.

The office reports, branch cash (alter_13 and the code that goes with it), the master budget data sheet and the new place of the request list on a purchase order
were checked by reading only. They have not been compiled or run, and the script has not been run on a SQL Server. Back up the database, then build and try them on a copy.

The branch budget report was checked by reading only. It has not been compiled or run. To test it, pay a voucher and close an advance settlement in a branch,
then compare that branch user's table with the documents. A document with no location belongs to no branch's table.

Access by location (alter_12 and the code that goes with it) was checked by reading only. It has not been compiled or run, and the script has not been run
on a SQL Server. Back up the database, then build and try it on a copy. Test with a main office user and users of two different branches.

Units and frequency (alter_11 and the code that goes with it) were checked by reading only. They have not been compiled or run, and the script has not been run
on a SQL Server. Back up the database, then build and try it on a copy.

The sub-budget changes (alter_08 and the code that goes with it) were written without a .NET SDK or a SQL Server available,
so they have not been compiled or run. Build the project, run the script on a copy of the database first, and try one full cycle:
sub-budget, request, order, payment voucher, advance settlement, close.

The budget line upload has not been compiled or run either, including its use of the ClosedXML package.

## Issues, risks and escalation (alter_30)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_30_activity_issues.sql` after `alter_29`. Take a backup first; safe to run twice.
  It only adds `ActivityIssues`, `ActivityIssueComments`, `ActivityIssueMentions`, `IssueAttachments` and the ticks of the new Issues page.
  Until it is run the Issues page shows that alter_30 is missing; the tracker keeps working without it.
- **Raise** an issue, risk or action point from the Issues page, from a line or group in the tracker's side panel (Issues tab), or from a line of a progress report.
  It goes to the raiser's supervisor on the project team (else to a project manager on the team), with a due date of 30/14/7/2 days for Low/Medium/High/Critical.
- **Supervisor** accepts it and names the owner and due date; changing the severity needs a comment. Comments can move it to In progress or Waiting, and can mention team members (they get a notice).
- **Escalation:** by hand with a note, or automatically when the due date has passed (checked when the tracker, the Issues page or the Inbox opens, at most every 10 minutes).
  It goes to the holder's supervisor, else to the project managers on the team, and gets a new due date. Since alter_39 escalation can be switched off (see below; off by default).
- **Owner** resolves with a text; the raiser or holder closes it or reopens it with a reason; the holder may close it as Won't fix with a reason.
- Every status change and reassignment is written to the audit log. Notices go to the Inbox notices (type IS); the Inbox also lists "Issues waiting for you", and the menu shows the count.
- A line is **at risk** when a user flagged it or it has an open High or Critical issue; a Critical issue on a group marks the group. Putting a line On hold without an open issue shows a warning with a Raise link.
- In a progress report, each open issue the writer owns or holds has an update box; the text is added to the issue as a comment when the report is saved or sent.

## Activity dashboard, monthly snapshots, DIP export and report reminders (alter_31)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_31_activity_snapshots.sql` after `alter_30`. Take a backup first; safe to run twice.
  It only adds `ActivitySnapshots`, `ActivitySnapshotLines`, `ActivityProjectSettings`, a unique index for reminders on `WorkflowNotices`, and the ticks of the two new pages.
- **Activity dashboard** (Monitoring): a project and a quarter. Money used against the share of the budget the plan expects by today (the planned weeks that are over),
  lines by status weighted by budget, open / serious / overdue issues, progress reports (written, submitted, reviewed, missing), one row per team member, one row per output,
  and the lines out of plan. Users with Edit on the Activity tracker see the whole team; others see themselves and the people below them on the team.
- **Monthly snapshots** (Monitoring): freezing a month needs Edit on the Activity tracker; a frozen month never changes. Freezing it again needs a reason:
  a new version is made and the old one is kept as an older version (both readable); both are written to the audit log (Freeze / Refreeze).
  A month cannot be frozen before it starts, before the project starts or after the project has ended.
- **DIP in Excel** (ClosedXML): `/activity-dip/{snapshotId}.xlsx` for a frozen month, `/activity-dip/live.xlsx?project=&month=yyyy-MM` for the live data marked "Draft – not frozen".
  One sheet "DIP Mon yyyy": header rows, 20 columns (the 20th is the indicator progress, alter_32), then one column per week of the month (planned light yellow, done green), groups bold on grey,
  status colours as in the tracker, utilisation red below 60 %, amber to 85 %, green above; a line with several PRs or POs shows the latest and "+N more".
- **Report reminders** (no e-mail, no background job): made when a page or the Inbox opens, as Inbox notices of type RM, each kind at most once a week per person.
  Administration → Report reminders sets weekly or monthly reports and reminders on/off per project; My progress reports preselects the project's period.

## Followers update their lines, indicator ticks, LogFrame linked to the tracker (alter_32)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_32_followers_indicators_links.sql` after `alter_31` **and** after `alter_15` (indicator tracking).
  Take a backup first; safe to run twice. It only adds the table `LogFrameActivityLinks` and the column `ActivitySnapshotLines.IndicatorProgress`.
  The full script `ERB6_01_full_database.sql` has the column; the links table comes with alter_15 then alter_32, like the other indicator tables.
  Until it is run, the app works as before (no links, no Indicators tab, no indicator column).
- **Followers** (no script needed): a team member who follows a line (directly or through its group), and the supervisor of such a follower, can on that line
  plan the weeks, save the first baseline, set Ongoing / Delayed / On hold / Completed (same reason rules), the at-risk flag and the actual dates.
  Cancelled, Postponed, Partially completed, going back to the proposed status, re-baselining and changing a status a follower may not set stay with
  Edit on the Activity tracker or the follower's supervisor. The server checks it; the panel shows only what the user may do; everything goes to the audit log.
- **Indicator tracking follows the Roles page**: Edit on "Indicator tracking" sets up the LogFrame and records progress (setting up also needs access to every project).
  A role with no tick row keeps the old rule (Administrator, Finance Officer, Project Manager). Note: alter_26 ticked Edit on it for every role; untick it where it is not wanted.
  A team member may also record progress for the indicators linked to the lines they follow.
- **Links**: on Edit LogFrame, "Link to budget" per item ticks outputs, activities, sub-activities or budget lines; the lines under a group take the link.
  Linked indicators show in the tracker side panel (Indicators tab, with "+ Update"), next to burn in the dashboard's output table, and in the snapshot and the DIP.
## Progress as a number, indicators in the tracker list (alter_33)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_33_progress_voice.sql` after `alter_31` (it also brings the voice notes below).
  Take a backup first; safe to run twice. It adds seven columns to `ActivityTracking`, the voice columns of `IssueAttachments`, the table `IssueVoiceListens`
  and five relations. The full script `ERB6_01_full_database.sql` has all of it. Until it is run the tracker works, without typing progress.
- **Progress on the Status tab** (now the first tab of the side panel; the tabs wrap to a second row instead of hiding behind an arrow):
  a line with a target (its unit quantity) takes the quantity achieved so far, shown as achieved / target and %; a line without a target takes a % (0 to 100).
  Followers, their supervisors and whoever may edit the tracker can type it. A follower's value shows "not reviewed" until their supervisor or a
  project manager presses **Confirm progress**; a value typed by them counts as reviewed. Everything goes to the audit log (History).
- **Typed or reported**: reviewed progress reports still add up the achieved quantity. On a line with a target the newer of the two counts:
  a value typed after the last review of a report replaces the reports, and a report reviewed after the value was typed replaces it. The panel says which one counts.
- **% done** shows on every line and group of the tracker (bar and number, with "not reviewed"), in the panel, in the summary tiles and in the dashboard's
  Summary and Outputs. A group's % is the average of its lines' %, weighted by their approved budget (by line when the currencies are mixed);
  lines that give no % are left out. Money used stays a separate figure.
- **Proposed status from % done**: no planned week → Not planned; 0% → Not yet started, or Delayed start once the first planned week is over;
  1–99% → Ongoing, or Delayed when the last planned week is over or % done is more than 20 points behind the share of planned weeks over;
  100% → Completed (Ongoing, with the reason, while a track of the template is not finished). A line with no % keeps the old rule (money and documents).
  A status set by a user still wins, with the same rights as before.
- **Indicators in the list** ("Show indicators", on by default): the LogFrame indicators linked to a line or a group show as rows under it
  (baseline, target, actual, %, latest period, "+ Update" for those who may record progress); indicators of LogFrame items linked to nothing
  show at the end under **Not linked to budget**, by LogFrame item.

## Voice notes on issues and the phone layout (alter_33)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_33_progress_voice.sql` after `alter_31`. Take a backup first; safe to run twice. Until it is run, the issue pages (except the board) show a message instead of opening (the app now reads the new columns of `IssueAttachments`).
- On an issue, the mic button next to the comment box records a voice note of up to **2 minutes**: a beep and a short vibration at the start, two beeps and a red ring at 1:45, and it stops by itself at 2:00. A clip under 2 seconds is not kept. Before sending, the person can listen to it, record it again, delete it or add one line of text. The raise page has the same button; the note is sent with the new issue.
- A note that cannot be sent (no signal) waits in the browser and is sent again, also after the page is reloaded.
- Players have 1×, 1.5× and 2× buttons. When someone other than the sender plays past half of a note, the page shows "Listened by …".
- Only the people who may comment on the issue can send or play its notes. Notes are about 240 KB a minute (WebM/Opus at 32 kbit/s); the server refuses files over 1 MB or longer than about 2 minutes.
- **The microphone works only over HTTPS** (or on localhost). On plain `http://` the button is hidden and the page says "Microphone needs HTTPS and permission". The live site must be served over HTTPS.
- On a phone (narrower than 700 px) the issues board becomes a list with filter chips (Mine, My team, Overdue, High+, Closed) and a sort; the issue page reads like a chat, with the details and actions folded away and the comment box at the bottom. The desktop layout is unchanged.

## Project access, tracking menu and tracking target (alter_34)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_34_project_access_target.sql` after `alter_33`. Take a backup first; safe to run twice. It adds `ActivityTracking.TrackingTarget` (with a check that it is above zero) and ticks the new Roles-page permission "See all projects" for Finance Officer and Admin Manager (the Administrator always has it). New databases get both from `ERB6_01_full_database.sql`.
- **Who sees a project (tracking tools only).** A user sees a project in the activity tracker, dashboard, project team, indicator tracking, progress reports, issues, monthly snapshots, the DIP Excel exports and the tracking notices only when they are an active member of its team today (Project team page: active, today between its start and end dates), or when their role has "See all projects". Supervisors and project managers follow the same rule. It is checked in the services and the endpoints: another project's address shows "No access", and the file, voice and Excel addresses answer 403. When someone leaves a team their access ends; their reports, notes and issues stay theirs. Purchasing, budget and finance pages are not affected.
- Project pickers list only those projects; with one, it opens straight away and the picker is hidden; with none, the page says "You are not on any project team. Ask your project manager to add you." The Project team page lists, for roles with Edit there, the active users who are on no team and cannot see all projects.
- **Menu.** Monitoring holds the project tools first (Activity dashboard, Activity tracker, Project team, Indicator tracking, Issues), then under "Reporting" My progress reports, Reports to review, Monthly snapshots and, for administrators, Activity reporting settings. Activity tracker and Project team moved there from Master data.
- **Tracking target.** The Status tab of a line shows its target with "Budget quantity: X" beside it. Edit on the tracker, or the supervisor of the line's follower, can change the target; it is saved in `ActivityTracking.TrackingTarget` and never in the budget line. Empty (or equal to the budget quantity) follows the budget quantity. % done, the proposed status, the roll-ups, snapshots, the DIP export, the dashboard and the progress reports use it. Tracking never writes budget amounts, quantities, documents or accounts.

## Tracked lines (no budget line) and indicators on lines and groups (alter_35)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_35_tracked_lines.sql` after `alter_34`. Take a backup first; safe to run twice. A new database runs it after `ERB6_01_full_database.sql`, `alter_15` and `alter_32`. Until it is run the tracking pages show that alter_35 is missing.
- **Tracked lines.** On the Activity tracker, "Add tracked line" (Edit on the tracker, or a project manager or supervisor on the project team) adds a line that has no budget line: code (unique in the project, also against budget codes), description, group (existing or new, three levels), an optional budget line of the same project, an optional target and unit, and a note. It is stored in the new table `ProjectTrackedLines`. Such a line shows a "No budget" tag, empty money columns and no procurement stage. With a budget line it shows "Linked to <code>" and that budget line's money read only (Money tab, stage column): it is counted on the budget line only, never again on the tracked line or its groups. Plan, baseline, status, progress, target, followers, notes, progress reports, issues and indicators work as on a budget line. A tracked line is changed or switched off from its Status tab, never deleted; switched-off lines leave the tracker with their history kept.
- **Design.** Every tracking table (ActivityTracking, ActivityWeeks, ActivityReportLines, ActivityFollowers, ActivityNotes, ActivityIssues, ActivitySnapshotLines) has `BudgetLineId` and a new `TrackedLineId`, with a CHECK that at most one is set (exactly one where a line is required) and filtered unique indexes per kind of line. ActivityTracking got its own key `TrackingId`. Existing rows keep their budget line. In the app a line is addressed by one key: the budget line id, or minus the tracked line id. A tracked line's target is `ProjectTrackedLines.TargetQuantity`. The budget, `BudgetLines.UnitQuantity`, committed and spent money, documents and accounts are never written.
- **Indicators.** "Add indicator" on the Indicators tab of any line or group: name, unit, baseline, target and frequency (Weekly, Monthly, Quarterly, Yearly or Once), for those who may set up indicators (Edit on Indicator tracking, main office). "+ Update" adds the value achieved in a period (2026, 2026-Q4, 2026-12 or 2026-W51, by frequency) as before. `Indicators` got `ProjectId`, `BudgetLineId`, `TrackedLineId`, the group path, `Frequency`, `CreatedById` and `CreatedAt`; `NodeId` may be empty.
- **LogFrame editor removed.** The menu entry and pages that built a LogFrame by hand are gone; Indicator tracking lists projects and a read-only list of indicators, and /itt/{id}/setup shows the old LogFrame and what it became. The LogFrame tables stay. alter_35 turned every LogFrame item with indicators into a tracked line (under its linked group, with its linked budget line, or under "Indicators (migrated)"), moved its indicators and their values to that line, and marked the item (`MigratedToTrackedLineId`, `MigratedAt`). It prints the counts.
- Snapshots, the DIP Excel export and the dashboard include tracked lines ("No budget" in the sub-activity column, no money) and their indicators; indicators of the whole project come in a last row.
## Issue escalation on/off (alter_39)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_39_issue_escalation_setting.sql` after `alter_38` (it needs only alter_30). Take a backup first; safe to run twice. It adds the one-row table `ActivityIssueSettings` (`EscalationOn`, off by default, and who changed it when). New databases get it from `ERB6_01_full_database.sql`. Until it is run escalation is off and the settings page says the script is missing.
- **The switch.** Activity reporting settings (administrators): "Issue escalation" on or off, for the whole company. Each change is written to the audit log.
- **Off (default).** No Escalate button, and the server refuses escalation. Overdue issues do not move: an overdue issue stays with the person who holds it, shows red with an "Overdue" tag and comes first in the issue lists, the Inbox and the tracker's Issues tab. The holder and the owner get an Inbox reminder ("Overdue: …") at most once a day per issue (made when a tracking page or the Inbox opens). The Activity dashboard lists the project's overdue issues; a project manager on the project team (or whoever may edit the tracker) can give an issue to another active team member there or on the issue page. The new holder gets a new due date by the severity and a notice; the change is written to the issue's history and the audit log. Issues escalated before stay with whoever holds them now.
- **On.** Exactly as before: escalation by hand, and automatic escalation one level up when an issue is past its due date.
## Ask the project manager and requests to main office (alter_40)

- Existing database: run `Database/upgrade_scripts/ngo_procurement_alter_40_main_office_requests.sql` after `alter_39`. Take a backup first; safe to run twice. It adds the issue status `WithPM`, the tables `MainOfficeRequests`, `MainOfficeRequestMessages` and `MainOfficeRequestFiles`, and two Roles ticks (set the first time only). New databases get it from `ERB6_01_full_database.sql`. Nothing in purchasing, budgets, vouchers, journals or accounts changes.
- **Ask the project manager.** The person who holds an issue (and is not a project manager) passes it to a project manager on the project team, with a note. The issue becomes "With project manager", gets a new due date by its severity and waits for the project manager to accept it. It is in the issue's history, the audit log and the project manager's Inbox. Never automatic; not offered when the project has no project manager on its team.
- **Requests to main office.** Only a project manager of the project (Roles tick "Main office requests", Edit; on by default for Project Manager) can send one, from the issue page ("Send to main office") or with "New request" on `/main-office-requests` (Monitoring, after Issues). The System Administrator can send too, as a backup ("Sent by administrator"; the project managers are told).
  - The form is empty: nothing is copied from the issue. Title, the problem, what is needed, priority (Normal/Urgent), an optional needed-by date, files and a voice note, and the receiver: an active user whose role has the tick "Main office requests: receive" (Finance Officer and Admin Manager by default). The form reminds the sender not to include the employee's name or personal details.
  - The issue a request came from is shown ("From issue …") only to the project managers of the project and the administrator. The receiver can never open that issue, its comments or files, even with "See all projects", unless they are on the project team or one of the issue's people.
  - Statuses: Open, Answered, Closed, Reopened. Both sides reply with text, files or a voice note; the receiver's answer makes it Answered; the sender side closes or reopens it; the receiver (or the administrator) can give it to another receiver with a note. Past the needed-by date it shows red; there is no escalation. Notices go both ways (Inbox, type MR); every step is in the audit log.
  - The pages `/main-office-requests` (tabs Received / Sent / All, filters, phone layout) and `/main-office-requests/{id}` open for any signed-in user, but each request only for its people; its files and voice notes (`/main-office-requests/files/{id}`) answer 403 to anyone else.
