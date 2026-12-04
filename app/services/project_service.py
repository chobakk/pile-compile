"""کنترل پروژه: «گزارش روزانه گروه اجرایی ساخت شمع» for one day, built from what is entered daily
(contractor reports, attendance) plus the day's problems text and machine counts."""
import json
from datetime import date, timedelta

from sqlalchemy import func, select

from app.core.database import session_scope
from app.models import Attendance, Contractor, DailyReport, DailyReportLine, Employee, Machine, ProjectDay, WorkItem
from app.services import settings_service
from app.services.audit_service import audit

WORK_ROWS = [("basket_p1_12", "بافت کیج پارت 1 - 12 متری"), ("basket_p1_15", "بافت کیج پارت 1 - 15 متری"),
             ("basket_p2_12", "بافت کیج پارت 2 - 12 متری"), ("basket_p2_15", "بافت کیج پارت 2 - 15 متری"),
             ("pour_p1_12", "بتن ریزی پارت 1 - 12 متری"), ("pour_p1_15", "بتن ریزی پارت 1 - 15 متری"),
             ("pour_p2_12", "بتن ریزی پارت 2 - 12 متری"), ("pour_p2_15", "بتن ریزی پارت 2 - 15 متری")]
# role on the sheet -> contractor kind (its daily headcount) or job-title keywords from the personnel bank
STAFF_ROWS = [("آرماتور بند", "basket", None), ("قالب بند و بتن ریز", "concrete", None),
              ("جوشکار", None, ["جوشکار"]), ("خاموت زن", None, ["خاموت"]), ("فورمن", None, ["فورمن"]),
              ("بویلر من", None, ["بویلر"]), ("برش کار", None, ["برش"]), ("اداری و مالی", None, ["اداری", "مالی", "منشی"]),
              ("مدیریت", None, ["مدیریت", "سرپرست"]), ("ایمنی", None, ["ایمنی", "ايمني"])]
DEFAULTS = {"plan_daily_target": 40, "plan_baseline": -576, "plan_baseline_date": "2026-09-23"}  # 1405/07/01


def plan_settings() -> dict:
    return {k: settings_service.get(k, v) for k, v in DEFAULTS.items()}


def _pours_by_day(s, start: date, end: date) -> dict[date, float]:
    q = (select(DailyReport.report_date, func.sum(DailyReportLine.quantity)).join(DailyReportLine).join(WorkItem)
         .where(WorkItem.group == "concrete", DailyReport.report_date.between(start, end))
         .group_by(DailyReport.report_date))
    return {d: q or 0 for d, q in s.execute(q)}


def plan_deviation(s, day: date) -> tuple[float, float]:
    """(today's deviation, overall deviation at the end of day). Only days with piles poured count (user rule:
    a day we were closed is skipped); overall starts from the baseline on the baseline date."""
    p = plan_settings()
    target, base = float(p["plan_daily_target"]), float(p["plan_baseline"])
    since = date.fromisoformat(p["plan_baseline_date"])
    days = _pours_by_day(s, since, day)
    today = days.get(day, 0)
    overall = base + sum(q - target for d, q in days.items() if q)
    return (today - target if today else 0), overall


def machines_on(s, day: date) -> list[dict]:
    """Machine counts for the day: the day's own, else the last saved day before it, else the default."""
    saved = {}
    for pd in s.scalars(select(ProjectDay).where(ProjectDay.day <= day, ProjectDay.machines.is_not(None))
                        .order_by(ProjectDay.day)):
        saved.update({int(k): v for k, v in json.loads(pd.machines).items()})
    out = []
    for m in s.scalars(select(Machine).where(Machine.active.is_(True)).order_by(Machine.sort, Machine.id)):
        act = saved.get(m.id, m.default_active)
        out.append({"id": m.id, "name": m.name, "unit": m.unit, "kind": m.kind, "total": m.total, "active": act,
                    "ready": max(m.total - act, 0) if m.kind == "equipment" else None})
    return out


def day_report(day: date) -> dict:
    with session_scope() as s:
        items = {w.code: w.id for w in s.scalars(select(WorkItem).where(WorkItem.code.in_([c for c, _ in WORK_ROWS])))}

        def qty(where):
            q = (select(WorkItem.code, func.sum(DailyReportLine.quantity))
                 .join(DailyReport, DailyReport.id == DailyReportLine.report_id)
                 .join(WorkItem, WorkItem.id == DailyReportLine.work_item_id).where(where, WorkItem.id.in_(items.values())).group_by(WorkItem.code))
            return dict(s.execute(q).all())
        before, today = qty(DailyReport.report_date < day), qty(DailyReport.report_date == day)
        work = [{"label": t, "before": before.get(c, 0) or 0, "today": today.get(c, 0) or 0, "unit": "عدد"}
                for c, t in WORK_ROWS]
        for w in work:
            w["total"] = w["before"] + w["today"]
        # cages ready and waiting for concrete, per pile type
        for i in range(4):
            work[i]["stock"] = work[i]["total"] - work[i + 4]["total"]

        kinds = {}
        for c in s.scalars(select(Contractor)):
            from app.services.production_service import contractor_kind
            if contractor_kind(c):
                kinds[contractor_kind(c)] = c.id
        heads = dict(s.execute(select(DailyReport.contractor_id, DailyReport.headcount)
                               .where(DailyReport.report_date == day)).all())
        emps = list(s.scalars(select(Employee).where(Employee.active.is_(True))))
        present = set(s.scalars(select(Attendance.employee_id).where(Attendance.work_date == day,
                                                                      Attendance.status == "present")))
        staff = []
        for role, kind, words in STAFF_ROWS:
            if kind:
                cid = kinds.get(kind)
                pres = heads.get(cid) or 0
                staff.append({"role": role, "total": pres, "present": pres})  # the day's headcount, like the sheet
            else:
                who = [e for e in emps if e.contractor_id not in kinds.values()
                       and any(w in (e.job_title or "") for w in words)]
                staff.append({"role": role, "total": len(who), "present": sum(1 for e in who if e.id in present)})

        machines = machines_on(s, day)
        pd = s.get(ProjectDay, day)
        pours_before = sum(w["before"] for w in work[4:])
        pours_today = sum(w["today"] for w in work[4:])
        dev_today, dev_all = plan_deviation(s, day)
        return {"day": day, "work": work, "staff": staff, "machines": machines,
                "staff_total": sum(r["total"] for r in staff), "staff_present": sum(r["present"] for r in staff),
                "pours_before": pours_before, "pours_today": pours_today, "pours_total": pours_before + pours_today,
                "dev_today": dev_today, "dev_all": dev_all, "worked": bool(pours_today),
                "problems": pd.problems if pd else None, "plan": plan_settings()}


def save_day(day: date, problems: str | None = None, machine_id: int | None = None, active: int | None = None) -> None:
    """Save the day's problems text, or one machine's فعال count."""
    if active is not None and active < 0:
        raise ValueError("تعداد نمی‌تواند منفی باشد")
    with session_scope() as s:
        pd = s.get(ProjectDay, day)
        if not pd:
            pd = ProjectDay(day=day)
            s.add(pd)
        old = {"problems": pd.problems, "machines": pd.machines}
        if machine_id is None:
            pd.problems = (problems or "").strip() or None
        else:
            m = json.loads(pd.machines or "{}")
            m[str(machine_id)] = active
            pd.machines = json.dumps(m)
        s.flush()
        audit(s, "update", "project", pd, old, {"problems": pd.problems, "machines": pd.machines},
              summary=f"گزارش روزانه کنترل پروژه {day}")


def logo(side: str) -> bytes | None:
    """Logo image for the PDF header ('right' / 'left'), kept in the database so E:\app stays exe + DB."""
    import base64
    v = settings_service.get(f"project_logo_{side}")
    if v:
        return base64.b64decode(v)
    from app.core import config
    return config.LOGO.read_bytes() if side == "right" and config.LOGO.exists() else None


def set_logo(side: str, data: bytes | None) -> None:
    import base64
    if data and len(data) > 2_000_000:
        raise ValueError("تصویر لوگو بزرگ‌تر از ۲ مگابایت است")
    settings_service.set_value(f"project_logo_{side}", base64.b64encode(data).decode() if data else None)
