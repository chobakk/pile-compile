"""Backups are interchangeable with the Python app: a C# .pcbackup is read by backup_service.read_backup, a Python one
is read and restored by the exe; the restored DB equals the backup and a pre_restore safety copy exists.
python -I -X utf8 backup_roundtrip.py <exe> <source-db> <work-dir>
"""
import hashlib, json, os, shutil, sqlite3, subprocess, sys
from pathlib import Path

exe, src, work = sys.argv[1:4]
work = Path(work)
shutil.rmtree(work, ignore_errors=True)
(work / "py").mkdir(parents=True)
(work / "cshome").mkdir()
(work / "out").mkdir()
shutil.copy(src, work / "py" / "pile-compile.db")
shutil.copy(src, work / "cs.db")
os.environ["PILE_COMPILE_HOME"] = str(work / "py")
sys.path.insert(0, r"D:\CLAUDE\pile-compile")
from app.core.database import init_database  # noqa: E402
from app.services import backup_service as bs  # noqa: E402

init_database()
env = dict(os.environ, PILECOMPILE_HOME=str(work / "cshome"))


def batch(calls, name):
    (work / f"{name}.json").write_text(json.dumps(calls, ensure_ascii=False), encoding="utf-8")
    subprocess.run([exe, "--db", str(work / "cs.db"), "--api-batch", str(work / f"{name}.json"), str(work / f"{name}.out.json")], check=True, env=env)
    return json.loads((work / f"{name}.out.json").read_text(encoding="utf-8"))


fails = 0
# 1. C# makes a backup; Python validates it
r = batch([["backup_make", {"dir": str(work / "out")}]], "make")
cs_file = work / "out" / r[0]["data"]
info = bs.read_backup(cs_file)
print("C# backup read by Python:", info.computer, info.revision, info.employees)
fails += info.revision != "0006"
# 2. Python makes a backup with a marker change; C# reads and restores it
from app.services import settings_service  # noqa: E402
settings_service.set_value("roundtrip_marker", "py")
py_file = bs.create_backup(work / "out", "manual")
r = batch([["backup_info", {"path": str(py_file)}], ["backup_restore", {"path": str(py_file)}], ["backups", {}]], "restore")
for x in r:
    if "error" in x:
        print("C# error:", x["error"]); fails += 1
print("C# info text:", r[0].get("data", {}).get("text", "")[:120].replace("\n", " | "))
marker = sqlite3.connect(work / "cs.db").execute("SELECT value FROM app_setting WHERE key='roundtrip_marker'").fetchone()
print("marker after restore:", marker)
fails += marker != ('"py"',)
kinds = sorted(x["kind"] for x in r[2]["data"]["rows"])
print("C# backups folder:", kinds)
fails += "ایمنی قبل از بازیابی" not in kinds
# 3. the restored DB (minus the restore's own history rows) equals the backup's DB
import zipfile, tempfile  # noqa: E401,E402
with zipfile.ZipFile(py_file) as z, tempfile.TemporaryDirectory(dir=work) as t:
    z.extract("pile-compile.db", t)
    a, b = sqlite3.connect(Path(t) / "pile-compile.db"), sqlite3.connect(work / "cs.db")
    for tb in ("employee", "attendance", "payroll_record", "price", "app_setting"):
        same = list(a.execute(f"SELECT * FROM {tb} ORDER BY rowid")) == list(b.execute(f"SELECT * FROM {tb} ORDER BY rowid"))
        fails += not same
        print(tb, "equal" if same else "DIFFERENT")
    a.close(); b.close()
print("FAILS", fails)
