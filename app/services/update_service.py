"""Automatic updates. A new version is a «PileCompile.new.exe» in config.work_dir(): downloaded from GitHub Releases
(latest tag compared with APP_VERSION) or dropped there by build.bat. It is swapped in by a small batch file once
this process exits, and the app restarts. The DB beside the exe is never touched (it is backed up first)."""
import json
import os
import subprocess
import sys
import urllib.request
from pathlib import Path

from app.core import config
from app.services import settings_service


def _ver(tag: str) -> tuple:
    return tuple(int(x) for x in tag.lstrip("vV").split(".") if x.isdigit())


def check(timeout: float = 30) -> dict | None:
    """{"version", "url", "notes"} of a newer release, else None. Raises on network errors (caller decides)."""
    repo = (settings_service.get("update_repo", config.UPDATE_REPO) or "").strip()
    if not repo:
        return None
    req = urllib.request.Request(f"https://api.github.com/repos/{repo}/releases/latest",
                                 headers={"Accept": "application/vnd.github+json", "User-Agent": "PileCompile-updater"})
    with urllib.request.urlopen(req, timeout=timeout) as r:  # this office link can take ~16s to reach GitHub
        rel = json.load(r)
    if _ver(rel.get("tag_name", "")) <= _ver(config.APP_VERSION):
        return None
    exe = next((a for a in rel.get("assets", []) if a["name"].lower().endswith(".exe")), None)
    if not exe:
        return None
    return {"version": rel["tag_name"].lstrip("vV"), "url": exe["browser_download_url"], "notes": rel.get("body") or ""}


def _exe() -> Path:
    return Path(sys.executable).resolve()


def _staged(suffix: str) -> Path:
    return config.work_dir() / (_exe().stem + suffix)


def pending() -> Path | None:
    """A downloaded or locally built new exe waiting to be installed (frozen app only)."""
    if not config.FROZEN:
        return None
    new = _staged(".new.exe")
    return new if new.exists() and new.stat().st_size >= 1_000_000 else None


def download(url: str, progress=None) -> None:
    """Download to a temp name, then rename to .new.exe so a half-finished file is never installed.
    progress(done_bytes, total_bytes) is called after every chunk (total 0 = unknown); raising in it cancels."""
    if not config.FROZEN:
        raise RuntimeError("به‌روزرسانی فقط در نسخه exe کار می‌کند")
    exe = _exe()
    part = _staged(".download")
    part.parent.mkdir(parents=True, exist_ok=True)
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "PileCompile-updater"}),
                                timeout=30) as r, open(part, "wb") as f:
        total, done = int(r.headers.get("Content-Length") or 0), 0
        while chunk := r.read(256 * 1024):
            f.write(chunk)
            done += len(chunk)
            if progress:
                progress(done, total)
    if part.stat().st_size < 1_000_000:  # a broken/HTML download must never replace the working exe
        part.replace(_staged(".bad-download"))
        raise RuntimeError("فایل دانلود شده ناقص است")
    part.replace(_staged(".new.exe"))


def install_and_restart() -> None:
    """Back up the DB, then a batch file swaps in .new.exe once this process exits and starts it; caller quits."""
    new = pending()
    if not new:
        raise RuntimeError("نسخه جدیدی برای نصب نیست")
    exe = _exe()
    from app.services import backup_service
    backup_service.create_backup(kind="pre_update")
    old = _staged(".old.exe")
    bat = _staged("-update.bat")
    # wait for this exe to unlock, keep the previous exe as .old.exe in work_dir (rollback), start the new one,
    # then the batch file deletes itself: the exe folder keeps only the exe and the DB
    bat.write_text(f'@echo off\r\nchcp 65001 >nul\r\n:wait\r\ntimeout /t 1 /nobreak >nul\r\n'
                   f'move /y "{exe}" "{old}" >nul 2>&1 || goto wait\r\n'
                   f'move /y "{new}" "{exe}" >nul\r\nstart "" "{exe}"\r\n(goto) 2>nul & del "%~f0"\r\n', encoding="utf-8", newline="")
    # the new exe must not inherit this one-file exe's unpack folder (deleted when we exit → "Failed to load Python DLL")
    env = {k: v for k, v in os.environ.items() if not k.startswith(("_PYI", "_MEIPASS"))}
    env["PYINSTALLER_RESET_ENVIRONMENT"] = "1"
    subprocess.Popen(["cmd", "/c", str(bat)], creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
                     cwd=str(bat.parent), close_fds=True, env=env)
