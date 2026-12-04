"""Where everything lives. Portable: data sits beside the exe (see docs/decisions.md #2)."""
import os
import sys
from pathlib import Path

APP_NAME = "PILE COMPILE"
APP_VERSION = "0.3.2"
UPDATE_REPO = "chobakk/pile-compile"  # GitHub Releases this exe updates from (Settings can change it)
DB_FILENAME = "pile-compile.db"

FROZEN = getattr(sys, "frozen", False)
# Bundled read-only resources (fonts, migrations): inside the exe when frozen, the project otherwise.
RESOURCE_DIR = Path(getattr(sys, "_MEIPASS", Path(__file__).resolve().parents[2]))
ICON = RESOURCE_DIR / "app" / "resources" / "icon.png"
LOGO = RESOURCE_DIR / "app" / "resources" / "logo.jpg"  # Ehdas logo, packed into the exe (build.bat)


def data_dir() -> Path:
    """Folder holding the live DB (beside the exe). PILE_COMPILE_HOME overrides (tests)."""
    if os.environ.get("PILE_COMPILE_HOME"):
        return Path(os.environ["PILE_COMPILE_HOME"])
    if FROZEN:
        return Path(sys.executable).resolve().parent
    return RESOURCE_DIR / "data"


def db_path() -> Path:
    return data_dir() / DB_FILENAME


def work_dir() -> Path:
    """Backups, logs and staged updates: kept out of the exe folder (which holds only the exe and the DB)."""
    if FROZEN and not os.environ.get("PILE_COMPILE_HOME"):
        return Path(os.environ.get("LOCALAPPDATA") or Path.home()) / "PileCompile"
    return data_dir()


def backups_dir() -> Path:
    return work_dir() / "backups"


def logs_dir() -> Path:
    return work_dir() / "logs"


def exports_dir() -> Path:
    """Default folder offered in save dialogs; never created by the app."""
    docs = Path.home() / "Documents"
    return docs if docs.is_dir() else Path.home()


def ensure_dirs() -> None:
    """Create data folders and prove the folder is writable. Raises PermissionError with a Persian message."""
    for d in (data_dir(), backups_dir(), logs_dir()):
        d.mkdir(parents=True, exist_ok=True)
    probe = data_dir() / ".write-test"
    try:
        probe.write_text("ok", encoding="utf-8")
        probe.unlink()
    except OSError as e:
        raise PermissionError(
            f"پوشه برنامه قابل نوشتن نیست:\n{data_dir()}\n\n"
            "برنامه را در پوشه‌ای مثل Desktop یا D:\\PileCompile کپی کنید (نه Program Files و نه فلش قفل‌شده)."
        ) from e


def font_dir() -> Path:
    return RESOURCE_DIR / "app" / "resources" / "fonts"


def migrations_dir() -> Path:
    return RESOURCE_DIR / "migrations"
