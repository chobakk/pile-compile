"""Step 4 parity: the same generated workbooks (shaped like the company's files, people taken from the real DB) are
planned and committed by Python 0.3.5 (import_service + the ImporterPage commit flow) and by PileCompile.exe;
the plans (every row: action, label, detail, errors, warnings) and then every table are compared.
python -I -X utf8 parity_import.py <exe> <source-db> <work-dir>
"""
import json, os, shutil, sqlite3, subprocess, sys
from pathlib import Path

exe, src, work = sys.argv[1:4]
work = Path(work)
py_home, cs_db, xl = work / "py", work / "cs.db", work / "xl"
for d in (py_home, xl):
    shutil.rmtree(d, ignore_errors=True)
    d.mkdir(parents=True)
shutil.copy(src, py_home / "pile-compile.db")
os.environ["PILE_COMPILE_HOME"] = str(py_home)
sys.path.insert(0, r"D:\CLAUDE\pile-compile")
from openpyxl import Workbook  # noqa: E402
from app.core.database import dispose, init_database  # noqa: E402

init_database()
dispose()
shutil.copy(py_home / "pile-compile.db", cs_db)
init_database()
from app.services import import_service as imp  # noqa: E402


def make_nid(base9):
    s = sum(int(base9[i]) * (10 - i) for i in range(9)) % 11
    return base9 + str(s if s < 2 else 11 - s)


def book(name, sheets):
    wb = Workbook()
    wb.remove(wb.active)
    for sname, rows in sheets.items():
        ws = wb.create_sheet(sname)
        for r in rows:
            ws.append(r)
    wb.save(xl / name)
    return xl / name


con = sqlite3.connect(py_home / "pile-compile.db")
emps = con.execute("SELECT first_name, last_name, national_id, job_title FROM employee WHERE active=1 AND contractor_id=1 ORDER BY id LIMIT 6").fetchall()
khosh = con.execute("SELECT first_name, last_name, national_id FROM employee WHERE active=1 AND contractor_id=2 ORDER BY id LIMIT 2").fetchall()
N1, N2, N3 = make_nid("006200700"), make_nid("106200711"), make_nid("206200722")
(f0, l0, n0, j0), (f1, l1, n1, j1), (f2, l2, n2, _), (f3, l3, n3, _), (f4, l4, n4, _), (f5, l5, n5, _) = emps
full = lambda f, l: f"{f} {l}"  # noqa: E731

book("بانک اطلاعات پرسنلی.xlsx", {
    "بانک": [
        ["کد ملی", "نام", "نام خانوادگی", "سمت", "کارگاه", "نام پدر", "تاریخ تولد", "شماره همراه", "تعداد فرزند"],
        [int(n0), f0, l0, j0, "محمودیان", None, None, None, None],  # unchanged
        [n1, f1.replace("ی", "ي"), l1, "سرپرست جدید", "محمودیان", "علی", "1370/01/05", "09121234567", 2],  # update
        [int(N1), "قاسم", "حیدري", "خاموت زن", "محمودیان", "کریم", None, 9120000000, None],  # new, number nid
        [N2, "امید", "تستی", "آرماتور بند", "خوشرو", None, None, None, None],  # new, other workshop
        ["12345", "بد", "کد", "کارگر", "محمودیان", None, None, None, None],  # bad nid
        [N3, "", "بی‌نام", "کارگر", "ناشناس", None, None, None, None],  # missing first name, unknown workshop
        ["", "", "", "", "", None, None, None, None],
    ],
    "تسویه": [
        ["کد ملی", "نام", "نام خانوادگی", "جنسیت", "سمت", "کارگاه", "نام پدر"],
        [make_nid("306200733"), "توفیق", "تست", "مذکر", 1, "جوشکار", "محمودیان", "کریم"],
    ],
})
book("حقوق.xlsx", {"حقوق کلی": [
    ["ردیف", "نام و نام خانوادگی", "کد ملی", "سمت", "مزد روز کاری", "مزد ساعت کاری"],
    [1, full(f0, l0), int(n0), "برش", 25000000, 2500000],
    [2, "قاسم حیدری", int(N1), "خاموت زن", 18000000.5, None],
    [3, full(f2, l2), n2, "", "۲۲٬۰۰۰٬۰۰۰", None],
    [4, "کسی دیگر", make_nid("406200744"), "", 1000, None],
    [5, full(f3, l3), int(n3), "", "abc", None],
]})
book("مالی.xlsx", {"مساعده تا اخر مهر": [
    ["ردیف", "تاریخ", "نام و نام خانوادگی", "کد ملی", "مبلغ پرداختی\nریال", "شماره حساب / کارت / شبا", "رسید مرحله اول"],
    [1, "1405/07/04", full(f0, l0), int(n0), 100000000, "6037...", "r-1.jpg"],
    [2, "1405/07/20", "قاسم حیدری", int(N1), 50000000, None, None],
    [3, "145/07/21", full(f2, l2), n2, 7000000, 603799, "x"],
    [4, "1406/07/21", full(f2, l2), n2, 7000000, None, None],
    [5, None, None, None, None, None, None],
    [6, "1405/07/22", full(f4, l4), None, 0, None, None],
]})
days = list(range(1, 32))
book("آمار روزانه کلی پرسنل مرداد.xlsx", {"مرداد": [
    ["ردیف", "نام و نام خانوادگی", "کد ملی", *days],
    [1, "قاسم حیدری", int(N1), 1, 3, 10, 11, *[0] * 27],
    [2, full(f0, l0), int(n0), 7, *[0] * 30],
    [3, full(f2, l2), n2, *[1] * 20, None, "غ", *[0] * 9],
    [4, full(f3, l3), int(n3), *[1] * 31],
]})
book("آمار روزانه پرسنل مهر ماه.xlsx", {"آمار برش": [
    ["تاریخ", "نام و نام خانوادگی", "کد ملی", "میلگرد8", "میلگرد10", "خاموت8"],
    ["1405/07/01", "قاسم حیدری", None, 3, None, 1.5],
    ["145/07/02", "قاسم  حیدری", None, 2, 1, None],
    ["1405/07/03", "ناشناس", None, 1, None, None],
    ["1406/06/02", "قاسم حیدری", None, 1, None, None],
    ["1405/07/04", full(f2, l2[:-1] + "ق"), None, 4, None, None],
    ["1405/07/05", full(f4, l4), n4, 0, None, None],
]})
book("امار کلی پیمانکاری تیر ماه.xlsx", {
    "سبد بافی": [
        ["تاریخ", "تعداد نفر", "تعداد سرویس", "پارت1", "پارت2", "قیمت پارت1", "توضیحات"],
        ["1405/04/01", 6, 2, 10, 4, 999, "  یادداشت  "],
        ["1405/04/01", 6, 2, 1, 1, 0, None],
        ["1405/04/02", 5, 1, -1, None, None, None],
        ["1405/04/03", None, None, None, None, None, None],
        ["جمع کل", None, None, 11, 5, None, None],
    ],
    "بتن ریزی": [
        ["تاریخ", "تعداد نفر", "بتن ریزی پارت1 12", "بتن ریزی پارت2 15"],
        ["1405/04/05", 4, 3, 2.5],
        ["1405/04/06", 4, "x", 1],
    ],
})
book("حقوق مهر.xlsx", {"حقوق مهر": [
    ["ردیف", "نام و نام خانوادگی", "کد ملی", "مزد روز کاری", "کارکرد کنتراتی", "کارکرد روزانه", "کسر کار انضباطی", "اضافه کار ساعتی", "کارکرد کنتراتی", "مساعده", "حقوق نهایی"],
    [1, full(f0, l0), int(n0), 25000000, 3, 22, 1, 4.5, 1200000, 100000000, 650000000.4],
    [2, "قاسم حیدری", int(N1), 18000000, None, 20, None, None, None, None, 360000000],
    [3, full(f5, l5), n5, "بد", None, 20, None, None, None, None, 1],
]})
paths = sorted((p for p in xl.iterdir()), key=lambda p: (0 if "بانک" in p.stem else 1, str(p)))


def dump(plans):
    return [{"file": p.file.name, "sheet": p.sheet, "kind": p.kind, "problems": p.problems, "already": p.already_imported,
             "params": {k: (v.isoformat() if hasattr(v, "isoformat") else v) for k, v in p.params.items()},
             "rows": [{"excel_row": r.excel_row, "label": r.label, "detail": r.detail, "action": r.action,
                       "errors": r.errors, "warnings": r.warnings} for r in p.rows]} for p in plans]


# ---- Python: plan, then the ImporterPage commit flow (no backup: it only writes a file)
plans = []
for p in paths:
    plans += imp.plan_file(p)
py_before = dump(plans)
todo = [p for p in plans if p.selected and not p.problems]
emp = [p for p in todo if p.kind == "employees"]
rest = [p for p in todo if p.kind != "employees"]
imp.commit(emp)
rest = [imp.replan(p) for p in rest]
imp.commit([p for p in rest if not p.problems])
plans = [imp.replan(p) for p in plans]
for p in plans:
    p.already_imported = True
py_after = dump(plans)
dispose()

# ---- C#
calls = [["imp_files", {"paths": [str(p) for p in paths]}], ["imp_dump", {}], ["imp_commit", {"backup": "False"}], ["imp_dump", {}]]
(work / "calls.json").write_text(json.dumps(calls, ensure_ascii=False), encoding="utf-8")
subprocess.run([exe, "--db", str(cs_db), "--api-batch", str(work / "calls.json"), str(work / "out.json")], check=True)
ans = json.loads((work / "out.json").read_text(encoding="utf-8"))
for a in ans:
    if "error" in a:
        sys.exit(f"C# error: {a['error']}")
cs_before, cs_after = ans[1]["data"], ans[3]["data"]

fails = 0


def cmp(tag, a, b):
    global fails
    if a != b:
        fails += 1
        if fails <= 25:
            print("DIFF", tag, "\n  py:", json.dumps(a, ensure_ascii=False)[:600], "\n  cs:", json.dumps(b, ensure_ascii=False)[:600])


for name, P, C in (("before", py_before, cs_before), ("after", py_after, cs_after)):
    cmp(f"{name} sheets", [(p["file"], p["sheet"], p["kind"]) for p in P], [(p["file"], p["sheet"], p["kind"]) for p in C])
    for p, c in zip(P, C):
        t = f"{name} {p['sheet']}"
        for k in ("problems", "already", "params"):
            cmp(f"{t} {k}", p[k], c[k])
        cmp(f"{t} nrows", len(p["rows"]), len(c["rows"]))
        for r, s in zip(p["rows"], c["rows"]):
            cmp(f"{t} row {r['excel_row']}", r, s)

SKIP = {"created_at", "updated_at", "at", "id", "imported_at"}
a, b = sqlite3.connect(py_home / "pile-compile.db"), sqlite3.connect(cs_db)
tables = [r[0] for r in a.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT IN ('alembic_version','sqlite_sequence','backup_history')")]
for t in tables:
    cols = [r[1] for r in a.execute(f"PRAGMA table_info({t})") if r[1] not in SKIP]
    q = f"SELECT {', '.join('\"' + c + '\"' for c in cols)} FROM {t}"
    ra = sorted(map(repr, a.execute(q)))  # attendance ids follow Python's set order: compare as multisets
    rb = sorted(map(repr, b.execute(q)))
    if ra != rb:
        fails += 1
        sa, sb = set(ra), set(rb)
        print("TABLE", t, len(ra), len(rb), "\n  py only:", list(sa - sb)[:3], "\n  cs only:", list(sb - sa)[:3])
n = sum(len(p["rows"]) for p in py_before)
print("sheets", len(py_before), "rows", n, "FAILS", fails)
