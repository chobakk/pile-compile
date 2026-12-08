"""Step 5 parity: employee/contractor saves, activate, merge, price changes, settings through Python 0.3.5 services and
through PileCompile.exe --api-batch on two copies of one DB; then checks, dashboard and person files are compared,
and every table (timestamps ignored) with audit JSON as exact text.
python -I -X utf8 parity_ops.py <exe> <source-db> <work-dir>
"""
import json, os, re, shutil, sqlite3, subprocess, sys
from datetime import date, timedelta
from pathlib import Path

exe, src, work = sys.argv[1:4]
work = Path(work)
py_home, cs_db = work / "py", work / "cs.db"
shutil.rmtree(py_home, ignore_errors=True)
py_home.mkdir(parents=True)
shutil.copy(src, py_home / "pile-compile.db")
os.environ["PILE_COMPILE_HOME"] = str(py_home)
sys.path.insert(0, r"D:\CLAUDE\pile-compile")
import jdatetime  # noqa: E402
from app.core.database import dispose, init_database  # noqa: E402

init_database()
dispose()
shutil.copy(py_home / "pile-compile.db", cs_db)
init_database()
from app.services import checks_service, employee_service as es, production_service as ps, settings_service  # noqa: E402
from app.utils.jalali import to_jalali_str  # noqa: E402


def make_nid(base9):
    s = sum(int(base9[i]) * (10 - i) for i in range(9)) % 11
    return base9 + str(s if s < 2 else 11 - s)


def jd(t):
    return None if not t else jdatetime.date(*map(int, t.split("/"))).togregorian()


con = sqlite3.connect(py_home / "pile-compile.db")
q = lambda sql, *a: con.execute(sql, a).fetchall()  # noqa: E731
E1 = q("SELECT id FROM employee WHERE active=1 ORDER BY id LIMIT 1")[0][0]
NEXT = q("SELECT max(id) FROM employee")[0][0] + 1
CNEXT = q("SELECT max(id) FROM contractor")[0][0] + 1
items = {r[1]: r[0] for r in q("SELECT id, code FROM work_item WHERE active=1")}
asm = [r[0] for r in q("SELECT id FROM work_item WHERE active=1 AND \"group\"='box_assembly' ORDER BY sort, id")]
pour = items["pour_p1_12"]
N1, N2 = make_nid("516200700"), make_nid("616200711")
FIELDS = ["national_id", "personnel_no", "first_name", "last_name", "father_name", "gender", "birth_date", "birth_place", "job_title",
          "contractor_id", "mobile", "education", "field_of_study", "marital_status", "children", "address", "postal_code", "hire_date",
          "termination_date", "card_no", "iban", "insurance_no", "notes"]
DATES = ("birth_date", "hire_date", "termination_date")


def emp_args(**kw):  # the dialog sends every field; empty = None
    return {k: kw.get(k, "") for k in FIELDS}


def py_emp(a, eid=None):
    data = {k: (None if a[k] in ("", None) else (jd(a[k]) if k in DATES else int(a[k]) if k in ("contractor_id", "children") else a[k].strip()))
            for k in FIELDS}
    data["children"] = data["children"] or None
    return es.save_employee(data, eid).id


cur_emp = {k: ("" if v is None else str(v)) for k, v in zip(FIELDS, q(f"SELECT {', '.join(FIELDS)} FROM employee WHERE id=?", E1)[0])}
for k in DATES:
    cur_emp[k] = to_jalali_str(date.fromisoformat(cur_emp[k])) if cur_emp[k] else ""
steps = [
    ("emp new", lambda: py_emp(emp_args(national_id=N1, first_name="رضا", last_name="آزمون", contractor_id="1", children="2", hire_date="1405/02/01",
                                        address="تهران", notes=" یادداشت ")),
     "employee_save", emp_args(national_id=N1, first_name="رضا", last_name="آزمون", contractor_id="1", children="2", hire_date="1405/02/01",
                               address="تهران", notes=" یادداشت ")),
    ("emp same", lambda: py_emp(dict(cur_emp), E1), "employee_save", dict(cur_emp, id=E1)),
    ("emp edit", lambda: py_emp(dict(cur_emp, job_title="سرپرست ۲", mobile="0912", birth_date="1370/05/06", children="0"), E1),
     "employee_save", dict(cur_emp, job_title="سرپرست ۲", mobile="0912", birth_date="1370/05/06", children="0", id=E1)),
    ("emp bad nid", lambda: py_emp(emp_args(national_id="1234567890", first_name="الف", last_name="ب")),
     "employee_save", emp_args(national_id="1234567890", first_name="الف", last_name="ب")),
    ("emp dup nid", lambda: py_emp(emp_args(national_id=N1, first_name="الف", last_name="ب")),
     "employee_save", emp_args(national_id=N1, first_name="الف", last_name="ب")),
    ("emp twin", lambda: py_emp(emp_args(national_id=N2, first_name="رضا", last_name="آزمون")),
     "employee_save", emp_args(national_id=N2, first_name="رضا", last_name="آزمون")),
    ("deactivate", lambda: es.set_active(NEXT, False, "تسویه"), "employee_active", {"id": NEXT, "active": "False", "reason": "تسویه"}),
    ("activate", lambda: es.set_active(NEXT, True), "employee_active", {"id": NEXT, "active": "True"}),
    ("att a", lambda: ps.set_attendance(NEXT, date(2026, 11, 1), "present"), "set_attendance", {"employee_id": NEXT, "date": "2026-11-01", "status": "present"}),
    ("att b", lambda: ps.set_attendance(NEXT + 1, date(2026, 11, 1), "absent"), "set_attendance", {"employee_id": NEXT + 1, "date": "2026-11-01", "status": "absent"}),
    ("att c", lambda: ps.set_attendance(NEXT + 1, date(2026, 11, 2), "present"), "set_attendance", {"employee_id": NEXT + 1, "date": "2026-11-02", "status": "present"}),
    ("merge", lambda: es.merge_employees(NEXT, NEXT + 1)["moved"], "merge_only", {"keep": NEXT, "drop": NEXT + 1}),
    ("ctr new", lambda: es.save_contractor({"name": "تست", "workshop_label": " کارگاه تست ", "role": None, "notes": None, "active": True}).id,
     "contractor_save", {"name": "تست", "workshop_label": " کارگاه تست ", "role": "", "notes": "", "active": "True"}),
    ("ctr edit", lambda: es.save_contractor({"name": "تست ۲", "workshop_label": "", "role": "بتن", "notes": "x\n", "active": False}, CNEXT).id,
     "contractor_save", {"id": CNEXT, "name": "تست ۲", "workshop_label": "", "role": "بتن", "notes": "x\n", "active": "False"}),
    ("ctr dup", lambda: es.save_contractor({"name": "محمودیان", "workshop_label": "", "role": None, "notes": None, "active": True}).id,
     "contractor_save", {"name": "محمودیان", "workshop_label": "", "role": "", "notes": "", "active": "True"}),
    ("price past mid", lambda: ps.set_price(pour, 7_000_000, jd("1405/05/10"), None, "اصلاح"),
     "price_set", {"id": pour, "price": "7000000", "start": "1405/05/10", "end": "", "group": "False", "notes": "اصلاح"}),
    ("price window", lambda: ps.set_price(pour, 7_500_000, jd("1405/06/01"), jd("1405/06/15"), None),
     "price_set", {"id": pour, "price": "7500000", "start": "1405/06/01", "end": "1405/06/15", "group": "False", "notes": ""}),
    ("price group", lambda: ps.set_price(asm, 123_456, jd("1405/10/01"), None, None),
     "price_set", {"id": asm[0], "price": "123456", "start": "1405/10/01", "end": "", "group": "True", "notes": ""}),
    ("price bad end", lambda: ps.set_price(pour, 1, jd("1405/06/10"), jd("1405/06/01"), None),
     "price_set", {"id": pour, "price": "1", "start": "1405/06/10", "end": "1405/06/01", "group": "False", "notes": ""}),
    ("settings", lambda: (settings_service.set_value("update_repo", "a/b"), settings_service.set_value("service_price", 12_000_000)),
     "settings_save", {"repo": " a/b/ ", "service_price": "12000000"}),
    ("settings same", lambda: (settings_service.set_value("update_repo", "a/b"), settings_service.set_value("service_price", 12_000_000)),
     "settings_save", {"repo": "a/b", "service_price": "12000000"}),
]

py_res = []
for label, fn, _, _ in steps:
    try:
        r = fn()
        py_res.append(r if isinstance(r, (int, str)) else None)
    except ValueError as e:
        py_res.append({"error": str(e)})
dispose()

# merge_only: the merge route takes a backup first; tests call the service directly through the same route with no backup
calls = []
for label, _, route, args in steps:
    calls.append(["merge", {"ids": [args["keep"], args["drop"]], "no_backup": "True"}] if route == "merge_only" else [route, args])
read = [["checks", {}], ["dashboard", {"preset": "all"}], ["dashboard", {"preset": "year"}], ["person", {"id": E1}], ["person", {"id": NEXT}]]
(work / "calls.json").write_text(json.dumps(calls + read, ensure_ascii=False), encoding="utf-8")
subprocess.run([exe, "--db", str(cs_db), "--api-batch", str(work / "calls.json"), str(work / "out.json")], check=True)
ans = json.loads((work / "out.json").read_text(encoding="utf-8"))

fails = 0


def cmp(tag, a, b):
    global fails
    if a != b:
        fails += 1
        print("DIFF", tag, "\n  py:", json.dumps(a, ensure_ascii=False, default=str)[:700], "\n  cs:", json.dumps(b, ensure_ascii=False, default=str)[:700])


for (label, *_), p, c in zip(steps, py_res, ans):
    cmp(label, p if isinstance(p, dict) else ("ok" if p is None or label.startswith(("deactivate", "activate", "att", "settings", "price")) else p),
        {"error": c["error"]} if "error" in c else ("ok" if label.startswith(("deactivate", "activate", "att", "settings", "price")) else c["data"]))

# read-only views
init_database()
J = lambda d: to_jalali_str(d) if d else None  # noqa: E731
pc = [dict(r, date=J(r.get("date")), ids=list(r["ids"])) for r in checks_service.run()]
cc = [dict(r, date=r.get("date")) for r in ans[len(steps)]["data"]]
cmp("checks", pc, cc)
for k, (s0, e0) in ((1, (date(2000, 1, 1), date(2100, 1, 1))), (2, (jdatetime.date(jdatetime.date.today().year, 1, 1).togregorian(), date.today()))):
    d, c = ps.dashboard(s0, e0), ans[len(steps) + k]["data"]
    for key in ("pours", "baskets", "headcount_days", "transport", "present_person_days", "workforce", "active_employees", "today_present"):
        cmp(f"dash{k} {key}", d[key], c[key])
    cmp(f"dash{k} monthly", [[y, m, v] for (y, m), v in d["monthly_pours"].items()], c["monthly_pours"])
    cmp(f"dash{k} per_day", [[J(x), n] for x, n in d["present_per_day"]], c["present_per_day"])
    cmp(f"dash{k} top", [list(t) for t in d["top_piecework"]], [[r["name"], r["job"], r["n"]] for r in c["top_piecework"]])
    cmp(f"dash{k} recent", [t for _, t in d["recent"]], [r["text"] for r in c["recent"]])
for k, eid in ((3, E1), (4, NEXT)):
    h, c = ps.person_history(eid), ans[len(steps) + k]["data"]
    cmp(f"person{eid} attendance", h["attendance"], c["attendance"])
    cmp(f"person{eid} advances", [dict(a, date=J(a["date"])) for a in h["advances"]], c["advances"])
    cmp(f"person{eid} payroll", h["payroll"], c["payroll"])
    cmp(f"person{eid} piecework", [{"date": J(r["date"]), "group": r["group"], "item": r["item"], "quantity": r["quantity"], "notes": r["notes"]} for r in h["piecework"]], c["piecework"])
dispose()

SKIP = {"created_at", "updated_at", "at", "id"}
a, b = sqlite3.connect(py_home / "pile-compile.db"), sqlite3.connect(cs_db)
for t in [r[0] for r in a.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT IN ('alembic_version','sqlite_sequence','backup_history')")]:
    cols = [r[1] for r in a.execute(f"PRAGMA table_info({t})") if r[1] not in SKIP]
    qq = f"SELECT {', '.join(chr(34) + c + chr(34) for c in cols)} FROM {t} ORDER BY rowid"
    tidy = lambda r: re.sub(r'"updated_at": "[^"]*"', '"updated_at": "…"', repr(r))  # a save takes a second or two: timestamps differ
    ra, rb = list(map(tidy, a.execute(qq))), list(map(tidy, b.execute(qq)))
    if ra != rb:
        fails += 1
        sa, sb = set(ra), set(rb)
        print("TABLE", t, len(ra), len(rb), "\n  py only:", list(sa - sb)[:3], "\n  cs only:", list(sb - sa)[:3])
print("steps", len(steps), "FAILS", fails)
