"""Developer check: plan (and optionally commit) every Excel file under a folder into a throwaway DB.
Usage: python scripts/dry_run_import.py <folder> [--commit]"""
import os, sys, tempfile
from pathlib import Path
sys.stdout.reconfigure(encoding="utf-8")
os.environ.setdefault("PILE_COMPILE_HOME", tempfile.mkdtemp())
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from app.core import database
from app.services import import_service as imp

database.init_database()
root = Path(sys.argv[1])
files = [p for p in sorted(root.rglob("*.xlsx")) if not p.name.startswith("~$")]
emp_first = sorted(files, key=lambda p: "بانک" not in p.name)
for f in emp_first:
    try:
        plans = imp.plan_file(f)
    except Exception as e:
        print("!!", f.relative_to(root), e); continue
    for p in plans:
        c = p.counts()
        print(f"{f.relative_to(root)} [{p.sheet}] {p.kind} y={p.params['year']} m={p.params['month']} c={p.params['contractor_id']} "
              f"rows={len(p.rows)} {c} problems={p.problems}")
        errs = [r for r in p.rows if r.errors][:3]
        for r in errs:
            print("     ERR row", r.excel_row, r.label, r.errors[:2])
    if "--commit" in sys.argv and plans:
        for p in plans:
            if p.kind == "wages": p.params["effective_from"] = __import__("datetime").date(2026, 4, 21); imp.replan(p)
        print("   commit:", imp.commit(plans))
