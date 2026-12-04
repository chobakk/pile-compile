"""Contractor daily reports, per-person piecework, attendance grid, payroll history, dashboard figures.
Basket, pour and operation quantities are kept apart: they are never added together."""
from collections import defaultdict
from datetime import date

from sqlalchemy import func, select

from app.core.database import session_scope
from app.models import (Advance, Attendance, AuditLog, Contractor, DailyReport, DailyReportLine, Employee, PayrollRecord,
                        PieceworkEntry, Price, WageRate, WorkItem)
from app.services.audit_service import audit, snapshot
from app.services.employee_service import ValidationError
from app.utils.jalali import jalali_month_range

DAILY_GROUPS = {"basket": ["basket", "consumption"], "concrete": ["concrete", "consumption"]}


def work_items(groups: list[str] | None = None, per_person: bool | None = None) -> list[WorkItem]:
    with session_scope() as s:
        q = select(WorkItem).where(WorkItem.active.is_(True)).order_by(WorkItem.sort)
        if groups:
            q = q.where(WorkItem.group.in_(groups))
        if per_person is not None:
            q = q.where(WorkItem.per_person.is_(per_person))
        return list(s.scalars(q))


def contractor_kind(c: Contractor) -> str | None:
    return {"سبد باف": "basket", "بتن ریز": "concrete"}.get((c.workshop_label or "").strip())


# ------------------------------------------------------------------ daily reports
def list_reports(start: date, end: date, contractor_id: int | None = None) -> list[dict]:
    with session_scope() as s:
        q = select(DailyReport, Contractor.name).join(Contractor).where(DailyReport.report_date.between(start, end))
        if contractor_id:
            q = q.where(DailyReport.contractor_id == contractor_id)
        out = []
        for rep, cname in s.execute(q.order_by(DailyReport.report_date.desc(), Contractor.name)):
            lines = {s.get(WorkItem, l.work_item_id).code: l.quantity for l in rep.lines}
            out.append({"id": rep.id, "date": rep.report_date, "contractor": cname, "contractor_id": rep.contractor_id,
                        "headcount": rep.headcount, "transport": rep.transport_count, "lines": lines,
                        "notes": rep.notes, "problems": rep.problems})
        return out


def get_report(report_id: int) -> dict:
    with session_scope() as s:
        rep = s.get(DailyReport, report_id)
        return {"id": rep.id, "date": rep.report_date, "contractor_id": rep.contractor_id, "headcount": rep.headcount,
                "transport": rep.transport_count, "notes": rep.notes, "problems": rep.problems,
                "lines": {l.work_item_id: l.quantity for l in rep.lines}}


def save_report(data: dict, report_id: int | None = None) -> int:
    """data: date, contractor_id, headcount, transport, notes, problems, lines {work_item_id: qty}."""
    if not data.get("date"):
        raise ValidationError("تاریخ گزارش الزامی است")
    if not data.get("contractor_id"):
        raise ValidationError("پیمانکار را انتخاب کنید")
    for k in ("headcount", "transport"):
        if (data.get(k) or 0) < 0:
            raise ValidationError("تعداد نمی‌تواند منفی باشد")
    if any(q < 0 for q in data.get("lines", {}).values()):
        raise ValidationError("مقدار منفی مجاز نیست")
    with session_scope() as s:
        dup = s.scalar(select(DailyReport).where(DailyReport.report_date == data["date"],
                                                 DailyReport.contractor_id == data["contractor_id"],
                                                 DailyReport.id != (report_id or 0)))
        if dup:
            raise ValidationError("برای این پیمانکار در این تاریخ قبلاً گزارش ثبت شده؛ همان را ویرایش کنید")
        rep = s.get(DailyReport, report_id) if report_id else DailyReport()
        old = {**snapshot(rep), "lines": {str(l.work_item_id): l.quantity for l in rep.lines}} if report_id else None
        if not report_id:
            s.add(rep)
        rep.report_date, rep.contractor_id = data["date"], data["contractor_id"]
        rep.headcount, rep.transport_count = data.get("headcount"), data.get("transport")
        rep.notes, rep.problems = data.get("notes"), data.get("problems")
        have = {l.work_item_id: l for l in rep.lines}
        for wid, q in data.get("lines", {}).items():
            if q:
                if wid in have:
                    have[wid].quantity = q
                else:
                    rep.lines.append(DailyReportLine(work_item_id=wid, quantity=q))
            elif wid in have:
                rep.lines.remove(have[wid])
        s.flush()
        new = {**snapshot(rep), "lines": {str(l.work_item_id): l.quantity for l in rep.lines}}
        audit(s, "update" if old else "create", "production", rep, old, new if old else None,
              summary=f"گزارش روزانه {data['date']}")
        return rep.id


# ------------------------------------------------------------------ piecework
def list_piecework(start: date, end: date, employee_id: int | None = None) -> list[dict]:
    with session_scope() as s:
        q = (select(PieceworkEntry, Employee, WorkItem).join(Employee).join(WorkItem)
             .where(PieceworkEntry.work_date.between(start, end)))
        if employee_id:
            q = q.where(PieceworkEntry.employee_id == employee_id)
        tab = _price_table()
        return [{"id": p.id, "date": p.work_date, "employee": e.full_name, "national_id": e.national_id,
                 "employee_id": e.id, "item": w.title, "group": w.group, "quantity": p.quantity, "notes": p.notes,
                 "amount": _value(tab, w, p.work_date, p.quantity)}
                for p, e, w in s.execute(q.order_by(PieceworkEntry.work_date.desc(), Employee.last_name))]


def save_piecework(work_date: date, employee_id: int, quantities: dict[int, float], notes: str | None = None) -> None:
    if not work_date or not employee_id:
        raise ValidationError("تاریخ و پرسنل الزامی است")
    if any(q < 0 for q in quantities.values()):
        raise ValidationError("مقدار منفی مجاز نیست")
    with session_scope() as s:
        have = {p.work_item_id: p for p in s.scalars(select(PieceworkEntry).where(
            PieceworkEntry.work_date == work_date, PieceworkEntry.employee_id == employee_id))}
        for wid, q in quantities.items():
            if wid in have:
                old = have[wid].quantity
                if q:
                    have[wid].quantity, have[wid].notes = q, notes
                else:
                    s.delete(have[wid])
                audit(s, "update", "piecework", have[wid], {"quantity": old}, {"quantity": q})
            elif q:
                p = PieceworkEntry(work_date=work_date, employee_id=employee_id, work_item_id=wid, quantity=q, notes=notes)
                s.add(p)
                s.flush()
                audit(s, "create", "piecework", p, summary=f"تولید پرسنل {work_date}")


# ------------------------------------------------------------------ attendance
def attendance_month(year: int, month: int, contractor_id: int | None) -> tuple[list[date], list[dict]]:
    first, last = jalali_month_range(year, month)
    days = [date.fromordinal(o) for o in range(first.toordinal(), last.toordinal() + 1)]
    with session_scope() as s:
        q = select(Employee).order_by(Employee.last_name)
        if contractor_id:
            q = q.where(Employee.contractor_id == contractor_id)
        emps = list(s.scalars(q))
        marks, lunch = defaultdict(dict), defaultdict(set)
        for a in s.scalars(select(Attendance).where(Attendance.work_date.between(first, last),
                                                     Attendance.employee_id.in_([e.id for e in emps]))):
            marks[a.employee_id][a.work_date] = a.status
            if a.lunch:
                lunch[a.employee_id].add(a.work_date)
        rows = [{"id": e.id, "name": e.full_name, "national_id": e.national_id, "job": e.job_title,
                 "contractor_id": e.contractor_id, "marks": marks[e.id], "lunch": lunch[e.id]} for e in emps if e.active or marks[e.id]]
    return days, rows


def set_attendance(employee_id: int, work_date: date, status: str | None) -> None:
    """status None removes the mark. One record per person per day (unique constraint)."""
    if status not in (None, "present", "absent", "leave", "mission"):
        raise ValidationError("وضعیت حضور نامعتبر است")
    with session_scope() as s:
        a = s.scalar(select(Attendance).where(Attendance.employee_id == employee_id, Attendance.work_date == work_date))
        old = a.status if a else None
        if old == status:
            return
        if a and status is None:
            s.delete(a)
        elif a:
            a.status = status
        else:
            a = Attendance(employee_id=employee_id, work_date=work_date, status=status)
            s.add(a)
            s.flush()
        audit(s, "update", "attendance", a, {"status": old}, {"status": status}, summary=f"حضور {work_date}")


def set_lunch(employee_id: int, work_date: date, on: bool) -> None:
    """ناهار on request (خوشرو). Needs an attendance mark that day."""
    with session_scope() as s:
        a = s.scalar(select(Attendance).where(Attendance.employee_id == employee_id, Attendance.work_date == work_date))
        if not a:
            raise ValidationError("برای این روز حضور ثبت نشده است")
        if a.lunch != on:
            audit(s, "update", "attendance", a, {"lunch": a.lunch}, {"lunch": on}, summary=f"ناهار {work_date}")
            a.lunch = on


def latest_month() -> tuple[int, int] | None:
    """Jalali (year, month) of the newest report/attendance/piecework date, so screens open on real data."""
    import jdatetime
    with session_scope() as s:
        ds = [s.scalar(select(func.max(c)).where(c <= date.today())) for c in
              (DailyReport.report_date, Attendance.work_date, PieceworkEntry.work_date)]
    ds = [d for d in ds if d]
    if not ds:
        return None
    j = jdatetime.date.fromgregorian(date=max(ds))
    return j.year, j.month


# ------------------------------------------------------------------ payroll history
def services_for(headcount: int | None) -> int:
    """Khoshro staff transport (سرویس ایاب‌وذهاب): every 5 people present is one service, leftovers one more (user rule)."""
    return -(-(headcount or 0) // 5)


def service_price() -> int:
    from app.services import settings_service
    return int(settings_service.get("service_price", 10_000_000) or 0)  # rial; 10M per service in the Khoshro file


# ------------------------------------------------------------------ payroll calculated in the app
# Months with an imported «کارکرد» file keep the sheet's numbers (already paid). Every later month is calculated here
# (user 1405/09/14: "do all calculations in app"), with the formula of the کارکرد files.
PAY_INPUTS = ("contract_days", "disciplinary_h", "hourly_deduction_h", "incentive_ot_h", "hourly_ot_h")
MANUAL_CDAYS = "روز کنتراتی دستی"  # notes marker: the user typed contract days, don't recount them
FIXED_PAY = {"1741869137": 750_000_000}  # مصطفی داودی: fixed monthly pay in every کارکرد file 1405/02–07


def _next(y: int, m: int) -> tuple[int, int]:
    return (y + 1, 1) if m == 12 else (y, m + 1)


def _app_months(until: tuple[int, int]) -> list[tuple[int, int]]:
    """Months to calculate: after the last imported payroll month, up to `until` and never past this month."""
    import jdatetime
    t = jdatetime.date.today()
    until = min(until, (t.year, t.month))
    with session_scope() as s:
        last = s.execute(select(PayrollRecord.year, PayrollRecord.month).where(PayrollRecord.source == "import")
                         .order_by(PayrollRecord.year.desc(), PayrollRecord.month.desc()).limit(1)).first()
        if not last:
            first = s.scalar(select(func.min(Attendance.work_date)))
            if not first:
                return []
            j = jdatetime.date.fromgregorian(date=first)
            last = (j.year, j.month - 1) if j.month > 1 else (j.year - 1, 12)
    out, ym = [], _next(*last)
    while ym <= until:
        out.append(ym)
        ym = _next(*ym)
    return out


def _calc(r: PayrollRecord, nid: str) -> None:
    """کارکرد formula: hours = (present − contract days) × 10 − deductions + overtime; pay = hours × wage/10 + piecework."""
    g = lambda k: getattr(r, k) or 0
    r.final_hours = (g("attendance_days") - g("contract_days")) * 10 - g("disciplinary_h") - g("hourly_deduction_h") \
        + g("incentive_ot_h") + g("hourly_ot_h")
    if nid in FIXED_PAY:
        r.final_pay = FIXED_PAY[nid]
    else:
        r.final_pay = round(r.final_hours * r.daily_wage / 10) + g("piecework_amount") if r.daily_wage else None


def compute_payroll(year: int, month: int) -> None:
    """Write (or refresh) the month's payroll rows (source «app») for محمودیان's people from attendance, piecework,
    wages and prices. Hour adjustments and typed contract days are kept; everything else is recalculated."""
    a, b = jalali_month_range(year, month)
    kol = {r["national_id"]: r["total"] for r in personnel_sheets(a, b)["کل"]["rows"]}
    with session_scope() as s:
        if s.scalar(select(func.count()).where(PayrollRecord.year == year, PayrollRecord.month == month,
                                               PayrollRecord.source == "import")):
            return
        mah = s.scalar(select(Contractor.id).where(Contractor.workshop_label == "محمودیان"))
        present = dict(s.execute(select(Attendance.employee_id, func.count()).where(
            Attendance.work_date.between(a, b), Attendance.status == "present").group_by(Attendance.employee_id)).all())
        # contract days: piecework days the person is marked present (never more than present days)
        pdays = dict(s.execute(select(PieceworkEntry.employee_id, func.count(func.distinct(PieceworkEntry.work_date)))
                               .join(Attendance, (Attendance.employee_id == PieceworkEntry.employee_id)
                                     & (Attendance.work_date == PieceworkEntry.work_date) & (Attendance.status == "present"))
                               .where(PieceworkEntry.work_date.between(a, b)).group_by(PieceworkEntry.employee_id)).all())
        pdays |= {k: 0 for k in s.scalars(select(PieceworkEntry.employee_id).where(
            PieceworkEntry.work_date.between(a, b))) if k not in pdays}  # piecework only: still on the payroll
        have = {r.employee_id: r for r in s.scalars(select(PayrollRecord).where(
            PayrollRecord.year == year, PayrollRecord.month == month))}
        ids = (set(present) | set(pdays) | set(have))
        for e in s.scalars(select(Employee).where(Employee.id.in_(ids), Employee.contractor_id == mah)):
            r = have.get(e.id) or PayrollRecord(employee_id=e.id, year=year, month=month, source="app")
            if r.id is None:
                s.add(r)
            r.daily_wage = s.scalar(select(WageRate.daily_wage).where(
                WageRate.employee_id == e.id, WageRate.effective_from <= b,
                (WageRate.effective_to.is_(None)) | (WageRate.effective_to >= a)).order_by(WageRate.effective_from.desc()))
            r.attendance_days = present.get(e.id, 0)
            if r.notes != MANUAL_CDAYS:
                r.contract_days = pdays.get(e.id, 0)
            r.piecework_amount = kol.get(e.national_id, 0)
            _calc(r, e.national_id)


def ensure_payroll(until: tuple[int, int]) -> None:
    for ym in _app_months(until):
        compute_payroll(*ym)


def set_payroll_input(employee_id: int, year: int, month: int, key: str, value: float | None) -> None:
    """A typed hour adjustment or contract days on a calculated month. Empty contract days = count them again."""
    if key not in PAY_INPUTS:
        raise ValidationError("این ستون قابل ویرایش نیست")
    if value is not None and value < 0:
        raise ValidationError("مقدار منفی مجاز نیست")
    with session_scope() as s:
        r = s.scalar(select(PayrollRecord).where(PayrollRecord.employee_id == employee_id, PayrollRecord.year == year,
                                                 PayrollRecord.month == month))
        if not r or r.source == "import":
            raise ValidationError("حقوق این ماه از فایل «کارکرد» وارد شده و پرداخت شده است؛ قابل ویرایش نیست")
        old = getattr(r, key)
        setattr(r, key, value or 0)
        if key == "contract_days":
            r.notes = MANUAL_CDAYS if value is not None else None
        audit(s, "update", "payroll", r, {key: old}, {key: value}, summary=f"کارکرد {year}/{month:02d}")
    compute_payroll(year, month)


def payroll_month(year: int, month: int) -> list[dict]:
    """Payroll history plus the month's advances (مساعده from مالی), which are deducted from the pay (user rule)."""
    ensure_payroll((year, month))
    adv = advance_totals(*jalali_month_range(year, month))
    debt = carried_debt(year, month)
    with session_scope() as s:
        q = (select(PayrollRecord, Employee).join(Employee)
             .where(PayrollRecord.year == year, PayrollRecord.month == month).order_by(Employee.last_name))
        out = []
        for p, e in s.execute(q):
            a = adv.get(e.id, 0) or (p.advance or 0)
            d = debt.get(e.id, 0)
            net = (p.final_pay or 0) - a - d
            row = {"employee_id": e.id, "name": e.full_name, "national_id": e.national_id, "job": e.job_title, **{
                k: getattr(p, k) for k in ("daily_wage", "attendance_days", "contract_days", "disciplinary_h",
                                           "hourly_deduction_h", "incentive_ot_h", "hourly_ot_h", "final_hours",
                                           "piecework_amount", "final_pay", "source")},
                "advance": a, "debt": d, "net_pay": net, "_color": "bad" if net < 0 else None}
            if p.source == "app" and p.final_pay is None:
                row.update(_color="warn", _tip="مزد روزانه این نفر ثبت نشده؛ حقوق حساب نشد (از صفحه مزد وارد کنید)")
            elif p.notes == MANUAL_CDAYS:
                row["_tip"] = "روز کنتراتی دستی وارد شده؛ برای شمارش خودکار خانه را خالی کنید"
            out.append(row)
        return out


def carried_debt(year: int, month: int) -> dict[int, int]:
    """Debt each person brings into (year, month): a negative net pay (advances > pay) moves to the next month
    (user rule "yes carry"); a positive net is paid out and carries nothing."""
    import jdatetime
    ensure_payroll((year, month - 1) if month > 1 else (year - 1, 12))
    start = jalali_month_range(year, month)[0]
    per = {}  # (employee_id, (y, m)) -> pay minus advances
    with session_scope() as s:
        for eid, y, m, pay, own in s.execute(select(PayrollRecord.employee_id, PayrollRecord.year, PayrollRecord.month,
                                                    PayrollRecord.final_pay, PayrollRecord.advance)
                                             .where((PayrollRecord.year * 100 + PayrollRecord.month) < year * 100 + month)):
            per[(eid, (y, m))] = (pay or 0, own or 0)
        adv = {}
        for eid, d, amt, ticked in s.execute(select(Advance.employee_id, Advance.paid_on, Advance.amount,
                                                    Advance.deducted_on).where(Advance.paid_on < start)):
            j = jdatetime.date.fromgregorian(date=d)
            if ticked:
                continue  # ticked «کسر شد»: already settled outside this app, never deducted again
            adv[(eid, (j.year, j.month))] = adv.get((eid, (j.year, j.month)), 0) + amt
    debt = {}
    for key in sorted(set(per) | set(adv), key=lambda k: k[1]):
        pay, own = per.get(key, (0, 0))
        net = pay - (adv.get(key) or own) - debt.get(key[0], 0)
        debt[key[0]] = -net if net < 0 else 0
    return {k: v for k, v in debt.items() if v}


# ------------------------------------------------------------------ advances (مساعده)
def latest_advance_month() -> tuple[int, int] | None:
    import jdatetime
    with session_scope() as s:
        d = s.scalar(select(func.max(Advance.paid_on)).where(Advance.paid_on <= date.today()))
    return (jdatetime.date.fromgregorian(date=d).year, jdatetime.date.fromgregorian(date=d).month) if d else None


def advance_totals(start: date, end: date) -> dict[int, int]:
    """Advances to deduct from pay in the period; ticked «کسر شد» ones are already settled and left out."""
    with session_scope() as s:
        return dict(s.execute(select(Advance.employee_id, func.sum(Advance.amount))
                              .where(Advance.paid_on.between(start, end), Advance.deducted_on.is_(None))
                              .group_by(Advance.employee_id)).all())


def list_advances(start: date, end: date) -> list[dict]:
    with session_scope() as s:
        q = (select(Advance, Employee).join(Employee).where(Advance.paid_on.between(start, end))
             .order_by(Advance.paid_on.desc()))
        paid = _payroll_keys(s)
        return [{"id": a.id, "date": a.paid_on, "name": e.full_name, "national_id": e.national_id, "job": e.job_title,
                 "amount": a.amount, "account": a.account, "receipt": a.receipt, "notes": a.notes,
                 **_advance_status(a, paid)} for a, e in s.execute(q)]


def _payroll_keys(s) -> set:
    return set(s.execute(select(PayrollRecord.employee_id, PayrollRecord.year, PayrollRecord.month)).all())


def _advance_status(a: Advance, paid: set) -> dict:
    """An advance is settled when ticked «کسر شد» (settled outside, never deducted here) or that month's payroll,
    which deducts it, exists."""
    import jdatetime
    j = jdatetime.date.fromgregorian(date=a.paid_on)
    if a.deducted_on:
        return {"deducted": True, "status": "کسر شد (تیک)"}
    if (a.employee_id, j.year, j.month) in paid:
        return {"deducted": True, "status": f"کسر از حقوق {j.year}/{j.month:02d}"}
    return {"deducted": False, "status": "باز – کسر نشده", "_color": "warn"}


def set_deducted(advance_ids: list[int], deducted: bool) -> int:
    """Tick / untick «کسر شد» on advances; returns how many changed."""
    n = 0
    with session_scope() as s:
        for a in s.scalars(select(Advance).where(Advance.id.in_(advance_ids))):
            new = (a.deducted_on or date.today()) if deducted else None
            if new != a.deducted_on:
                old = a.deducted_on
                a.deducted_on = new
                audit(s, "update", "advances", a, {"deducted_on": str(old)}, {"deducted_on": str(new)},
                      summary="مساعده کسر شد" if deducted else "مساعده کسر نشده")
                n += 1
    return n


def advance_balances() -> list[dict]:
    """What each person owes us now: advances not yet taken from a pay, plus any debt a payroll carried forward
    (advances bigger than the pay). One row per person."""
    import jdatetime
    t = jdatetime.date.today()
    nxt = (t.year + (t.month == 12), t.month % 12 + 1)
    owed = carried_debt(*nxt)  # everything up to the end of this month
    with session_scope() as s:
        paid = _payroll_keys(s)
        per = {}
        for a, e in s.execute(select(Advance, Employee).join(Employee).order_by(Advance.paid_on)):
            r = per.setdefault(e.id, {"employee_id": e.id, "name": e.full_name, "national_id": e.national_id,
                                      "job": e.job_title, "open_count": 0, "open_amount": 0, "total": 0,
                                      "last": None, "_avatar": e.full_name, "open_ids": []})
            r["total"] += a.amount
            r["last"] = a.paid_on
            if not _advance_status(a, paid)["deducted"]:
                r["open_count"] += 1
                r["open_amount"] += a.amount
                r["open_ids"].append(a.id)
    for r in per.values():
        r["owed"] = owed.get(r["employee_id"], 0)
        if r["owed"]:
            r["_color"] = "bad"
    return sorted(per.values(), key=lambda r: (-r["owed"], -r["open_amount"], r["name"]))


def save_advance(paid_on: date, employee_id: int, amount: int, account: str | None = None,
                 notes: str | None = None) -> None:
    if not paid_on or not employee_id:
        raise ValidationError("تاریخ و پرسنل الزامی است")
    if not amount or amount <= 0:
        raise ValidationError("مبلغ باید بیشتر از صفر باشد")
    with session_scope() as s:
        a = Advance(paid_on=paid_on, employee_id=employee_id, amount=int(amount), account=account, notes=notes)
        s.add(a)
        s.flush()
        audit(s, "create", "advances", a, summary=f"مساعده {int(amount):,} ریال")


def payroll_months() -> list[tuple[int, int]]:
    ensure_payroll((9999, 12))
    with session_scope() as s:
        return list(s.execute(select(PayrollRecord.year, PayrollRecord.month).distinct()
                              .order_by(PayrollRecord.year.desc(), PayrollRecord.month.desc())))


# ------------------------------------------------------------------ dashboard
def dashboard(start: date, end: date) -> dict:
    """All figures from the database for [start, end]. Keys say what each number is."""
    with session_scope() as s:
        def qty(prefix):
            return dict(s.execute(select(WorkItem.code, func.sum(DailyReportLine.quantity))
                                  .join(DailyReportLine).join(DailyReport)
                                  .where(DailyReport.report_date.between(start, end), WorkItem.code.like(prefix + "%"))
                                  .group_by(WorkItem.code)).all())
        pours, baskets = qty("pour_"), qty("basket_")
        heads = dict(s.execute(select(Contractor.name, func.sum(DailyReport.headcount)).join(DailyReport)
                               .where(DailyReport.report_date.between(start, end)).group_by(Contractor.name)).all())
        transport = s.scalar(select(func.sum(DailyReport.transport_count)).where(DailyReport.report_date.between(start, end))) or 0
        present = s.scalar(select(func.count(Attendance.id)).where(Attendance.work_date.between(start, end),
                                                                   Attendance.status == "present")) or 0
        workforce = dict(s.execute(select(Contractor.name, func.count(Employee.id)).join(Employee)
                                   .where(Employee.active.is_(True)).group_by(Contractor.name)).all())
        active = s.scalar(select(func.count(Employee.id)).where(Employee.active.is_(True))) or 0
        # monthly series (by Jalali month) of pours, for the chart
        series = defaultdict(lambda: defaultdict(float))
        for d, code, q in s.execute(select(DailyReport.report_date, WorkItem.code, DailyReportLine.quantity)
                                    .join(DailyReportLine, DailyReportLine.report_id == DailyReport.id)
                                    .join(WorkItem).where(WorkItem.code.like("pour_%"),
                                                          DailyReport.report_date.between(start, end))):
            import jdatetime
            j = jdatetime.date.fromgregorian(date=d)
            series[(j.year, j.month)][code] += q
        # people present per day, last 30 days of the range (for the attendance trend chart)
        last = min(end, date.today())
        first30 = date.fromordinal(last.toordinal() - 29)
        per_day = dict(s.execute(select(Attendance.work_date, func.count(Attendance.id))
                                 .where(Attendance.work_date.between(max(start, first30), last),
                                        Attendance.status == "present").group_by(Attendance.work_date)).all())
        # piecework: people with the most working days in the range (quantities mix units, so count days)
        top = s.execute(select(Employee.first_name, Employee.last_name, Employee.job_title,
                               func.count(func.distinct(PieceworkEntry.work_date)).label("n"))
                        .join(PieceworkEntry).where(PieceworkEntry.work_date.between(start, end))
                        .group_by(Employee.id).order_by(func.count(func.distinct(PieceworkEntry.work_date)).desc())
                        .limit(6)).all()
        today_present = s.scalar(select(func.count(Attendance.id)).where(Attendance.work_date == date.today(),
                                                                          Attendance.status == "present")) or 0
        recent = [(a.at, a.summary or f"{a.action} {a.module}") for a in
                  s.scalars(select(AuditLog).order_by(AuditLog.id.desc()).limit(12))]
    return {"pours": pours, "baskets": baskets, "headcount_days": heads, "transport": transport,
            "present_person_days": present, "workforce": workforce, "active_employees": active,
            "monthly_pours": {k: dict(v) for k, v in sorted(series.items())}, "recent": recent,
            "present_per_day": [(date.fromordinal(o), per_day.get(date.fromordinal(o), 0))
                                for o in range(max(start, first30).toordinal(), last.toordinal() + 1)],
            "top_piecework": [(f"{a} {b}", job, n) for a, b, job, n in top], "today_present": today_present}


def person_history(employee_id: int) -> dict:
    """Person file: everything about one national ID, newest first."""
    import jdatetime
    months = defaultdict(lambda: {"present": 0, "absent": 0, "leave": 0, "mission": 0})
    with session_scope() as s:
        for d, st in s.execute(select(Attendance.work_date, Attendance.status).where(Attendance.employee_id == employee_id)):
            j = jdatetime.date.fromgregorian(date=d)
            months[(j.year, j.month)][st] = months[(j.year, j.month)].get(st, 0) + 1
        adv = [{"date": a.paid_on, "amount": a.amount, "account": a.account, "receipt": a.receipt, "notes": a.notes}
               for a in s.scalars(select(Advance).where(Advance.employee_id == employee_id).order_by(Advance.paid_on.desc()))]
        pay_months = list(s.execute(select(PayrollRecord.year, PayrollRecord.month)
                                    .where(PayrollRecord.employee_id == employee_id)))
        nid = s.get(Employee, employee_id).national_id
    pay = [{"month": f"{y}/{m:02d}", **r} for y, m in sorted(pay_months, reverse=True)
           for r in payroll_month(y, m) if r["national_id"] == nid]
    return {"attendance": [{"month": f"{y}/{m:02d}", **v} for (y, m), v in sorted(months.items(), reverse=True)],
            "piecework": list_piecework(date(1900, 1, 1), date(2200, 1, 1), employee_id),
            "payroll": pay, "advances": adv}


# ------------------------------------------------------------------ prices (dated: a change starts on a day)
PRICE_GROUPS = {"basket": "سبد بافی (خوشرو)", "concrete": "بتن ریزی (دورقی)",  # عملیات بتن ریزی not priced (user)
                "rebar_cut": "برش میلگرد", "stirrup": "خاموت", "box_weld": "فول جوش باکس", "box_assembly": "مونتاژ باکس"}


def price_list(on: date | None = None) -> list[dict]:
    """Every priced kind of work with its price on a day (default today)."""
    on = on or date.today()
    with session_scope() as s:
        cur = {p.work_item_id: p for p in s.scalars(select(Price).where(
            Price.effective_from <= on, (Price.effective_to.is_(None)) | (Price.effective_to >= on)))}
        items = s.scalars(select(WorkItem).where(WorkItem.active.is_(True), WorkItem.group.in_(PRICE_GROUPS))
                          .order_by(WorkItem.sort, WorkItem.id))
        return [{"id": w.id, "group": PRICE_GROUPS[w.group], "item": w.title, "unit": w.unit,
                 "price": cur[w.id].unit_price if w.id in cur else None,
                 "basis": {"per_meter": "هر متر شمع", "per_piece": f"هر {w.unit}"}[cur[w.id].basis] if w.id in cur else "",
                 "since": cur[w.id].effective_from if w.id in cur else None} for w in items]


def price_history(work_item_id: int) -> list[dict]:
    with session_scope() as s:
        return [{"from": p.effective_from, "to": p.effective_to, "price": p.unit_price, "notes": p.notes}
                for p in s.scalars(select(Price).where(Price.work_item_id == work_item_id)
                                   .order_by(Price.effective_from.desc(), Price.id.desc()))
                if not p.effective_to or p.effective_to >= p.effective_from]  # voided same-day rows hidden


def price_on(work_item_id: int, on: date) -> int | None:
    with session_scope() as s:
        return s.scalar(select(Price.unit_price).where(
            Price.work_item_id == work_item_id, Price.effective_from <= on,
            (Price.effective_to.is_(None)) | (Price.effective_to >= on)).order_by(Price.effective_from.desc()))


def set_price(work_item_ids: int | list[int], unit_price: int, start: date, end: date | None = None,
              notes: str | None = None) -> None:
    """Price for a period, past or future: [start, end]. Without an end it lasts until the next price change after
    `start`. Overlapped prices are trimmed around the period, so all work in it is valued at the new price.
    Rows are never edited in place or deleted: a replaced row is voided (to < from) and its kept parts are re-added."""
    from datetime import timedelta
    day = timedelta(days=1)
    ids = [work_item_ids] if isinstance(work_item_ids, int) else list(work_item_ids)
    if not ids or not start:
        raise ValidationError("کار و تاریخ شروع الزامی است")
    if end and end < start:
        raise ValidationError("تاریخ پایان قبل از تاریخ شروع است")
    if unit_price is None or unit_price < 0:
        raise ValidationError("قیمت نمی‌تواند منفی باشد")
    live = (Price.effective_to.is_(None)) | (Price.effective_to >= Price.effective_from)
    with session_scope() as s:
        for wid in ids:
            item = s.get(WorkItem, wid)
            rows = s.scalars(select(Price).where(Price.work_item_id == wid, live).order_by(Price.effective_from)).all()
            stop = end or next((r.effective_from - day for r in rows if r.effective_from > start), None)
            basis = rows[0].basis if rows else ("per_meter" if item.group in ("basket", "concrete") else "per_piece")
            for r in rows:
                if r.effective_from > (stop or date.max) or (r.effective_to and r.effective_to < start):
                    continue  # outside the period
                if r.effective_from < start:
                    s.add(Price(work_item_id=wid, unit_price=r.unit_price, basis=r.basis, effective_from=r.effective_from,
                                effective_to=start - day, notes=r.notes))
                if stop and (r.effective_to is None or r.effective_to > stop):
                    s.add(Price(work_item_id=wid, unit_price=r.unit_price, basis=r.basis, effective_from=stop + day,
                                effective_to=r.effective_to, notes=r.notes))
                r.effective_to = r.effective_from - day  # voided
            p = Price(work_item_id=wid, unit_price=int(unit_price), basis=basis, effective_from=start, effective_to=stop,
                      notes=notes)
            s.add(p)
            s.flush()
            audit(s, "create", "prices", p, summary=f"قیمت {item.title}: {int(unit_price):,} ریال از {start}"
                                                    + (f" تا {stop}" if stop else ""))


# ------------------------------------------------------------------ money: quantity × the price on that day
def _price_table() -> dict[int, list[tuple]]:
    live = (Price.effective_to.is_(None)) | (Price.effective_to >= Price.effective_from)
    out = defaultdict(list)
    with session_scope() as s:
        for p in s.scalars(select(Price).where(live)):
            out[p.work_item_id].append((p.effective_from, p.effective_to, p.unit_price, p.basis))
    return out


def _hit(tab, item: WorkItem, d: date) -> tuple[int, str] | None:
    """(unit price, basis) in force for item on day d."""
    return next(((u, b) for f, t, u, b in tab.get(item.id, ()) if f <= d and (t is None or t >= d)), None)


def _length(item: WorkItem, basis: str) -> int:
    """Per-meter prices are × the pile length (12 / 15) in the item code."""
    return int(item.code.rsplit("_", 1)[1]) if basis == "per_meter" else 1


def _value(tab, item: WorkItem, d: date, qty) -> int | None:
    """Money for qty of item on day d."""
    hit = _hit(tab, item, d)
    if hit is None or not qty:
        return None
    unit, basis = hit
    return round(qty * _length(item, basis) * unit)


PERSON_SHEETS = [("برش", "rebar_cut"), ("خاموت", "stirrup"), ("فول جوش", "box_weld"), ("مونتاژ", "box_assembly")]


def _share_cut(entries: list[tuple]) -> list[tuple]:
    """برش is crew work, for pay only: on a day, each item's quantity is summed over everyone who cut that day and
    split evenly between them. entries: (item, employee, date, qty, notes) -> (..., pay_qty); qty stays as entered.
    Other groups pay what was entered."""
    out, tot, own, crew = [], defaultdict(float), {}, defaultdict(dict)
    for w, e, d, qty, notes in entries:
        if w.group != "rebar_cut":
            out.append((w, e, d, qty, notes, qty))
            continue
        tot[(d, w)] += qty or 0
        own[(d, w, e.id)] = (qty, notes)
        crew[d][e.id] = e
    for (d, w), t in tot.items():
        out += [(w, e, d, *own.get((d, w, e.id), (0, None)), t / len(crew[d])) for e in crew[d].values()]
    return sorted(out, key=lambda x: (x[2], x[1].last_name or ""))


def personnel_sheets(start: date, end: date) -> dict:
    """Like «آمار روزانه پرسنل <ماه>.xlsx»: per sheet one row per person per day, quantity and money per item, total;
    plus «کل»: each person's month total per sheet."""
    tab = _price_table()
    with session_scope() as s:
        items = {w.id: w for w in s.scalars(select(WorkItem).where(WorkItem.per_person.is_(True)))}
        q = (select(PieceworkEntry, Employee).join(Employee).where(PieceworkEntry.work_date.between(start, end))
             .order_by(PieceworkEntry.work_date, Employee.last_name))
        rows = defaultdict(dict)  # (group, emp, date) -> row
        kol = {}
        entries = [(items[p.work_item_id], e, p.work_date, p.quantity, p.notes)
                   for p, e in s.execute(q) if p.work_item_id in items]
        for w, e, d, qty, notes, pay_qty in _share_cut(entries):
            r = rows[(w.group, e.id, d)]
            if not r:
                r.update(name=e.full_name, national_id=e.national_id, date=d, employee_id=e.id, total=0,
                         _avatar=e.full_name, notes=None)
            money = _value(tab, w, d, pay_qty)
            if qty:  # a crew member who didn't enter this item keeps a blank cell
                r[f"q_{w.code}"] = (r.get(f"q_{w.code}") or 0) + qty
            r[f"m_{w.code}"] = (r.get(f"m_{w.code}") or 0) + (money or 0)
            r["total"] += money or 0
            r["notes"] = r["notes"] or notes
            k = kol.setdefault(e.id, {"name": e.full_name, "national_id": e.national_id, "total": 0, "_avatar": e.full_name,
                                      **{g: 0 for _, g in PERSON_SHEETS}})
            k[w.group] += money or 0
            k[f"q_{w.group}"] = k.get(f"q_{w.group}", 0) + (qty or 0)
            k["total"] += money or 0
    sheets = {title: {"items": [w for w in sorted(items.values(), key=lambda w: w.sort) if w.group == g],
                      "rows": [r for (gg, _, _), r in rows.items() if gg == g]} for title, g in PERSON_SHEETS}
    sheets["کل"] = {"items": [], "rows": sorted(kol.values(), key=lambda r: -r["total"])}
    return sheets


def contractor_sheet(start: date, end: date, kind: str) -> tuple[list[WorkItem], list[dict]]:
    """Like «امار کلی پیمانکاری <ماه>.xlsx» «سبد بافی» / «بتن ریزی»: per day count and money per part/length,
    services (basket only) and the day's total."""
    tab = _price_table()
    groups = {"basket": ["basket"], "concrete": ["concrete"]}[kind]
    with session_scope() as s:
        items = list(s.scalars(select(WorkItem).where(WorkItem.group.in_(groups), WorkItem.active.is_(True))
                               .order_by(WorkItem.sort)))
        cids = [c.id for c in s.scalars(select(Contractor)) if contractor_kind(c) == kind]
        reps = s.scalars(select(DailyReport).where(DailyReport.report_date.between(start, end),
                                                   DailyReport.contractor_id.in_(cids)).order_by(DailyReport.report_date))
        by_id = {w.id: w for w in items}
        price = service_price()
        out = []
        for rep in reps:
            r = {"id": rep.id, "date": rep.report_date, "contractor_id": rep.contractor_id, "headcount": rep.headcount,
                 "transport": rep.transport_count, "notes": rep.notes, "total": 0}
            for ln in rep.lines:
                w = by_id.get(ln.work_item_id)
                if w:
                    r[f"q_{w.code}"] = ln.quantity
                    m = _value(tab, w, rep.report_date, ln.quantity)
                    r[f"m_{w.code}"] = m
                    r["total"] += m or 0
            if kind == "basket":
                r["service_cost"] = (rep.transport_count or 0) * price or None
                r["total"] += r["service_cost"] or 0
            out.append(r)
    return items, out


def contractor_pay(start: date, end: date, kind: str) -> list[dict]:
    """کارکرد پیمانکار: what was done in the period, at which price, and how much it comes to.
    One row per item and price (a price change mid-month gives two rows); services (basket only) last."""
    tab = _price_table()
    groups = {"basket": ["basket"], "concrete": ["concrete"]}[kind]
    acc = {}
    with session_scope() as s:
        cids = [c.id for c in s.scalars(select(Contractor)) if contractor_kind(c) == kind]
        q = (select(DailyReportLine, DailyReport.report_date, WorkItem).join(DailyReport).join(WorkItem)
             .where(DailyReport.report_date.between(start, end), DailyReport.contractor_id.in_(cids),
                    WorkItem.group.in_(groups)))
        for ln, d, w in s.execute(q):
            if not ln.quantity:
                continue
            unit, basis = _hit(tab, w, d) or (None, None)
            r = acc.setdefault((w.sort, w.id, unit or 0, basis), {
                "item": w.title, "quantity": 0, "meters": None, "unit_price": unit, "_len": _length(w, basis),
                "piece_price": unit * _length(w, basis) if unit is not None else None,
                "basis": {"per_meter": "هر متر", "per_piece": "هر عدد"}.get(basis, "قیمت ثبت نشده"), "amount": None})
            r["quantity"] += ln.quantity
        services = sum(r.transport_count or 0 for r in s.scalars(
            select(DailyReport).where(DailyReport.report_date.between(start, end), DailyReport.contractor_id.in_(cids))))
    rows = []
    for _, r in sorted(acc.items(), key=lambda kv: kv[0][:3]):
        n = r.pop("_len")
        if r["basis"] == "هر متر":
            r["meters"] = r["quantity"] * n
        if r["unit_price"] is not None:
            r["amount"] = round(r["quantity"] * n * r["unit_price"])
        rows.append(r)
    if kind == "basket" and services:
        price = service_price()
        rows.append({"item": "سرویس ایاب‌وذهاب", "quantity": services, "meters": None, "unit_price": price, "piece_price": None,
                     "basis": "هر سرویس", "amount": services * price})
    return rows


def contractor_summary(kind: str, year: int, upto: int) -> tuple[list[tuple[int, int]], list[dict]]:
    """Like the «بتن ریزی» / «سبد بافی» summary in «امار کلی پیمانکاری»: one column per month of the Jalali year
    (up to `upto`, months with reports only) plus «جمع کل»; count rows per part/length, نفر روز, then money rows."""
    months, sheets = [], []
    for m in range(1, upto + 1):
        items, rows = contractor_sheet(*jalali_month_range(year, m), kind)
        if rows:
            months.append((year, m))
            sheets.append(rows)
    if not months:
        return [], []
    main = [w for w in items if w.group in ("basket", "concrete")]

    def row(label, f, money=False):
        r = {"label": label, **{f"m{i}": f(rows) for i, rows in enumerate(sheets)}}
        r["total"] = sum(v or 0 for k, v in r.items() if k.startswith("m"))
        if money:
            r["_color"] = "accent"
        return r

    def qsum(code):
        return lambda rows: sum(r.get(f"q_{code}") or 0 for r in rows)

    def msum(codes):
        return lambda rows: sum(r.get(f"m_{c}") or 0 for r in rows for c in codes)

    out = [row(f"پارت {w.code.split('_')[1][1]} – {w.code.split('_')[2]} متری", qsum(w.code)) for w in main]
    out.append(row("متراژ کل (متر)", lambda rows: sum((r.get(f"q_{w.code}") or 0) * int(w.code.rsplit("_", 1)[1])
                                                     for r in rows for w in main)))
    out.append(row("نفر روز", lambda rows: sum(r.get("headcount") or 0 for r in rows)))
    if kind == "basket":
        out.append(row("تعداد سرویس", lambda rows: sum(r.get("transport") or 0 for r in rows)))
    for length in sorted({w.code.rsplit("_", 1)[1] for w in main}):
        out.append(row(f"مبلغ {length} متری", msum([w.code for w in main if w.code.endswith(f"_{length}")]), True))
    if kind == "basket":
        out.append(row("هزینه سرویس", lambda rows: sum(r.get("service_cost") or 0 for r in rows), True))
    out.append(row("جمع کل (ریال)", lambda rows: sum(r["total"] for r in rows), True))
    return months, out


def pay_day(start: tuple[int, int], end: tuple[int, int]) -> tuple[list[tuple[int, int]], list[dict]]:
    """Like «پرداخت حقوق شهریور مهر.xlsx»: for the chosen months (one or more not-yet-paid months),
    پرداخت = Σ حقوق نهایی − مساعده‌های همان ماه‌ها − بدهی قبلی. A negative result is what the person owes us."""
    months, (y, m) = [], start
    while (y, m) <= end:
        months.append((y, m))
        y, m = (y + 1, 1) if m == 12 else (y, m + 1)
    if not months:
        return [], []
    ensure_payroll(months[-1])
    debt = carried_debt(*months[0])
    adv = advance_totals(jalali_month_range(*months[0])[0], jalali_month_range(*months[-1])[1])
    with session_scope() as s:
        recs = s.execute(select(PayrollRecord, Employee).join(Employee)
                         .where((PayrollRecord.year * 100 + PayrollRecord.month).between(
                             months[0][0] * 100 + months[0][1], months[-1][0] * 100 + months[-1][1])))
        rows = {}
        for p, e in recs:
            r = rows.setdefault(e.id, {"employee_id": e.id, "name": e.full_name, "national_id": e.national_id,
                                       "card_no": e.card_no, "iban": e.iban, "_avatar": e.full_name,
                                       **{f"m{i}": None for i in range(len(months))}})
            r[f"m{months.index((p.year, p.month))}"] = p.final_pay
            r["daily_wage"] = p.daily_wage  # the latest month's wage wins (rows come in any order; fine for display)
    for eid, r in rows.items():
        r["earned"] = sum(r[f"m{i}"] or 0 for i in range(len(months)))
        # advances: the month's payroll import may carry its own figure when no advance rows exist
        r["advance"] = adv.get(eid, 0)
        r["debt"] = debt.get(eid, 0)
        net = r["earned"] - r["advance"] - r["debt"]
        r["pay"], r["owed"] = max(net, 0), max(-net, 0)
        if r["owed"]:
            r["_color"] = "bad"
    return months, sorted(rows.values(), key=lambda r: (-r["pay"], r["owed"], r["name"]))
