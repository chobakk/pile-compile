"""Update from GitHub Releases: the latest release's tag (v0.2.0) is compared with APP_VERSION; its .exe asset replaces
the running exe through a small batch file after the app closes. The DB beside the exe is never touched."""
import json
import subprocess
import sys
import urllib.request
from pathlib import Path

from app.core import config
from app.services import settings_service


def _ver(tag: str) -> tuple:
    return tuple(int(x) for x in tag.lstrip("vV").split(".") if x.isdigit())


def check() -> dict | None:
    """{"version", "url", "notes"} of a newer release, else None. Raises on network errors (caller decides)."""
    repo = (settings_service.get("update_repo", config.UPDATE_REPO) or "").strip()
    if not repo:
        return None
    req = urllib.request.Request(f"https://api.github.com/repos/{repo}/releases/latest",
                                 headers={"Accept": "application/vnd.github+json", "User-Agent": "PileCompile-updater"})
    with urllib.request.urlopen(req, timeout=6) as r:
        rel = json.load(r)
    if _ver(rel.get("tag_name", "")) <= _ver(config.APP_VERSION):
        return None
    exe = next((a for a in rel.get("assets", []) if a["name"].lower().endswith(".exe")), None)
    if not exe:
        return None
    return {"version": rel["tag_name"].lstrip("vV"), "url": exe["browser_download_url"], "notes": rel.get("body") or ""}


def download_and_restart(url: str, progress=None) -> None:
    """Download next to the exe, back up the DB, then a batch file swaps the exe once this process exits."""
    if not config.FROZEN:
        raise RuntimeError("به‌روزرسانی فقط در نسخه exe کار می‌کند")
    exe = Path(sys.executable).resolve()
    new = exe.with_name(exe.stem + ".new.exe")
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "PileCompile-updater"}),
                                timeout=30) as r, open(new, "wb") as f:
        total, done = int(r.headers.get("Content-Length") or 0), 0
        while chunk := r.read(256 * 1024):
            f.write(chunk)
            done += len(chunk)
            if progress and total:
                progress(done * 100 // total)
    if new.stat().st_size < 1_000_000:  # a broken/HTML download must never replace the working exe
        new.replace(exe.with_name(exe.stem + ".bad-download"))
        raise RuntimeError("فایل دانلود شده ناقص است")
    from app.services import backup_service
    backup_service.create_backup(kind="pre_update")
    old = exe.with_name(exe.stem + ".old.exe")
    bat = exe.with_name("_update.bat")
    # wait for this exe to unlock, keep the previous exe as .old.exe (rollback), start the new one
    bat.write_text(f'@echo off\r\nchcp 65001 >nul\r\n:wait\r\ntimeout /t 1 /nobreak >nul\r\n'
                   f'move /y "{exe}" "{old}" >nul 2>&1 || goto wait\r\n'
                   f'move /y "{new}" "{exe}" >nul\r\nstart "" "{exe}"\r\n', encoding="utf-8", newline="")
    subprocess.Popen(["cmd", "/c", str(bat)], creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
                     cwd=str(exe.parent), close_fds=True)
    # caller quits the app; the batch keeps retrying until the exe file unlocks
