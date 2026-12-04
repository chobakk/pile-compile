"""Data checks: problems in the stored data a person should look at. Each row: kind, severity, person/date, detail."""
from collections import defaultdict
from datetime import date

from sqlalchemy import func, select

from app.core.database import session_scope
from app.models import Advance, Attendance, DailyReport, Employee, PieceworkEntry
from app.utils.validators import national_id_checksum_ok


def run() -> list[dict]:
    out = []
    with session_scope() as s:
        emps = s.scalars(select(Employee)).all()
        by_name = defaultdict(list)
        for e in emps:
            if e.active:
                by_name[e.name_key].append(e)
            if e.active and not national_id_checksum_ok(e.national_id):
                out.append({"kind": "کد ملی نامعتبر", "sev": "warn", "name": e.full_name, "national_id": e.national_id,
                            "detail": "رقم کنترل کد ملی درست نیست؛ کد را با کارت ملی چک کنید", "ids": [e.id]})
            if e.active and not e.contractor_id:
                out.append({"kind": "بدون پیمانکار", "sev": "info", "name": e.full_name, "national_id": e.national_id,
                            "detail": "پیمانکار این نفر مشخص نیست", "ids": [e.id]})
        for group in by_name.values():
            if len(group) > 1:
                # the ID that passes the checksum is offered as the one to keep
                group.sort(key=lambda e: not national_id_checksum_ok(e.national_id))
                out.append({"kind": "نفر تکراری", "sev": "bad", "name": group[0].full_name,
                            "national_id": " / ".join(e.national_id for e in group),
                            "detail": "یک نام با چند کد ملی؛ اگر یک نفر است «ادغام» کنید", "ids": [e.id for e in group]})
        today = date.today()
        for model, col, title in ((Attendance, Attendance.work_date, "حضور"), (PieceworkEntry, PieceworkEntry.work_date, "کنتراتی"),
                                  (DailyReport, DailyReport.report_date, "گزارش روزانه"), (Advance, Advance.paid_on, "مساعده")):
            n, last = s.execute(select(func.count(), func.max(col)).where(col > today)).one()
            if n:
                out.append({"kind": "تاریخ آینده", "sev": "bad", "name": title, "national_id": "", "date": last,
                            "detail": f"{n} سابقه با تاریخ بعد از امروز (احتمالاً اشتباه تایپی سال)", "ids": []})
    from app.services import production_service as ps
    with session_scope() as s:
        for d, h, t in s.execute(select(DailyReport.report_date, DailyReport.headcount, DailyReport.transport_count)
                                 .where(DailyReport.transport_count.is_not(None), DailyReport.headcount.is_not(None))):
            if t != ps.services_for(h):
                out.append({"kind": "سرویس نامطابق", "sev": "info", "name": "خوشرو", "national_id": "", "date": d,
                            "detail": f"{h} نفر باید {ps.services_for(h)} سرویس باشد، {t} ثبت شده", "ids": []})
    for y, m in ps.payroll_months():
        for r in ps.payroll_month(y, m):
            if r["net_pay"] < 0:
                out.append({"kind": "خالص منفی", "sev": "warn", "name": r["name"], "national_id": r["national_id"],
                            "detail": f"ماه {y}/{m:02d}: {-r['net_pay']:,} ریال بدهکار (به ماه بعد منتقل می‌شود)", "ids": []})
    order = {"bad": 0, "warn": 1, "info": 2}
    return sorted(out, key=lambda r: order[r["sev"]])
