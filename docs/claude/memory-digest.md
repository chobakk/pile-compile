# What I work on (digest of my Claude Code memory, Dec 2026)

Connection details, logins and machine paths are left out on purpose.

## Data and reports
- **PPC_Progress SQL database**: loads the daily PMS (progress measurement) Excel files; history back-filled
  (683 days, no gaps) plus cost. A Phase 1 twin database exists. PMS level structure LVL 1-7.
- **Daily PMS macros**: RunPMSUpdate -> contractor Data Entry -> Final_Touch. "Capped Entry" caps contractor
  values only when we are ahead; a full catch-up is not used.
- **Contractors (Phase 2-2)**: Ehdas, Farjam, Soleh(iran), Sekaf, Mob, each with daily Excel + PDF reports and
  weekly databases. Weekly figures should come from the daily data wherever possible.
- **Weekly cycle**: daily PMS -> contractors -> 6-month look-ahead -> Remain -> DWG; weekly risk page shows the
  top 10 from the latest file only.
- **Weekly presentation**: a co-worker's xlsm macro makes the pptx; I fill the xlsm from the database.
- **Neo report**: monthly/cumulative PowerPoint deck (PPT first, database after approval).
- **ARUP minimal report**: minimal PPT first, Excel with manual links (no macro) only after the PPT is final.
- **Power BI**: 15-page PPC dashboard; monthly MGR report.
- **Civil estimate file** (technical office): only Sheet1 used, tag x 25 work items.
- **MOM & Letters register**: table, search, OCR, attachments; letter numbering rules from the old Letters Code app.

## Apps (all now delivered inside "ARUP Universal", with auto-update)
- **PMS Desk**: contractor upload, review, PPC approval, signed PDF + Excel export, supervisor signatures.
- **Access Manager**: users, roles, signatures, app registry, bug tickets.
- **Site Monitor**: 3D progress model, S-curves, Navisworks upload, private map notes.
- **PPC Importer**: imports Excel into the database (being ported from Python to C#).
- **PMS MANAGER**: Soleh's own copy on a separate database.
- **Pile Compile**: separate C# app; updates bring only the app, never the data package.
- **ARUP Universal for Android**: phone app + PC sync server, in testing.
- **IT Manager**: ODCC IT platform pilot.
