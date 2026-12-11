# Pile Compile .NET — status

Plan: PLAN.md (approved 2026-12-08: same GitHub repo later; WebView2 with its DLLs inside the one exe).
Parity baseline: Python app 0.3.5 (D:\CLAUDE\pile-compile, commit 1f11afb).

## Build / test
- `powershell -File build.ps1` → `dist\PileCompile.exe` (one file, ~3 MB; .NET Framework 4.8 csc, no SDK/NuGet).
- Run on a copy: `dist\PileCompile.exe --db D:\CLAUDE\_tmp\pcnet\pile-compile.db` (never the original DB).
- Screenshots of pages: add `--shot <dir>` (saves PNGs, then exits).
- One route as JSON: `--api <route> <json-args> <outfile>`.
- Step 1 parity: `tests\parity_step1.py` with the Python venv (`-I -X utf8`), args: exe, C# db copy, Python home dir with a db copy.
- Jalali check: `tests\JalaliCheck.cs` + `tests\jalali_check.py` → 0 differences 1990–2060 vs jdatetime.

## Design notes
- SQLite = Windows' own winsqlite3.dll (P/Invoke, src\Sqlite.cs). DB must be at Alembic 0006, else the app refuses to open.
- Page served from memory at https://app.local/ through WebView2 WebResourceRequested: no TCP port.
- WebView2 DLLs unpacked to %LOCALAPPDATA%\PileCompile\bin\<version>; WebView2 profile in ...\webview; log in ...\logs\app.log.
- Stored formats match SQLAlchemy: dates 'YYYY-MM-DD', datetimes 'YYYY-MM-DD HH:MM:SS.000000', JSON columns.

- Many routes in one run (tests): `--api-batch <calls.json> <outfile>`, calls = [[route, args], ...].
- Money parity: `tests\parity_money.py <exe> <source-db> <work-dir>` → keys 114, FAILS 0.
- Entry parity: `tests\parity_entry.py <exe> <source-db> <work-dir>` → 31 edits, every table equal, audit JSON byte-equal (timestamps ignored).
- Audit JSON is written like Python json.dumps (Api.PyJson): ensure_ascii, ", "/": ", floats keep ".0"; a typed whole number is an int (like _parse_num).
- PDFs: the page puts HTML in #print (@media print), the exe asks where to save and calls WebView2 PrintToPdfAsync. API calls are answered through a deferral so routes can open dialogs / await.

## Steps
1. Shell + read-only pages (پرسنل، پیمانکاران، قیمت‌ها، تاریخچه تغییرات) — done, parity 0.
2. Money engine + payroll/payday/advances pages + Excel export — done, parity 0.
3. Entry pages: تولید پیمانکاری، تولید پرسنل، حضور و غیاب (Excel/PDF)، فرم آمار روزانه (PDF)، کنترل پروژه (PDF day/month, logos) — done, parity 0. «افزودن نفر» added in step 5.
4. Excel import (ورود اطلاعات از اکسل) — done, parity 0: tests\parity_import.py <exe> <source-db> <work-dir> builds 7 workbooks / 9 sheets (all 8 kinds, every action) from real people, plans + commits on both sides → plans row-equal, every table equal. Pre-import backup (Backup.cs = backup_service port, VACUUM INTO copy). Xlsx reader now gives ints as long and error cells as text (openpyxl). Screenshot with data: env PILECOMPILE_SHOT_JS runs JS before --shot.
5. Dashboard, بررسی داده‌ها (+ merge), پشتیبان‌گیری و انتقال, تنظیمات, GitHub update, employee/contractor/price dialogs, person file, «افزودن نفر» — done, parity 0:
   tests\parity_ops.py <exe> <source-db> <work-dir> (21 edits incl. errors; checks, dashboard all/year, person files, every table, audit text).
   tests\backup_roundtrip.py <exe> <source-db> <work-dir>: a C# .pcbackup is read by Python; a Python one is read + restored by the exe (pre_restore safety copy made).
   Services src\Ops.cs, routes src\ApiOps.cs, src\Backup.cs, src\Update.cs. Startup (real app only): daily auto backup, install a waiting update.
6. Build + checks — done 2026-12-08: every suite re-run on the final exe (step1, money 114 keys, entry 31, import 9 sheets, ops 21, backup round trip) → FAILS 0;
   17-page screenshot sweep + the dialogs OK; the exe was never quarantined by Symantec in ~40 runs. NOT released: waits for the user's OK.

## Test switches
- `PILECOMPILE_HOME=<dir>`: work folder (backups, logs, WebView2 profile) instead of %LOCALAPPDATA%\PileCompile — keeps tests off C:.
- `--db`, `--shot`, `--api`, `--api-batch` never run the auto backup or the updater.

## Not verified / known gaps
- GitHub update not run end to end (needs a real Release). Check, download (≥ 1 MB), .new.exe and the swap batch file follow update_service.py.
- Python checks GitHub before opening (splash); this exe checks in the background about a minute after opening, installs when no dialog is open, or at the next start.
- Restoring a backup from an older schema (< 0006) is refused; Python migrated it forward.
- Charts are HTML/SVG (same numbers, simpler look than QtCharts).
- No real company Excel files on this PC: import parity uses generated workbooks shaped like them.

## Release
- 2026-12-08: released v1.0.0 on the user's OK: https://github.com/chobakk/pile-compile/releases/tag/v1.0.0 (Python 0.3.5 update check sees it).
- GitHub Release in chobakk/pile-compile, tag v1.0.0, asset PileCompile.exe from dist\.
- Every Python 0.3.x install sees 1.0.0 > 0.3.5 and swaps itself to this exe at its next check (same folder, same DB, same %LOCALAPPDATA%\PileCompile).
- Target PCs need the Microsoft Edge WebView2 Runtime (part of Windows 11; Windows 10 usually has it with Edge).

## 1.0.1 (released 2026-12-08, https://github.com/chobakk/pile-compile/releases/tag/v1.0.1)
- Startup update: small window checks GitHub (15 s), downloads with progress, pre_update backup, swap + restart (tested end to end with PILECOMPILE_FAKE_VERSION=0.9). Hourly background check kept.
- Old DBs: src\Migrate.cs ports Alembic 0002–0006 (pre_migration backup, one transaction) + seed_defaults on every start. Tested: a real DB downgraded to 0001 upgrades to the same tables/data as Python init_database.
- Shamsi date picker for every input[data-date] (Jalali maths checked against known dates/leap years); audit/dashboard text dates shown Shamsi (Jalali.ShamsiText).
- table({add}) = ready entry row with «+» (Enter saves): مساعده‌های ماه and تولید پرسنل sheets. «+» beside the person list in «ردیف جدید» adds a new person.
- Money.NoMoney hides احمدرضا کاروان / عنایت اله محمودیان مهر from payroll, payday, advances (attendance and daily form keep them).
- کسر انضباطی column removed and no longer deducted (never used in the real data).
- Parity after these changes: entry 0, import 0, backup 0; money/ops differ only by the two hidden people (by design).
- Debug harness: env WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9333 + _tmp\pcdbg\cdp.mjs drives the real window. (--shot + SHOT_JS hangs on the advances page; harness issue only.)

## 1.0.2 (2026-12-08): Persian-locale date bug
- On fa-IR Windows .NET formats DateTime with the Persian calendar: ToString("yyyy-MM-dd") gave 1405-…, stored as ISO and shown as year 784 (1.0.0–1.0.1).
- Fix: App.Main pins InvariantCulture for every thread (env PILECOMPILE_CULTURE=fa-IR reproduces the old bug, test only).
- Migrate.RepairDates: at startup, DATE/DATETIME values (and audit text) with a 13xx/14xx year are converted back to Gregorian (Persian calendar), after a pre_migration backup; a clash with an existing row is skipped and logged.
- Tested: fa-IR run wrote 1405-… values and showed 0784/06/26; the next normal run fixed 7 values, today = 1405/09/17.
- DB compatibility on update: an older DB is upgraded on open (Migrate); a DB already upgraded by a newer exe (Migrate.Newer) makes an old exe fetch the update first, else it asks to update; restoring an older backup upgrades it after the swap (Migrate.Bring). Rule for the future: every schema change gets a Migrate.Step + Order entry and App.Schema bump.
- «+» at the end of the header row on every entry table (table option plus): پرسنل, پیمانکاران, قیمت‌ها, تولید پیمانکاری, تولید پرسنل (کل → full form), حضور و غیاب, مساعده (jumps to the entry row).
- Parity 1.0.2: step1 1 diff (audit summary shown Shamsi, intended), entry 0, import 0, backup 0. parity_step1 args: <exe> <NEW cs db path> <py home with a db copy> — it COPIES OVER arg 2: never pass the source DB there (did once 2026-12-08; source restored from an identical copy, pristine copy kept at _tmp\pilecompile_rar\pristine-0da145b91d.db).

## 1.0.3 (2026-12-08): light only, print buttons, columns fit
- Dark mode removed (always light; ui_dark setting ignored).
- "چاپ" button beside every PDF button (attendance, daily form, project day/month): fills #print and calls window.print().
- Tighter table CSS (wrapping headers, smaller padding, compact attendance grid): all pages fit 1366px wide (checked via CDP fit.js).

## 1.1.0 (2026-12-08): هزینه و درآمد, receipts, GitHub sync — schema 0007
- Migrate step 0007: expense (ledger card|tax), income, receipt (file bytes base64 in the DB), sync_log/state/seen/ver/alias (local only).
- Page «هزینه و درآمد» (menu مالی): entry rows, edit dialog, delete, receipts, summary by category; «ورود از اکسل مالی» reads مالی.xlsx sheets by header
  (card: نوع هزینه+بابت, tax: +مبلغ واحد, income: مبلغ دریافتی), import_key makes re-import add only new rows. Checked: 200 card + 4 tax + 25 income, totals = Excel.
- Receipts (رسیدها button / double-click) on expense, income and مساعده rows.
- Import.Norm now strips \r too (مالی.xlsx headers hold \r\n).
- Sync.cs: private GitHub repo; triggers → sync_log; round = pull (apply unseen log/*.json.gz) then push; per-PC id blocks pc*1e12 with renumber;
  unique clashes merge into the smaller id; later push stamp wins. Setup in تنظیمات (create = upload base/base.db.gz, join = backup + replace DB).
  Key file App.Work\sync.key (DPAPI). Tested with two windows on scrubbed copies + repo chobakk/pile-compile-synctest (private, test only): all tables equal after rounds.
- Test switches: PILECOMPILE_TEST_PICK (paths instead of the open-file dialog); sync starts only in the real app or under PILECOMPILE_HOME.

## 1.1.1 (2026-12-08): small finance/sync polish
- Spending entry row: دفتر defaults to هزینه کارت; نوع هزینه offers the existing types (datalist, new text still allowed) in the row and the edit dialog.
- Header sync light (#sync): green همگام / orange n تغییر در صف / blue running / red error; click = sync now; hidden until sync is set up; refreshed every 20 s.
- Dashboard: «هزینه و درآمد – ۶ ماه اخیر» paired bars + this month spending/income + all-time balance (Fin.Dash); quick button to the page.

## 1.1.2 (built 2026-12-08, not released)
- جستجوی نفر page: name or national ID + date range → attendance and every production entry day by day, plus totals per job (route person_jobs).
- Light sidebar and light window background (sidebar was hard-coded dark).

## 1.1.3 (built 2026-12-08, not released)
- Keyboard entry in every table({add}) row and editable cell: person cell = type part of name/national ID (list, arrows, left-arrow/Enter take it); left arrow = next field when the caret is at the end (RTL), right arrow = back; up/down on a date = next/previous day; + or Enter saves the row and the cursor stays in the entry row.
- Editable cells: click = current cell, arrows move, typing starts editing, Enter/arrows save and move, + goes to the entry row or the page plus.
- Attendance grid: arrows move, 1 present, 0 absent, 2/m leave, 3/e mission, Delete clears, Space cycles, + new person.
- Tested with simulated keys on a DB copy (piecework row saved with the stepped date; attendance 1,1,0 saved).

## 1.2.0 (built 2026-12-08, not released)
- New menu group اموال. Migration 0008: tables exit_form, exit_item, asset (pre_migration backup is automatic).
- خروج موقت page: every form stays in the DB; filter by date range or «فقط کالاهای بیرون»; status بیرون / بخشی عودت شد / عودت شد; عودت شد button sets the return date; form editor (header + item rows, every cell editable, keyboard entry); PDF in the same A4 layout as the Excel form. New forms default to today and مصطفی داودی.
- ورود از اکسل reads the old خروج موقت xlsx files (date L1, header row 6, items rows 10-19); duplicates skipped (10 files → 9 forms; the "- Copy" file is a duplicate).
- فهرست اموال page: editable list imported from اموال.xlsx (95 rows), status from forms still out.

## 1.3.0 (built 2026-12-08, not released)
- Migration 0009: statement + statement_line, payment, piecework_entry.solo (pre_migration backup is automatic).
- صورت وضعیت page (مالی): every statement kept; import of the old workbooks (sheet WPA: C9 number, C10 period, rows from 13; monthly sheet: H1 date, approved column; 1.xlsx/2.xlsx sit one column right). New statement = last one's rows and prices, number +1, next month, pile counts = all concrete pours of that part/length up to the month's last day (matches statements 4-6 exactly). Excel = the base workbook (6.xlsx, embedded) with WPA and the monthly sheet filled; exporting #6 gives the original cell for cell, minus the stray «Sheet1» price list (removed from the template 2026-12-08, so prints are 2 pages: WPA + monthly sheet). Shortcut: the template has 4 rows on WPA.
- برش «تکی» tick on each row of the برش sheet: that person cut alone that day, gets his own bundles and is left out of that day's shared pool (tested: 29.5M + 29.5M → 34M + 25M).
- پرداخت‌ها page (مالی): every payment to personnel or contractors: date, payee (personnel by «name – national ID»: ID and card filled in), amount, method, card/account, tracking no, بابت, notes, receipt files (owner 'payment', synced like the others).

## 1.4.0 (built 2026-12-08, not released)
- اسکن button in every receipt dialog (WIA scanner → JPEG in work\scans, attached at once; friendly error when no scanner).
- New menu group گیت پاس. Migration 0010: gp_pass (staff/guest), gp_medical, gp_class, gp_request.
- لیست اصلی: one row per person (personnel details merged, any cell editable), expiry = date + days, red expired / orange ≤ 7 days.
- سفارش گیت پاس: new / renew / guest request, rows picked by person, saved and printed in the workbook's A4 layout; توضیحات = latest طب کار + کلاس ایمنی by national ID; history reprint.
- مهمان, طب کار, کلاس ایمنی pages; import from گیت پاس.xlsx (59 staff, 4 guests, 2365 medical, 1398 class; re-import adds nothing).
## 1.5.0 (built 2026-12-08, not released)
- Migration 0011: letter, entry_form, entry_item (pre_migration backup is automatic). Receipt owner 'letter'.
- نامه‌ها page: every letter kept; new letter = next number of the Shamsi year, today, last recipient; fields: number, date, پیوست دارد/ندارد, recipient title + name, subject, greeting, body, closing, signer (احمدرضا کاروان or سرپرست کارگاه شمع سازی / عنایت اله محمودیان مهر). Word output = letter 99.docx (embedded, gitignored) with header and body replaced: same fonts (B Titr / B Mitra / B Nazanin) and letterhead.
- Import of the old letters (.docx: header number/date/پیوست parsed, body split into fields, original file attached) and the signed scans (PDF named by number, attached as «اسکن n.pdf»): 87 letters + 25 scans; re-import adds nothing. Letter 86's header date 1405/07/31 does not exist → stored as 1405/07/30 with a note.
- ورود کالا به سایت page: forms with J1 «PM/1405/n» (next number automatic), J2 date, up to 24 item rows; Excel output = form 20.xlsx (embedded, gitignored, the drawn strike-out picture removed), one A4 page. Import of the old forms (14).- بیمه پیمانکاران page: contractor + date range (default last month) → everyone of that contractor present in attendance that range with details from پرسنل and days present; print / PDF in the layout of بیمه پیمانکار\4.xlsx (A4 landscape, blank تایید/امضا columns, three signature boxes). Tested against تیر 1405: دورقی's 18 people match the workbook exactly.

## Release 1.5.0 (2026-12-08)
- Published on the user's OK: all work since 1.1.1 (search, exits/assets, statements, payments, gate pass, letters, ورودی, بیمه, فرم خام, statement month-end dates) as one release: https://github.com/chobakk/pile-compile/releases/tag/v1.5.0
- The DB is not in this (public) repo. Sync is not set up on this PC yet (no sync.key): the user sets it up in تنظیمات with a private repo and their own token.

## Release 1.6.0 (2026-12-08)
- فرم خام - کلی: forms as one PDF per sheet, plain look again (branch feat/raw-forms). https://github.com/chobakk/pile-compile/releases/tag/v1.6.0

## Release 1.6.1 (2026-12-08)
- هزینه و درآمد import (مالی.xlsx) attaches receipt files from the رسید folder beside it: every رسید column of a row, stray trailing dot («232.jpg.»), a bare number whose link is hidden («249» → رسید\249.*), old absolute links by file name.
- Also fills existing مساعده (all stages, matched by the first-stage text) and any expense that names receipts but has none yet; rows that already have files are left alone, so re-import adds nothing.
- Tested on a copy of the live DB: 203 expenses, 300 files (195 expense, 105 advance); 2nd run 0. Not attached: 14.bmp (107 MB > 15 MB limit), 3 advances whose cell is a note.
- fin_import takes an optional `path` (tests via --api).

## 1.7.0 (built 2026-12-08, not released): data package inside the update
- dotnet\data-src\ (gatepass\گیت پاس.xlsx, fin\مالی.xlsx + fin\رسید\* (all files: receipt limit raised 15 → 300 MB, so 14.bmp 107 MB is in), letters\*.docx + scans *.pdf) is zipped and AES-256 encrypted by build.ps1
  with the password in dotnet\data.pass (both gitignored) → resource data.pcdata (exe ~171 MB; DB grows to ~290 MB). The release repo is public: the package is only readable with the password.
- Startup (real app, after the update check): a package whose SHA-256 is not in app_setting data_pack asks for the password once («بعداً» = next start),
  pre_import backup, then gp_import / fin_import / letter_import (all skip what the DB has), then stores the hash. Test: `--db <copy> --data-pack` with env PILECOMPILE_DATA_PASS.
- Tested on live DB copies: wrong password → nothing changed; this PC → +203 expenses, 9 incomes, 300 receipts; 2nd run 0; emptied gate/letter tables (other PC) → all back (63/2365/1398, 86 letters + 25 scans).
- Schema changes already travel with every update (Migrate.cs); فرم خام PDFs are embedded resources since 1.6.0.

## Release 1.7.0 (2026-12-08)
- Data package release, built from a clean copy (HEAD + 1.7.0 files): the uncommitted «حذف اطلاعات یک بازه» (period_delete) work of another session is NOT in it. https://github.com/chobakk/pile-compile/releases/tag/v1.7.0

## 1.7.2 (built 2026-12-09, not released): گزارشات menu
- New menu group گزارشات; first report «نفر روز و تولید کلی» (route rep_mandays, src\ApiReport.cs): pours per part/length + present person-days per contractor per Shamsi month.
  اردیبهشت–مهر 1405 = the user's گزارش.xlsx figures (hard-coded); آبان 1405 → month of the latest attendance/daily report = DB. The DB has no محمودیان حوضچه / در اختیار شرکت split: DB months put every محمودیان day under تولید شمع. Excel via the table's own button.
- New reports = one route in ApiReport.cs + one page + one NAV entry under 'گزارشات'.

## Release 1.9.4 (2026-12-09)
- Update download/install progress on screen (PR #1). Built on this PC like 1.9.3: no data package (data-src/data.pcdata set aside during build), usage.key taken from the 1.9.3 exe. https://github.com/chobakk/pile-compile/releases/tag/v1.9.4
- Phone edits (1.9.21, Phone.cs): `--phone-apply <ops.json> <outfile>` applies one phone file to the --db copy (no backup) and writes phone_op.
