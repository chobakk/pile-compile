# Pile Compile .NET — rewrite plan (for OK, no code yet)

Python app today: ~7,400 lines (services ~2,600, UI ~3,700), 21 tables, 18 pages, 37 tests, live at ARIANA.
New app: own folder `D:\CLAUDE\PileCompile-NET`, own code. Nothing shared with ARUP Universal / PMS Desk (only the idea: C# + local web page).

## 1. Architecture

| Part | Choice | Why |
|---|---|---|
| Language | C# on .NET Framework 4.8, built with the `csc.exe` already in Windows | no .NET SDK on this PC; no NuGet; runs on every Win10/11 without installing anything |
| Database | the same `pile-compile.db`, opened through `winsqlite3.dll` (SQLite that ships inside Windows 10/11) | no extra DLL; users keep their data; schema stays at Alembic 0006, no table changes |
| Server | `HttpListener` on 127.0.0.1, random port, secret token in the URL | nothing reachable from the network |
| Window | Microsoft Edge in app mode (`msedge --app=...`, own profile in %LOCALAPPDATA%\PileCompile\edge): a plain window, no address bar | keeps it ONE exe. WebView2 needs 3 DLLs beside the exe, and embedding them is what Symantec flagged on PMS Desk |
| UI | plain HTML + CSS + JS embedded in the exe, no framework, no build step; Vazirmatn embedded; RTL | small, offline, fast tables (virtual scrolling: the 480-query slowness goes away because each page = one SQL query) |
| Charts | hand-drawn SVG | v0.3.3 look: grey, one orange accent series |
| Dates / digits | `System.Globalization.PersianCalendar`; Persian digits in every number, input accepts both | |
| Excel in/out | read/write .xlsx with `ZipArchive` + XML (no Excel needed) | |
| PDF | Edge headless `--print-to-pdf` from a print page | Persian text shaping is correct; logos from the DB as now |
| Update | same GitHub release check + progress window; DB backup first; batch-file swap of the exe | |
| Files | exe + DB in one folder; backups, logs, edge profile in %LOCALAPPDATA%\PileCompile (same as now) | |

## 2. Pages (same 18 as now, same order in the side menu)
داشبورد · کنترل پروژه (گزارش روزانه + PDF) · تولید (خوشرو / دورقی) · حضور و غیاب · فرم روزانه (PDF) · کنتراتی پرسنل · پرسنل · پیمانکاران ·
کارکرد و حقوق (حقوق پرسنل، کارکرد هر پیمانکار، مبلغ تولید پرسنل) · روز پرداخت · مساعده (ماه / بدهی هر نفر) · قیمت‌ها ·
ورود از اکسل (پیش‌نمایش جدید / تغییر / بدون تغییر / خطا) · بررسی‌ها · پشتیبان و انتقال (.pcbackup + checksum + pre_restore) · گزارش تغییرات · تنظیمات

## 3. Order of work (show you after each step)
1. **Shell** — exe, server, Edge window, sidebar, theme, read-only pages: پرسنل، پیمانکاران، قیمت‌ها، گزارش تغییرات. You check the look and speed first.
2. **Money engine** — payroll, روز پرداخت, مساعده/بدهی, contractor pay, personnel piecework (incl. برش share-cut), services ⌈n÷5⌉. Parity test (below) must be zero difference before going on.
3. **Entry pages** — تولید, کنتراتی, حضور (+ناهار), فرم روزانه, کنترل پروژه + PDFs, Excel exports.
4. **Excel import** — the biggest piece (895 lines in Python); parity on the real Excel files.
5. **Rest** — dashboard, checks, backup/restore, settings, audit writes, update.
6. **Build + field test** — Symantec check on this PC, run beside the Python app on a DB copy, then release only on your OK.

## 4. How I prove the numbers match
- Work only on copies of `D:\CLAUDE\_tmp\pilecompile_rar\app\pile-compile.db` (the original is never opened for writing).
- **Read parity:** a Python script calls the real service functions for every month (payroll_month, carried_debt, pay_day, advance_balances, contractor_pay / contractor_summary for both contractors, personnel_sheets, dashboard, checks) and writes JSON. The C# exe has a hidden `--dump` switch that writes the same JSON. A diff must show 0 differences (whole rials, same rows).
- **Write parity:** the same script of actions (import the same Excel folder, set attendance, set a price, add a مساعده, recompute payroll) runs on copy A with Python and copy B with C#; then every table is dumped sorted and diffed (timestamps ignored).
- The Python tests' edge cases (share-cut, importer, daily form) become C# self-checks.

## 5. Needs your answer
1. **Update path for the customer:** release the C# exe in the same GitHub repo as `PileCompile.exe`, so the Python app updates itself into the new app (no visit needed)? Or a new repo + manual install once?
2. **Edge app window** (one exe) OK, or do you want a WebView2 window (exe + 3 DLLs)?
3. **Real Excel files** for import parity: where is a copy of the customer's folder (E:\KAR)?

## Risk (honest)
This rebuilds a working, live app. Until step 6 passes, ARIANA keeps the Python app; the new one does not touch their DB until parity is zero.
Rough size: ~4–5k lines C#/JS, several sessions.
