"""Backups and PC-to-PC transfer.

A backup is one `.pcbackup` file (a zip): `pile-compile.db` + `manifest.json`
(app version, schema revision, source computer, time, last data change).
Workflow: PC A → «پشتیبان برای انتقال» → copy file to PC B → «بازیابی». Same way back.
Restore never overwrites the live DB before (1) the backup is validated and (2) a safety copy is made.
"""
import hashlib
import json
import logging
import platform
import shutil
import sqlite3
import tempfile
import zipfile
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path

from app.core import config

log = logging.getLogger("pile.backup")
EXT = ".pcbackup"
DB_MEMBER = "pile-compile.db"


@dataclass
class BackupInfo:
    path: Path
    created_at: datetime | None
    computer: str
    app_version: str
    revision: str | None
    last_change_at: datetime | None
    employees: int


def _sqlite_copy(src: Path, dst: Path) -> None:
    """Consistent copy even while the app has the DB open (SQLite online backup API)."""
    s, d = sqlite3.connect(src), sqlite3.connect(dst)
    try:
        s.backup(d)
    finally:  # `with sqlite3.connect()` does not close; Windows then can't delete the temp file
        d.close()
        s.close()


def _db_facts(db: Path) -> dict:
    con = sqlite3.connect(f"file:{db}?mode=ro", uri=True)
    try:
        if con.execute("PRAGMA integrity_check").fetchone()[0] != "ok":
            raise ValueError("فایل دیتابیس داخل پشتیبان خراب است (integrity check)")
        names = {r[0] for r in con.execute("SELECT name FROM sqlite_master WHERE type='table'")}
        if not {"alembic_version", "employee", "audit_log"} <= names:
            raise ValueError("این فایل پشتیبانِ برنامه PILE COMPILE نیست")
        rev = con.execute("SELECT version_num FROM alembic_version").fetchone()
        # Real data changes only: backup/restore entries would make every PC look "newer".
        last = con.execute("SELECT max(at) FROM audit_log WHERE action NOT IN ('backup','restore')").fetchone()[0]
        emp = con.execute("SELECT count(*) FROM employee").fetchone()[0]
        return {"revision": rev[0] if rev else None, "last_change_at": last, "employees": emp}
    finally:
        con.close()


def _parse_dt(s):
    return datetime.fromisoformat(s.replace(" ", "T")) if s else None


def live_last_change() -> datetime | None:
    p = config.db_path()
    return _parse_dt(_db_facts(p)["last_change_at"]) if p.exists() else None


def create_backup(dest_dir: Path | None = None, kind: str = "manual", db: Path | None = None) -> Path:
    db = db or config.db_path()
    dest_dir = Path(dest_dir or config.backups_dir())
    dest_dir.mkdir(parents=True, exist_ok=True)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    out = dest_dir / f"PileCompile-{platform.node() or 'pc'}-{stamp}-{kind}{EXT}"
    n = 1
    while out.exists():  # never overwrite an existing backup
        n += 1
        out = dest_dir / f"PileCompile-{platform.node() or 'pc'}-{stamp}-{kind}-{n}{EXT}"
    with tempfile.TemporaryDirectory() as tmp:
        copy = Path(tmp) / DB_MEMBER
        _sqlite_copy(db, copy)
        facts = _db_facts(copy)
        manifest = {
            "app": config.APP_NAME, "app_version": config.APP_VERSION, "kind": kind,
            "created_at": datetime.now().isoformat(timespec="seconds"), "computer": platform.node(),
            "sha256": hashlib.sha256(copy.read_bytes()).hexdigest(), **facts,
        }
        partial = out.with_suffix(".partial")
        with zipfile.ZipFile(partial, "w", zipfile.ZIP_DEFLATED) as z:
            z.write(copy, DB_MEMBER)
            z.writestr("manifest.json", json.dumps(manifest, ensure_ascii=False, indent=2))
        partial.replace(out)
    read_backup(out)  # prove it can be restored before reporting success
    _record(kind, out)
    log.info("Backup written: %s", out)
    return out


def backup_file(db: Path, kind: str) -> Path:
    """Backup before the app's DB layer is up (pre-migration). No history row: DB may be mid-upgrade."""
    return create_backup(config.backups_dir(), kind, db=db)


def read_backup(path: Path) -> BackupInfo:
    """Validate a backup file and describe it. Raises ValueError with a Persian message."""
    path = Path(path)
    try:
        with zipfile.ZipFile(path) as z, tempfile.TemporaryDirectory() as tmp:
            if z.testzip() is not None:
                raise ValueError("فایل پشتیبان ناقص یا خراب است")
            man = json.loads(z.read("manifest.json"))
            z.extract(DB_MEMBER, tmp)
            dbf = Path(tmp) / DB_MEMBER
            if hashlib.sha256(dbf.read_bytes()).hexdigest() != man.get("sha256"):
                raise ValueError("فایل پشتیبان دستکاری یا ناقص شده است (checksum)")
            facts = _db_facts(dbf)
    except (zipfile.BadZipFile, KeyError, json.JSONDecodeError):
        raise ValueError("این فایل، پشتیبان معتبر PILE COMPILE نیست") from None
    return BackupInfo(path, _parse_dt(man.get("created_at")), man.get("computer", "?"), man.get("app_version", "?"),
                      facts["revision"], _parse_dt(facts["last_change_at"]), facts["employees"])


def restore_warning(info: BackupInfo) -> str | None:
    """Text to show if restoring would discard newer work on this computer."""
    live = live_last_change()
    if live and info.last_change_at and live > info.last_change_at:
        from app.utils.jalali import to_jalali_str
        return (f"اطلاعات این کامپیوتر جدیدتر از پشتیبان است!\n"
                f"آخرین تغییر اینجا: {to_jalali_str(live, True)}\n"
                f"آخرین تغییر در پشتیبان: {to_jalali_str(info.last_change_at, True)}\n"
                "با بازیابی، تغییرات بعد از آن تاریخ روی این کامپیوتر کنار گذاشته می‌شوند "
                "(یک نسخه ایمنی از آن‌ها ذخیره می‌شود).")
    return None


def restore_backup(path: Path) -> Path:
    """Validate → safety backup of current DB → swap in. Caller must dispose the engine first and re-init after.
    Returns the safety backup path."""
    from app.core import database
    info = read_backup(path)
    live = config.db_path()
    safety = create_backup(config.backups_dir(), "pre_restore", db=live) if live.exists() else None
    database.dispose()
    with zipfile.ZipFile(path) as z, tempfile.TemporaryDirectory() as tmp:
        z.extract(DB_MEMBER, tmp)
        staged = live.with_suffix(".restoring")
        shutil.copy2(Path(tmp) / DB_MEMBER, staged)
    staged.replace(live)  # atomic on the same volume
    log.info("Restored %s (from %s, %s)", path, info.computer, info.created_at)
    database.init_database()  # migrates an older backup forward if needed
    _record("restore", Path(path), message=f"from {info.computer}")
    return safety


def auto_backup_if_due() -> Path | None:
    """One automatic backup per day, on startup."""
    today = datetime.now().strftime("%Y%m%d")
    if any(today in p.name and p.name.endswith(f"-auto{EXT}") for p in config.backups_dir().glob(f"*{EXT}")):
        return None
    return create_backup(kind="auto")


def list_backups() -> list[Path]:
    return sorted(config.backups_dir().glob(f"*{EXT}"), key=lambda p: p.stat().st_mtime, reverse=True)


def _record(kind: str, path: Path, message: str | None = None) -> None:
    from app.core import database
    from app.models import BackupHistory
    from app.services.audit_service import audit
    if database._Session is None:
        return
    with database.session_scope() as s:
        s.add(BackupHistory(kind=kind, file_path=str(path), size_bytes=path.stat().st_size, message=message))
        audit(s, "restore" if kind == "restore" else "backup", "backup", summary=f"{kind}: {path.name}")
