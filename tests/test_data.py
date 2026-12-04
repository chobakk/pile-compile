"""Database safety, employees, production, attendance, backups."""
from datetime import date

import pytest
from sqlalchemy import func, select
from sqlalchemy.exc import IntegrityError

from conftest import make_nid

NID1, NID2 = make_nid("002345678"), make_nid("123456789")


def _emp(nid=NID1, first="علی", last="رضایی"):
    from app.services import employee_service as es
    return es.save_employee({"national_id": nid, "first_name": first, "last_name": last})


def test_first_run_creates_and_never_overwrites(db):
    from app.core import config, database
    _emp()
    database.dispose()
    database.init_database()  # second start must keep the data
    from app.services import employee_service as es
    assert len(es.list_employees()) == 1
    assert config.db_path().parent == db


def test_foreign_keys_enforced(db):
    from app.core.database import session_scope
    from app.models import Attendance
    with pytest.raises(IntegrityError):
        with session_scope() as s:
            s.add(Attendance(employee_id=9999, work_date=date(2026, 10, 1), status="present"))


def test_transaction_rolls_back_everything(db):
    from app.core.database import session_scope
    from app.models import Employee
    with pytest.raises(RuntimeError):
        with session_scope() as s:
            s.add(Employee(national_id=NID1, first_name="a", last_name="b", name_key="ab"))
            s.flush()
            raise RuntimeError("boom")
    with session_scope() as s:
        assert s.scalar(select(func.count()).select_from(Employee)) == 0


def test_employee_validation(db):
    from app.services import employee_service as es
    with pytest.raises(es.ValidationError):
        _emp(nid="")
    with pytest.raises(es.ValidationError):
        _emp(nid="1234567890")  # bad checksum
    _emp()
    with pytest.raises(es.ValidationError, match="قبلاً"):
        _emp(first="دیگر")
    e = es.list_employees()[0]
    es.set_active(e.id, False, "تسویه")
    assert es.list_employees(active=False)[0].termination_date == date.today()


def test_daily_report_duplicate_and_negative(db):
    from app.services import employee_service as es
    from app.services import production_service as ps
    c = next(c for c in es.contractors() if ps.contractor_kind(c) == "concrete")
    item = next(w for w in ps.work_items(["concrete"]) if w.code == "pour_p1_12")
    data = {"date": date(2026, 10, 1), "contractor_id": c.id, "headcount": 5, "lines": {item.id: 12}}
    ps.save_report(data)
    with pytest.raises(es.ValidationError):
        ps.save_report(data)  # same contractor, same day
    with pytest.raises(es.ValidationError):
        ps.save_report({**data, "date": date(2026, 10, 2), "lines": {item.id: -1}})
    d = ps.dashboard(date(2026, 10, 1), date(2026, 10, 1))
    assert d["pours"] == {"pour_p1_12": 12} and d["baskets"] == {}


def test_attendance_one_mark_per_day(db):
    from app.services import production_service as ps
    e = _emp()
    day = date(2026, 10, 1)
    ps.set_attendance(e.id, day, "present")
    ps.set_attendance(e.id, day, "absent")
    j = __import__("jdatetime").date.fromgregorian(date=day)
    _, rows = ps.attendance_month(j.year, j.month, None)
    assert rows[0]["marks"] == {day: "absent"}
    ps.set_attendance(e.id, day, None)
    _, rows = ps.attendance_month(j.year, j.month, None)
    assert rows[0]["marks"] == {}


def test_backup_restore_and_newer_data_warning(db, tmp_path_factory):
    from app.services import backup_service as bs
    from app.services import employee_service as es
    _emp()
    out = tmp_path_factory.mktemp("usb")
    b = bs.create_backup(out)
    info = bs.read_backup(b)
    assert info.employees == 1
    assert bs.restore_warning(info) is None
    import time
    time.sleep(1.1)
    _emp(nid=NID2, first="حسن")  # newer work on this PC
    assert bs.restore_warning(bs.read_backup(b))  # user is warned before losing it
    safety = bs.restore_backup(b)
    assert safety.exists()
    assert len(es.list_employees()) == 1
    assert bs.read_backup(safety).employees == 2  # nothing lost: safety copy has the newer data


def test_corrupt_backup_rejected(db, tmp_path):
    from app.services import backup_service as bs
    bad = tmp_path / "x.pcbackup"
    bad.write_bytes(b"not a zip")
    with pytest.raises(ValueError):
        bs.read_backup(bad)


def test_merge_moves_records_and_keeps_clashes(db):
    from datetime import date
    from app.core.database import session_scope
    from app.models import Attendance
    from app.services import checks_service
    from app.services import employee_service as es
    from app.services import production_service as ps
    from conftest import make_nid
    a = es.save_employee({"national_id": make_nid("123456780"), "first_name": "مجید", "last_name": "تست"})
    b = es.save_employee({"national_id": make_nid("223456780"), "first_name": "مجید", "last_name": "تست"})
    ps.set_attendance(a.id, date(2026, 1, 1), "present")
    ps.set_attendance(b.id, date(2026, 1, 1), "present")  # clash: stays on b
    ps.set_attendance(b.id, date(2026, 1, 2), "present")
    ps.save_advance(date(2026, 1, 2), b.id, 1000)
    assert any(r["kind"] == "نفر تکراری" for r in checks_service.run())
    assert es.merge_employees(a.id, b.id) == {"moved": 2, "duplicates_left": 1}
    with session_scope() as s:
        assert s.query(Attendance).filter_by(employee_id=a.id).count() == 2
    assert not [e for e in es.list_employees() if e.id == b.id]  # deactivated, not deleted
    assert not any(r["kind"] == "نفر تکراری" for r in checks_service.run())
    assert ps.person_history(a.id)["advances"][0]["amount"] == 1000


def test_attendance_grid_export_reimports(db, tmp_path):
    from datetime import date
    from app.services import employee_service as es
    from app.services import import_service as imp
    from app.services import production_service as ps
    from app.utils.excel import export_attendance_grid
    from conftest import make_nid
    e = es.save_employee({"national_id": make_nid("323456780"), "first_name": "قاسم", "last_name": "تست"})
    days, rows = ps.attendance_month(1405, 7, None)
    ps.set_attendance(e.id, days[0], "present")
    ps.set_attendance(e.id, days[1], "absent")
    days, rows = ps.attendance_month(1405, 7, None)
    f = export_attendance_grid(tmp_path / "آمار روزانه کلی پرسنل مهر.xlsx", "مهر", days, rows)
    p = imp.plan_file(f)[0]
    assert p.kind == "attendance" and all(r.action != "error" for r in p.rows)


def test_services_every_five_people_rounded_up(db):
    from app.services import production_service as ps
    assert [ps.services_for(n) for n in (0, 1, 5, 6, 10, 11, 24)] == [0, 1, 1, 2, 2, 3, 5]


def test_prices_seeded_dated_and_changed_for_any_period(db):
    from datetime import date
    from app.models import WorkItem
    from app.core.database import session_scope
    from app.services import production_service as ps
    from sqlalchemy import select
    with session_scope() as s:
        asm = s.scalar(select(WorkItem.id).where(WorkItem.code == "assembly_mid"))
        tip = s.scalar(select(WorkItem.id).where(WorkItem.code == "assembly_tip"))
    assert ps.price_on(asm, date(2026, 10, 22)) == 400_000 and ps.price_on(asm, date(2026, 10, 23)) == 500_000
    ps.set_price(asm, 600_000, date(2026, 12, 1))  # from a day, open end
    assert ps.price_on(asm, date(2026, 11, 30)) == 500_000 and ps.price_on(asm, date(2027, 6, 1)) == 600_000
    ps.set_price(asm, 650_000, date(2026, 12, 1))  # same day: correction
    assert ps.price_on(asm, date(2026, 12, 1)) == 650_000
    # a past period inside the 400k stretch, for two items at once: only that period changes
    ps.set_price([asm, tip], 450_000, date(2026, 6, 1), date(2026, 6, 30), "اصلاح خرداد")
    assert [ps.price_on(asm, date(2026, m, d)) for m, d in ((5, 31), (6, 1), (6, 30), (7, 1))] == [400_000, 450_000, 450_000, 400_000]
    assert ps.price_on(tip, date(2026, 6, 15)) == 450_000
    # a past start with no end lasts until the next change (1405/08/01), later prices untouched
    ps.set_price(asm, 420_000, date(2026, 9, 1))
    assert ps.price_on(asm, date(2026, 10, 22)) == 420_000 and ps.price_on(asm, date(2026, 10, 23)) == 500_000
    assert ps.price_on(asm, date(2026, 6, 15)) == 450_000 and ps.price_on(asm, date(2026, 12, 2)) == 650_000
    hist = ps.price_history(asm)
    assert sorted(h["price"] for h in hist) == [400_000, 400_000, 420_000, 450_000, 500_000, 650_000]  # 600k was voided
    import pytest
    with pytest.raises(ValueError):
        ps.set_price(asm, 1, date(2026, 6, 1), date(2026, 5, 1))  # end before start
    row = next(r for r in ps.price_list(date(2026, 12, 2)) if r["id"] == asm)
    assert row["price"] == 650_000 and row["since"] == date(2026, 12, 1)


def test_contractor_pay_by_meter_like_the_excel(db):
    from app.services import employee_service as es
    from app.services import production_service as ps
    cs = {ps.contractor_kind(c): c.id for c in es.contractors() if ps.contractor_kind(c)}
    w = {x.code: x.id for x in ps.work_items(["concrete", "basket"])}
    # 1405/07/09 (مهر)
    ps.save_report({"date": date(2026, 10, 1), "contractor_id": cs["concrete"], "headcount": 6,
                    "lines": {w["pour_p2_15"]: 10, w["pour_p1_12"]: 2}})
    ps.save_report({"date": date(2026, 10, 1), "contractor_id": cs["basket"], "headcount": 7, "transport": 2,
                    "lines": {w["basket_p1_12"]: 1}})
    months, rows = ps.contractor_summary("concrete", 1405, 7)
    by = {r["label"]: r["total"] for r in rows}
    assert months == [(1405, 7)]
    assert by["متراژ کل (متر)"] == 10 * 15 + 2 * 12 and by["نفر روز"] == 6
    assert by["مبلغ 15 متری"] == 10 * 16_500_000 and by["مبلغ 12 متری"] == 2 * 13_200_000
    assert by["جمع کل (ریال)"] == 165_000_000 + 26_400_000
    pay = ps.contractor_pay(date(2026, 9, 23), date(2026, 10, 22), "basket")
    assert [(r["piece_price"], r["amount"]) for r in pay] == [(18_000_000, 18_000_000), (None, 2 * ps.service_price())]


def test_advance_owed_until_ticked_deducted(db):
    from app.services import production_service as ps
    eid = _emp().id
    ps.save_advance(date.today(), eid, 5_000_000)
    ps.save_advance(date.today(), eid, 2_000_000)
    r = next(r for r in ps.advance_balances() if r["employee_id"] == eid)
    assert (r["owed"], r["open_amount"], r["open_count"]) == (7_000_000, 7_000_000, 2)
    ps.set_deducted(r["open_ids"][:1], True)
    r = next(r for r in ps.advance_balances() if r["employee_id"] == eid)
    assert r["open_count"] == 1 and r["owed"] == r["open_amount"] < 7_000_000
    ps.set_deducted(r["open_ids"], True)
    assert next(r for r in ps.advance_balances() if r["employee_id"] == eid)["owed"] == 0


def test_pay_day_sums_months_minus_advances_and_negative_is_owed(db):
    from app.core.database import session_scope
    from app.models import PayrollRecord
    from app.services import production_service as ps
    from app.utils.jalali import jalali_month_range
    eid = _emp().id
    with session_scope() as s:
        s.add_all([PayrollRecord(employee_id=eid, year=1405, month=6, final_pay=700_000_000, daily_wage=25_000_000),
                   PayrollRecord(employee_id=eid, year=1405, month=7, final_pay=300_000_000, daily_wage=25_000_000)])
    d6 = jalali_month_range(1405, 6)[0]
    ps.save_advance(d6, eid, 100_000_000)
    ps.save_advance(d6, eid, 500_000_000)  # e.g. last month's salary paid out: ticked, never deducted
    ps.set_deducted([max(r["id"] for r in ps.list_advances(*jalali_month_range(1405, 6)))], True)
    months, rows = ps.pay_day((1405, 6), (1405, 7))
    r = rows[0]
    assert months == [(1405, 6), (1405, 7)] and (r["m0"], r["m1"], r["advance"]) == (700_000_000, 300_000_000, 100_000_000)
    assert (r["pay"], r["owed"]) == (900_000_000, 0)
    ps.save_advance(jalali_month_range(1405, 7)[0], eid, 2_000_000_000)
    r = ps.pay_day((1405, 6), (1405, 7))[1][0]
    assert (r["pay"], r["owed"]) == (0, 1_100_000_000)


def test_project_day_counts_only_days_with_piles(db):
    from app.services import employee_service as es
    from app.services import production_service as ps
    from app.services import project_service as pj
    from app.services import settings_service
    settings_service.set_value("plan_baseline_date", "2026-10-01")
    settings_service.set_value("plan_baseline", -100)
    c = next(c for c in es.contractors() if ps.contractor_kind(c) == "concrete")
    w = {x.code: x.id for x in ps.work_items(["concrete"])}
    ps.save_report({"date": date(2026, 10, 1), "contractor_id": c.id, "headcount": 9, "lines": {w["pour_p1_12"]: 30}})
    ps.save_report({"date": date(2026, 10, 3), "contractor_id": c.id, "headcount": 9, "lines": {w["pour_p2_15"]: 50}})
    r = pj.day_report(date(2026, 10, 2))  # closed day: no piles, skipped
    assert (r["dev_today"], r["dev_all"], r["worked"]) == (0, -110, False)
    r = pj.day_report(date(2026, 10, 3))
    assert (r["pours_before"], r["pours_today"], r["dev_today"], r["dev_all"]) == (30, 50, 10, -100)
    assert next(x for x in r["staff"] if x["role"] == "قالب بند و بتن ریز")["present"] == 9
    m = r["machines"][0]
    pj.save_day(date(2026, 10, 3), machine_id=m["id"], active=0)
    assert pj.day_report(date(2026, 10, 9))["machines"][0]["active"] == 0  # carries forward to later days


def test_payroll_calculated_in_app_after_last_import(db):
    from app.core.database import session_scope
    from app.models import Contractor, PayrollRecord, WageRate, WorkItem
    from app.services import production_service as ps
    from app.utils.jalali import jalali_month_range
    from sqlalchemy import select
    eid = _emp().id
    a, _ = jalali_month_range(1405, 8)
    with session_scope() as s:
        from app.models import Employee
        s.get(Employee, eid).contractor_id = s.scalar(select(Contractor.id).where(Contractor.workshop_label == "محمودیان"))
        s.add(PayrollRecord(employee_id=eid, year=1405, month=7, final_pay=1, daily_wage=1))  # imported (paid) month
        s.add(WageRate(employee_id=eid, daily_wage=20_000_000, effective_from=jalali_month_range(1405, 2)[0]))
        stir = s.scalar(select(WorkItem.id).where(WorkItem.code == "stirrup_8"))
    ps.set_price(stir, 15_000, jalali_month_range(1405, 1)[0])
    for i in range(5):
        ps.set_attendance(eid, date.fromordinal(a.toordinal() + i), "present")
    ps.save_piecework(a, eid, {stir: 100})  # 1 contract day, 1,500,000 rial
    r = next(r for r in ps.payroll_month(1405, 8) if r["employee_id"] == eid)
    assert (r["attendance_days"], r["contract_days"], r["final_hours"]) == (5, 1, 40)
    assert r["final_pay"] == 40 * 2_000_000 + 1_500_000 and r["source"] == "app"
    ps.set_payroll_input(eid, 1405, 8, "incentive_ot_h", 5)
    ps.set_payroll_input(eid, 1405, 8, "contract_days", 0)  # typed: kept, not recounted
    r = next(r for r in ps.payroll_month(1405, 8) if r["employee_id"] == eid)
    assert r["final_hours"] == 55 and r["final_pay"] == 55 * 2_000_000 + 1_500_000
    assert next(r for r in ps.payroll_month(1405, 7) if r["employee_id"] == eid)["final_pay"] == 1  # import untouched
    import pytest
    with pytest.raises(ValueError):
        ps.set_payroll_input(eid, 1405, 7, "incentive_ot_h", 5)
