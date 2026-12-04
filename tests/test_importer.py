"""Importer on small synthetic workbooks shaped like the company's files."""
from openpyxl import Workbook

from conftest import make_nid

NID = make_nid("006200700")


def _book(path, sheets: dict):
    wb = Workbook()
    wb.remove(wb.active)
    for name, rows in sheets.items():
        ws = wb.create_sheet(name)
        for r in rows:
            ws.append(r)
    wb.save(path)
    return path


def _employees(tmp_path):
    return _book(tmp_path / "بانک اطلاعات پرسنلی.xlsx", {"بانک": [
        ["کد ملی", "نام", "نام خانوادگی", "سمت", "کارگاه"],
        [int(NID), "قاسم", "حیدري", "خاموت زن", "محمودیان"],  # number: leading zeros lost, Arabic ي
        ["", "", "", "", ""],  # template row
    ]})


def test_employee_import_pads_nid_and_is_idempotent(db, tmp_path):
    from app.services import employee_service as es
    from app.services import import_service as imp
    f = _employees(tmp_path)
    plans = imp.plan_file(f)
    assert [p.kind for p in plans] == ["employees"]
    assert plans[0].counts()["create"] == 1
    imp.commit(plans)
    e = es.list_employees()[0]
    assert e.national_id == NID and e.contractor.name == "محمودیان"
    again = imp.plan_file(f)
    assert again[0].already_imported and again[0].counts()["unchanged"] == 1


def test_name_only_sheet_matches_existing_person_never_creates(db, tmp_path):
    from app.services import import_service as imp
    imp.commit(imp.plan_file(_employees(tmp_path)))
    f = _book(tmp_path / "آمار روزانه پرسنل مهر ماه.xlsx", {"آمار برش": [
        ["تاریخ", "نام و نام خانوادگی", "میلگرد8"],
        ["1405/07/01", "قاسم حیدری", 3],  # name only, Persian ی: must match
        ["145/07/02", "قاسم  حیدری", 2],  # year typo → repaired with a warning
        ["1405/07/03", "ناشناس", 1],  # no nid, unknown → error, never created
        ["1406/06/02", "قاسم حیدری", 1],  # future date → error
    ]})
    p = imp.plan_file(f)[0]
    acts = [r.action for r in p.rows]
    assert acts == ["create", "create", "error", "error"]
    assert p.rows[1].warnings
    imp.commit([p])
    from app.services import production_service as ps
    from app.services import employee_service as es
    assert len(es.list_employees()) == 1
    from datetime import date
    assert sum(r["quantity"] for r in ps.list_piecework(date(2000, 1, 1), date(2100, 1, 1))) == 5


def test_basket_aliases_and_contractor(db, tmp_path):
    from app.services import import_service as imp
    from app.services import production_service as ps
    from datetime import date
    f = _book(tmp_path / "امار کلی پیمانکاری تیر ماه.xlsx", {"سبد بافی": [
        ["تاریخ", "تعداد نفر", "تعداد سرویس", "پارت1", "پارت2", "قیمت پارت1"],
        ["1405/04/01", 6, 2, 10, 4, 999],  # price column ignored
        ["1405/04/01", 6, 2, 1, 1, 0],  # duplicate date → error
        ["جمع کل", None, None, 11, 5, None],
    ]})
    p = imp.plan_file(f)[0]
    assert p.kind == "basket_daily" and p.params["contractor_id"]
    assert [r.action for r in p.rows] == ["create", "error"]
    imp.commit([p])
    d = ps.dashboard(date(2000, 1, 1), date(2100, 1, 1))
    assert d["baskets"] == {"basket_p1_12": 10, "basket_p2_15": 4} and d["transport"] == 2


def test_attendance_typos_are_present_other_values_rejected(db, tmp_path):
    from app.services import import_service as imp
    imp.commit(imp.plan_file(_employees(tmp_path)))
    days = list(range(1, 32))
    f = _book(tmp_path / "آمار روزانه کلی پرسنل مرداد.xlsx", {"مرداد": [
        ["ردیف", "نام و نام خانوادگی", "کد ملی", *days],
        [1, "قاسم حیدری", int(NID), 1, 3, 10, 11, *[0] * 27],
        [2, "قاسم حیدری", int(NID), 7, *[0] * 30],
    ]})
    p = imp.plan_file(f)[0]
    ok, bad = p.rows
    assert ok.action != "error" and ok.data["days"] == [1, 2, 3, 4] and ok.warnings
    assert bad.action == "error"


def test_advances_import_and_net_pay(db, tmp_path):
    from app.services import import_service as imp
    from app.services import production_service as ps
    from app.core.database import session_scope
    from app.models import PayrollRecord
    imp.commit(imp.plan_file(_employees(tmp_path)))
    f = _book(tmp_path / "مالی.xlsx", {"مساعده تا اخر مهر": [
        ["ردیف", "تاریخ", "نام و نام خانوادگی", "کد ملی", "مبلغ پرداختی\nریال", "شماره حساب / کارت / شبا", "رسید مرحله اول"],
        [1, "1405/07/04", "قاسم حیدری", int(NID), 100000000, "6037...", "r-1.jpg"],
        [2, "1405/07/20", "قاسم حیدری", int(NID), 50000000, None, None],
        [3, None, None, None, None, None, None],
    ]})
    p = imp.plan_file(f)[0]
    assert p.kind == "advances" and p.counts()["create"] == 2
    imp.commit([p])
    assert imp.plan_file(f)[0].counts()["unchanged"] == 2  # re-import adds nothing
    from app.services import employee_service as es
    with session_scope() as s:
        s.add(PayrollRecord(employee_id=es.list_employees()[0].id, year=1405, month=7, final_pay=400000000))
    row = ps.payroll_month(1405, 7)[0]
    assert row["advance"] == 150000000 and row["net_pay"] == 250000000 and row["debt"] == 0
    with session_scope() as s:  # month 8: pay 100M but 150M of advances → −50M carries to month 9
        eid = es.list_employees()[0].id
        s.add(PayrollRecord(employee_id=eid, year=1405, month=8, final_pay=100000000))
        s.add(PayrollRecord(employee_id=eid, year=1405, month=9, final_pay=300000000))
    from app.utils.jalali import jalali_month_range
    ps.save_advance(jalali_month_range(1405, 8)[0], eid, 150000000)
    assert ps.payroll_month(1405, 8)[0]["net_pay"] == -50000000
    row = ps.payroll_month(1405, 9)[0]
    assert row["debt"] == 50000000 and row["net_pay"] == 250000000


def test_name_alias_and_merged_duplicate_and_wage_default(db, tmp_path):
    from datetime import date
    from app.services import employee_service as es
    from app.services import import_service as imp
    from app.services import production_service as ps
    imp.commit(imp.plan_file(_employees(tmp_path)))
    e = es.list_employees()[0]
    twin = es.save_employee({"national_id": make_nid("106200700"), "first_name": "قاسم", "last_name": "حیدری"})
    es.merge_employees(e.id, twin.id)  # inactive twin must not block name matching
    ps.set_attendance(e.id, date(2026, 5, 1), "present")
    f = _book(tmp_path / "آمار روزانه پرسنل مهر ماه.xlsx", {"آمار برش": [
        ["تاریخ", "نام و نام خانوادگی", "میلگرد8"],
        ["1405/07/01", "قاسم حیدری", 3],
        ["1405/07/02", "قاسم حیدرق", 2],  # one letter off → bank person, with a warning
        ["1405/07/03", "قاسم حیدری", 1, ""],
    ]})
    rows = imp.plan_file(f)[0].rows
    assert [r.action for r in rows] == ["create", "create", "create"] and rows[1].warnings
    w = _book(tmp_path / "حقوق.xlsx", {"حقوق کلی": [
        ["ردیف", "نام و نام خانوادگی", "کد ملی", "سمت", "مزد روز کاری", "مزد ساعت کاری"],
        [1, "قاسم حیدری", int(NID), "برش", 25000000, 2500000]]})
    p = imp.plan_file(w)[0]
    assert p.kind == "wages" and not p.problems and p.params["effective_from"] == date(2026, 4, 21)  # 1405/02/01
    from app.core.database import session_scope
    with session_scope() as s:  # a different ID in another file is a typo: the bank person wins
        found, warn = imp.Resolver(s).find(make_nid("555555555"), "قاسم حیدری")
        assert found.national_id == NID and warn


def test_settled_sheet_with_unlabeled_sex_column_is_realigned(db, tmp_path):
    from app.services import import_service as imp
    f = _book(tmp_path / "بانک اطلاعات پرسنلی.xlsx", {"تسویه": [
        ["کد ملی", "نام", "نام خانوادگی", "جنسیت", "سمت", "کارگاه", "نام پدر"],
        [int(NID), "توفیق", "تست", "مذکر", 1, "جوشکار", "محمودیان", "کریم"],  # extra 1 after جنسیت
        [make_nid("206200700"), "امید", "تست", "مذکر", 1, "آرماتور بند", "خوشرو", "ابراهیم"],
    ]})
    rows = imp.plan_file(f)[0].rows
    assert [(r.data["job_title"], r.data["father_name"]) for r in rows] == [("جوشکار", "کریم"), ("آرماتور بند", "ابراهیم")]
