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
