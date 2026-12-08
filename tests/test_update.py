"""Update check against a faked GitHub Releases answer."""
import io
import json


def test_newer_release_found_older_ignored(db, monkeypatch):
    from app.core import config
    from app.services import settings_service, update_service as us
    settings_service.set_value("update_repo", "")
    assert us.check() is None  # repo cleared in Settings → never touches the network
    settings_service.set_value("update_repo", "x/y")
    rel = {"tag_name": "v9.0.0", "body": "n", "assets": [{"name": "PileCompile.exe", "browser_download_url": "u"}]}
    monkeypatch.setattr(us.urllib.request, "urlopen", lambda *a, **k: io.BytesIO(json.dumps(rel).encode()))
    assert us.check() == {"version": "9.0.0", "url": "u", "notes": "n"}
    rel["tag_name"] = "v" + config.APP_VERSION
    assert us.check() is None
    assert us._ver("v0.10.0") > us._ver("0.9.9")


def test_waiting_new_exe_is_found_only_when_whole(monkeypatch, tmp_path):
    from app.core import config
    from app.services import update_service as us
    monkeypatch.setattr(config, "FROZEN", True)
    monkeypatch.setenv("PILE_COMPILE_HOME", str(tmp_path))  # work_dir(), where updates are staged
    monkeypatch.setattr(us.sys, "executable", str(tmp_path / "app" / "PileCompile.exe"))
    assert us.pending() is None
    new = tmp_path / "PileCompile.new.exe"  # work_dir() == PILE_COMPILE_HOME in tests
    new.write_bytes(b"x" * 10)  # partial / broken: never installed
    assert us.pending() is None
    new.write_bytes(b"x" * 1_000_000)
    assert us.pending() == new


def test_frozen_app_folder_holds_only_exe_and_db(monkeypatch, tmp_path):
    from app.core import config
    monkeypatch.setattr(config, "FROZEN", True)
    monkeypatch.delenv("PILE_COMPILE_HOME", raising=False)
    monkeypatch.setenv("LOCALAPPDATA", str(tmp_path / "local"))
    monkeypatch.setattr(config.sys, "executable", str(tmp_path / "app" / "PileCompile.exe"))
    app = tmp_path / "app"
    assert config.db_path().parent == app
    for d in (config.backups_dir(), config.logs_dir(), config.work_dir()):
        assert app not in d.parents and d != app


def test_download_reports_progress_and_can_be_cancelled(monkeypatch, tmp_path):
    from app.core import config
    from app.services import update_service as us
    monkeypatch.setattr(config, "FROZEN", True)
    monkeypatch.setenv("PILE_COMPILE_HOME", str(tmp_path))
    monkeypatch.setattr(us.sys, "executable", str(tmp_path / "app" / "PileCompile.exe"))
    src = tmp_path / "release.exe"
    src.write_bytes(b"x" * 1_300_000)
    seen = []
    us.download(src.as_uri(), lambda done, total: seen.append((done, total)))
    assert seen[-1] == (1_300_000, 1_300_000) and len(seen) > 1  # file:// gives Content-Length like GitHub
    assert us.pending() == tmp_path / "PileCompile.new.exe"
    us.pending().unlink()

    def cancel(done, total):
        raise RuntimeError("cancelled")
    try:
        us.download(src.as_uri(), cancel)
    except RuntimeError:
        pass
    assert us.pending() is None  # a cancelled download is never installed
