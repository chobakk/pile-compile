"""Step 2 parity: every money figure, Python 0.3.5 services vs PileCompile.exe --api money_dump, on two copies of one DB.
Payroll months are written to the DB as a side effect, so both sides run the same calls in the same order.
python -I -X utf8 parity_money.py <exe> <source-db> <work-dir> [from 1405/1] [to 1405/10]
"""
import json, os, shutil, subprocess, sys
from datetime import date

exe, src, work = sys.argv[1:4]
frm = sys.argv[4] if len(sys.argv) > 4 else "1405/1"
to = sys.argv[5] if len(sys.argv) > 5 else "1405/10"
py_home, cs_db = os.path.join(work, "py"), os.path.join(work, "cs.db")
shutil.rmtree(py_home, ignore_errors=True)
os.makedirs(py_home)
shutil.copy(src, os.path.join(py_home, "pile-compile.db"))
os.environ["PILE_COMPILE_HOME"] = py_home
sys.path.insert(0, r"D:\CLAUDE\pile-compile")
from app.core.database import dispose, init_database  # noqa: E402
from app.services import production_service as ps  # noqa: E402
from app.utils.jalali import jalali_month_range  # noqa: E402

init_database()  # seed first, then C# gets the identical file
dispose()
shutil.copy(os.path.join(py_home, "pile-compile.db"), cs_db)
init_database()


def norm(v):
    if isinstance(v, dict):
        return {str(k): norm(x) for k, x in v.items() if not str(k).startswith("_") and k != "items"}
    if isinstance(v, (list, tuple)) or hasattr(v, "_mapping"):  # SQLAlchemy Row too
        return [norm(x) for x in v]
    if isinstance(v, date):
        return v.isoformat()
    return v


ym = tuple(map(int, frm.split("/")))
end = tuple(map(int, to.split("/")))
py = {}
while ym <= end:
    a, b = jalali_month_range(*ym)
    k = f"{ym[0]}/{ym[1]}"
    py["payroll " + k] = ps.payroll_month(*ym)
    py["debt " + k] = ps.carried_debt(*ym)
    py["sheets " + k] = {t: s["rows"] for t, s in ps.personnel_sheets(a, b).items()}
    for kind in ("basket", "concrete"):
        py[f"{kind} pay {k}"] = ps.contractor_pay(a, b, kind)
        py[f"{kind} sheet {k}"] = ps.contractor_sheet(a, b, kind)[1]
        months, rows = ps.contractor_summary(kind, *ym)
        py[f"{kind} summary {k}"] = {"months": [m for _, m in months], "rows": rows}
    months, rows = ps.pay_day(ym, ym)
    py["payday " + k] = {"months": months, "rows": rows}
    py["advances " + k] = ps.list_advances(a, b)
    ym = (ym[0] + 1, 1) if ym[1] == 12 else (ym[0], ym[1] + 1)
months, rows = ps.pay_day(tuple(map(int, frm.split("/"))), end)
py["payday all"] = {"months": months, "rows": rows}
py["balances"] = ps.advance_balances()
py["months"] = ps.payroll_months()
py["latest"] = [ps.latest_month(), ps.latest_advance_month()]
py = norm(py)

out = os.path.join(work, "money_cs.json")
subprocess.run([exe, "--db", cs_db, "--api", "money_dump", json.dumps({"from": frm, "to": to}), out], check=True, timeout=600)
j = json.load(open(out, encoding="utf-8"))
if "error" in j:
    raise SystemExit(j["error"])
cs = norm(j["data"])
json.dump(py, open(os.path.join(work, "money_py.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

fails = 0
for k in py:
    if py[k] == cs.get(k):
        continue
    fails += 1
    print("DIFF", k)
    a, b = py[k], cs.get(k)
    if isinstance(a, list) and isinstance(b, list):
        print("  rows py", len(a), "cs", len(b))
        for x, y in zip(a, b):
            if x != y:
                print("  py:", x, "\n  cs:", y)
                break
    else:
        print("  py:", str(a)[:600], "\n  cs:", str(b)[:600])
print("keys", len(py), "FAILS", fails)
sys.exit(1 if fails else 0)
