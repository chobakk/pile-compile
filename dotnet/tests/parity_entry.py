"""Step 3 parity: the same edits through Python 0.3.5 (services + the page handlers' cell logic) and through
PileCompile.exe --api-batch, on two copies of one DB; then every table is compared (timestamps ignored).
python -I -X utf8 parity_entry.py <exe> <source-db> <work-dir>
"""
import json, os, shutil, sqlite3, subprocess, sys
from datetime import date, timedelta
from types import SimpleNamespace

exe, src, work = sys.argv[1:4]
py_home, cs_db = os.path.join(work, "py"), os.path.join(work, "cs.db")
shutil.rmtree(py_home, ignore_errors=True)
os.makedirs(py_home)
shutil.copy(src, os.path.join(py_home, "pile-compile.db"))
os.environ["PILE_COMPILE_HOME"] = py_home
sys.path.insert(0, r"D:\CLAUDE\pile-compile")
from app.core.database import dispose, init_database  # noqa: E402

init_database()
dispose()
shutil.copy(os.path.join(py_home, "pile-compile.db"), cs_db)
init_database()

from app.services import production_service as ps, project_service as pj  # noqa: E402
from app.ui.pages.production import PieceworkPage, ProductionPage  # noqa: E402
from app.ui.pages.project import ProjectControlPage  # noqa: E402

con = sqlite3.connect(os.path.join(py_home, "pile-compile.db"))
q = lambda sql, *a: con.execute(sql, a).fetchall()  # noqa: E731
cb = q("SELECT id FROM contractor WHERE trim(workshop_label)='سبد باف'")[0][0]
cc = q("SELECT id FROM contractor WHERE trim(workshop_label)='بتن ریز'")[0][0]
items = {w.code: w.id for w in ps.work_items()}
rb = q("SELECT id, report_date FROM daily_report WHERE contractor_id=? ORDER BY report_date DESC LIMIT 1", cb)[0]
rc = q("SELECT id, report_date FROM daily_report WHERE contractor_id=? AND id IN (SELECT report_id FROM daily_report_line) ORDER BY report_date DESC LIMIT 1", cc)[0]
rc_code = q("SELECT w.code FROM daily_report_line l JOIN work_item w ON w.id=l.work_item_id WHERE l.report_id=? AND w.\"group\"='concrete' LIMIT 1", rc[0])[0][0]
free = lambda cid: next(d for d in (date(2026, 12, 9) + timedelta(i) for i in range(60))  # noqa: E731
                        if not q("SELECT 1 FROM daily_report WHERE contractor_id=? AND report_date=?", cid, d.isoformat()))
d1, d2 = free(cb), free(cc)
emp = q("SELECT id FROM employee WHERE active=1 ORDER BY id LIMIT 1")[0][0]
piece_code = q("SELECT code FROM work_item WHERE per_person=1 AND active=1 ORDER BY sort LIMIT 1")[0][0]
piece_ids = [r[0] for r in q("SELECT id FROM work_item WHERE per_person=1 AND active=1 ORDER BY sort LIMIT 2")]
kh = q("""SELECT a.employee_id, a.work_date FROM attendance a JOIN employee e ON e.id=a.employee_id JOIN contractor c ON c.id=e.contractor_id
          WHERE c.name='خوشرو' AND a.status='present' ORDER BY a.work_date DESC LIMIT 1""")[0]
mach = q("SELECT id, total, kind FROM machine WHERE active=1 ORDER BY sort, id LIMIT 1")[0]
pday = date.fromisoformat(rb[1])

prod = SimpleNamespace(cids={"basket": cb, "concrete": cc}, item_ids=items)
piece = SimpleNamespace(item_ids=items)
proj = SimpleNamespace(_date=lambda: pday)
iso = lambda d: d.isoformat()  # noqa: E731
ids = {}

# (label, python call, C# route, C# args); a callable arg is evaluated after the Python step (ids known)
steps = []
def cell(kind, rid, d, key, text):
    steps.append((f"cell {kind} {key}={text!r}",
                  lambda: ProductionPage.save_cell(prod, kind, {"id": rid() if callable(rid) else rid, "date": d}, key, text),
                  "report_cell", lambda: {"kind": kind, "contractor_id": prod.cids[kind], "id": rid() if callable(rid) else rid, "date": iso(d), "key": key, "text": text}))

new_b = lambda: ids.get("b")  # noqa: E731
steps.append(("cell basket headcount new", lambda: ids.__setitem__("b", ProductionPage.save_cell(prod, "basket", {"id": None, "date": d1}, "headcount", "۷")["id"]) or ids["b"],
              "report_cell", lambda: {"kind": "basket", "contractor_id": cb, "id": None, "date": iso(d1), "key": "headcount", "text": "۷"}))
cell("basket", new_b, d1, "q_basket_p1_12", "12")
cell("basket", new_b, d1, "q_basket_p2_15", "3.5")
cell("basket", new_b, d1, "notes", " تست ")
cell("basket", new_b, d1, "transport", "1")
cell("basket", rb[0], date.fromisoformat(rb[1]), "q_basket_p2_15", "25")
cell("basket", rb[0], date.fromisoformat(rb[1]), "headcount", "11")
cell("concrete", rc[0], date.fromisoformat(rc[1]), "q_" + rc_code, "")
cell("concrete", None, d2, "notes", "")
cell("concrete", None, d2, "q_pour_p1_12", "abc")
wid = items["pour_p1_15"]
steps.append(("dialog new concrete", lambda: ps.save_report({"date": d2, "contractor_id": cc, "headcount": 5, "transport": None,
              "lines": {wid: 4.0, items["pour_p2_12"]: 0.0}, "problems": "مشکل", "notes": None}),
              "report_save", lambda: {"id": None, "date": iso(d2), "contractor_id": cc, "headcount": 5, "transport": None,
                                      "lines": {str(wid): 4, str(items["pour_p2_12"]): 0}, "problems": "مشکل", "notes": ""}))
steps.append(("dialog dup", lambda: ps.save_report({"date": d2, "contractor_id": cc, "lines": {}}),
              "report_save", lambda: {"id": None, "date": iso(d2), "contractor_id": cc, "headcount": 0, "transport": None, "lines": {}}))
prow = {"date": d1, "employee_id": emp, "notes": None}
def pcell(key, text):
    def run():
        out = PieceworkPage.save_cell(piece, dict(prow), key, text)
        prow.update(out)
        return out
    snap = {}
    def args():
        return {"date": iso(d1), "employee_id": emp, "key": key, "text": text, "notes": snap.get("notes"), "q": snap.get("q")}
    def run_and_snap():
        snap["notes"] = prow.get("notes")
        snap["q"] = {k: v for k, v in prow.items() if k.startswith("q_")}
        return run()
    steps.append((f"piece {key}={text!r}", run_and_snap, "piece_cell", args))
pcell("q_" + piece_code, "3")
pcell("q_" + piece_code, "2.5")
pcell("notes", "یادداشت")
pcell("q_" + piece_code, "۰")
pcell("q_" + piece_code, "-1")
pcell("notes", "x")
steps.append(("piece dialog", lambda: ps.save_piecework(d2, emp, {piece_ids[0]: 1.0, piece_ids[1]: 0.0}, "n"),
              "piece_save", lambda: {"date": iso(d2), "employee_id": emp, "q": {str(piece_ids[0]): 1, str(piece_ids[1]): 0}, "notes": "n"}))
for st in ("present", "absent", None, "leave", "bogus"):
    steps.append((f"attendance {st}", lambda st=st: ps.set_attendance(emp, d1, st), "set_attendance", lambda st=st: {"employee_id": emp, "date": iso(d1), "status": st}))
kd = date.fromisoformat(kh[1])
for on in (True, True, False):
    steps.append((f"lunch {on}", lambda on=on: ps.set_lunch(kh[0], kd, on), "set_lunch", lambda on=on: {"employee_id": kh[0], "date": iso(kd), "on": str(on)}))
steps.append(("lunch no mark", lambda: ps.set_lunch(emp, d2, True), "set_lunch", lambda: {"employee_id": emp, "date": iso(d2), "on": "True"}))
steps.append(("problems", lambda: pj.save_day(pday, problems="  موانع\nخط دوم "), "save_day", lambda: {"date": iso(pday), "problems": "  موانع\nخط دوم "}))
steps.append(("machine", lambda: ProjectControlPage._save_machine(proj, {"id": mach[0], "total": mach[1], "kind": mach[2]}, "active", "۳"),
              "save_day", lambda: {"date": iso(pday), "machine_id": mach[0], "text": "۳"}))
steps.append(("problems clear", lambda: pj.save_day(pday, problems="   "), "save_day", lambda: {"date": iso(pday), "problems": "   "}))

def norm(v):
    if isinstance(v, dict):
        return {str(k.isoformat() if isinstance(k, date) else k): norm(x) for k, x in v.items()}
    if isinstance(v, (list, tuple, set)):
        return sorted(norm(x) for x in v) if isinstance(v, set) else [norm(x) for x in v]
    if isinstance(v, date):
        return v.isoformat()
    return v

py_out, calls = [], []
for label, fn, route, args in steps:
    try:
        r = fn()
        py_out.append({"data": norm(r)})
    except ValueError as e:
        py_out.append({"error": str(e)})
    calls.append([route, args()])
# read-backs
y, m = 1405, 9
calls.append(["project_day", {"date": iso(pday)}])
py_out.append({"data": norm(pj.day_report(pday))})
calls.append(["attendance", {"month": "1405/9"}])
days, rows = ps.attendance_month(y, m, None)
py_out.append({"data": norm({"rows": rows})})

batch = os.path.join(work, "batch.json")
json.dump(calls, open(batch, "w", encoding="utf-8"), ensure_ascii=False)
out = os.path.join(work, "entry_cs.json")
subprocess.run([exe, "--db", cs_db, "--api-batch", batch, out], check=True, timeout=600)
cs_out = json.load(open(out, encoding="utf-8"))

fails = 0
labels = [s[0] for s in steps] + ["read project_day", "read attendance"]
NUM = (int, float)
def same(a, b):
    if isinstance(a, NUM) and isinstance(b, NUM) and not isinstance(a, bool) and not isinstance(b, bool):
        return float(a) == float(b)
    if isinstance(a, dict) and isinstance(b, dict):
        return all(same(a[k], b.get(k)) for k in a)  # C# may send extra keys (dateJ, logos)
    if isinstance(a, list) and isinstance(b, list):
        return len(a) == len(b) and all(same(x, y) for x, y in zip(a, b))
    return a == b
for lab, p, c in zip(labels, py_out, cs_out):
    if "error" in p or "error" in c:
        ok = p.get("error") == c.get("error")
    elif lab.startswith("read attendance"):
        ok = same({"rows": [{k: r[k] for k in ("id", "name", "marks", "lunch")} for r in p["data"]["rows"]]},
                  {"rows": [{k: r[k] for k in ("id", "name", "marks", "lunch")} for r in c["data"]["rows"]]})
    elif lab.startswith("read") or lab.startswith("cell") or lab.startswith("piece") or lab == "machine":
        ok = same(p["data"], c["data"]) if isinstance(p["data"], dict) else True
    else:
        ok = True
    if not ok:
        fails += 1
        print("DIFF", lab, "\n  py:", str(p)[:500], "\n  cs:", str(c)[:500])

# every table, row by row, timestamps ignored; audit JSON compared as values and as exact text
dispose()
TS = {"created_at", "updated_at", "at"}
a, b = sqlite3.connect(os.path.join(py_home, "pile-compile.db")), sqlite3.connect(cs_db)
fmt = 0
for (t,) in a.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"):
    cols = [r[1] for r in a.execute(f'PRAGMA table_info("{t}")')]
    keep = [c for c in cols if c not in TS]
    sel = f'SELECT {", ".join(chr(34) + c + chr(34) for c in keep)} FROM "{t}" ORDER BY rowid'
    ra, rb_ = a.execute(sel).fetchall(), b.execute(sel).fetchall()
    if t == "audit_log":
        ja = [k for k in keep if k in ("old_value", "new_value")]
        def strip(r):
            r = dict(zip(keep, r))
            for k in ja:
                v = json.loads(r[k]) if r[k] else r[k]
                if isinstance(v, dict):
                    v = {x: y for x, y in v.items() if x not in TS}
                r[k] = v
            return r
        no_ts = lambda r: tuple(json.dumps({k: v for k, v in json.loads(c).items() if k not in TS}, ensure_ascii=True) if isinstance(c, str) and c.startswith("{") else c for c in r)  # noqa: E731
        for x, y in zip(ra, rb_):
            if no_ts(x) != no_ts(y):
                fmt += 1
                if fmt <= 5:
                    print("AUDIT TEXT", t, "\n  py:", x, "\n  cs:", y)
        ra, rb_ = [strip(r) for r in ra], [strip(r) for r in rb_]
    if ra != rb_:
        fails += 1
        print("TABLE DIFF", t, "rows py", len(ra), "cs", len(rb_))
        n = 0
        no_ts = lambda r: tuple(json.dumps({k: v for k, v in json.loads(c).items() if k not in TS}, ensure_ascii=True) if isinstance(c, str) and c.startswith("{") else c for c in r)  # noqa: E731
        for x, y in zip(ra, rb_):
            if no_ts(x) != no_ts(y):
                print("  py:", x, "\n  cs:", y)
                n += 1
                if n == 3:
                    break
        if len(ra) != len(rb_):
            print("  extra py:", ra[len(rb_):][:3], "\n  extra cs:", rb_[len(ra):][:3])
print("steps", len(steps), "audit text diffs", fmt, "FAILS", fails)
sys.exit(1 if fails else 0)
