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
