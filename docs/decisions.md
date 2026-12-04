# Decisions (override the specification)

| # | Date | Decision | Replaces |
|---|---|---|---|
| 1 | 2026-12-03 | Python + PySide6 + SQLite + SQLAlchemy 2 + Alembic + openpyxl + jdatetime + pytest + PyInstaller | §2 (unchanged) |
| 2 | 2026-12-04 | **Portable: one `PileCompile.exe` with `pile-compile.db` beside it.** Move the folder to another PC and it keeps working. `backups/`, `logs/`, `exports/` are created next to the exe. | §3 `%APPDATA%` path; also the older "database inside the exe" idea |
| 3 | 2026-12-03 | Single user, so no login, roles or permissions. Audit log stays. | §16 |
| 4 | 2026-12-04 | Contractor/person/part names follow the real Excel files (خوشرو, دورقی; 4 part/length combinations). | §4, §5 |
| 5 | 2026-12-04 | Rates found in the Excel templates are documented, not seeded, until confirmed. | §13 |

## Portable data rules
- The DB path is `<exe folder>\pile-compile.db`. When running from source it is `<project>\data\pile-compile.db`.
- Never overwrite an existing DB at startup. Migrations run only after an automatic backup.
- If the exe folder is not writable (Program Files, read-only USB), show a clear Persian error and exit; never fall back silently to another location.
- Copy the whole folder (exe + db + backups) to move to another PC. Close the app first.
