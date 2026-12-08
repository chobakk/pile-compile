"""Step 1 parity: read-only pages, Python 0.3.5 services vs PileCompile.exe --api, each on its own copy of the real DB.
Run with the Python app's venv:  python -I -X utf8 parity_step1.py <exe> <db-for-csharp> <home-dir-with-db-for-python>
"""
import json, os, subprocess, sys, tempfile

exe, cs_db, py_home = sys.argv[1:4]
os.environ["PILE_COMPILE_HOME"] = py_home
sys.path.insert(0, r"D:\CLAUDE\pile-compile")
from datetime import date  # noqa: E402

from app.core.database import dispose, init_database, session_scope  # noqa: E402
from app.models import AuditLog  # noqa: E402
from app.services import employee_service as es, production_service as ps  # noqa: E402
ACTIONS = {"create": "افزودن", "update": "ویرایش", "deactivate": "غیرفعال‌سازی", "activate": "فعال‌سازی",
           "import": "ورود اکسل", "backup": "پشتیبان", "restore": "بازیابی"}  # copy of app/ui/pages/system.py (no Qt import)
from app.utils.jalali import to_jalali_str  # noqa: E402
from sqlalchemy import select  # noqa: E402

import shutil  # noqa: E402
init_database()  # seeds defaults if missing; then C# gets the very same file
dispose()
shutil.copy(os.path.join(py_home, 'pile-compile.db'), cs_db)
init_database()


def cs(route, args=None):
    out = os.path.join(tempfile.gettempdir(), "pc_api.json")
    subprocess.run([exe, "--db", cs_db, "--api", route, json.dumps(args or {}), out], check=True, timeout=60)
    j = json.load(open(out, encoding="utf-8"))
    if "error" in j:
        raise SystemExit(f"{route}: {j['error']}")
    return j["data"]


j = lambda d, t=False: to_jalali_str(d, t) or None  # noqa: E731
fails = 0


def same(name, py, c):
    global fails
    if py == c:
        print(f"OK   {name} ({len(py) if hasattr(py, '__len__') else ''})")
    else:
        fails += 1
        print(f"DIFF {name}")
        for i, (a, b) in enumerate(zip(py, c)):
            if a != b:
                print("  py:", a, "\n  cs:", b)
                break
        if len(py) != len(c):
            print("  rows py", len(py), "cs", len(c))


for active, arg in ((True, "1"), (False, "0"), (None, None)):
    for cid in [None] + [c.id for c in es.contractors(False)]:
        py = [{"id": e.id, "national_id": e.national_id, "name": e.full_name, "father": e.father_name, "personnel_no": e.personnel_no,
               "job": e.job_title, "contractor": e.contractor.name if e.contractor else None, "mobile": e.mobile,
               "hire": j(e.hire_date), "active": e.active} for e in es.list_employees("", cid, active)]
        c = [{k: r[k] for k in py[0]} if py else r for r in cs("employees", {"active": arg, "contractor": cid})]
        same(f"employees active={active} contractor={cid}", py, c)

people = {}
for e in es.list_employees():
    people[e.contractor_id] = people.get(e.contractor_id, 0) + 1
py = [{"id": c.id, "name": c.name, "label": c.workshop_label, "role": c.role, "people": people.get(c.id, 0), "active": c.active,
       "notes": c.notes} for c in es.contractors(False)]
same("contractors", py, cs("contractors"))

for on in (date(2026, 4, 21), date(2026, 8, 1), date.today(), date(2027, 6, 1)):
    py = [{**r, "since": j(r["since"])} for r in ps.price_list(on)]
    c = cs("prices", {"on": j(on)})
    same(f"prices on {on}", py, [{k: r[k] for k in py[0]} for r in c["rows"]])
    for r in py:
        h = [{**x, "from": j(x["from"]), "to": j(x["to"])} for x in ps.price_history(r["id"])]
        same(f"  history item {r['id']}", h, cs("price_history", {"id": r["id"]}))

with session_scope() as s:
    logs = list(s.scalars(select(AuditLog).order_by(AuditLog.id.desc()).limit(3000)))
    py = []
    for a in logs:
        old, new = a.old_value or {}, a.new_value or {}
        ch = "، ".join(f"{k}: {old.get(k)} ← {new.get(k)}" for k in new) if old and new else ""
        py.append({"at": j(a.at, True), "action": ACTIONS.get(a.action, a.action), "module": a.module,
                   "summary": (a.summary or "") + (f" (دلیل: {a.reason})" if a.reason else ""), "changes": ch[:400]})
same("audit", py, cs("audit"))
print("FAILS", fails)
sys.exit(1 if fails else 0)
