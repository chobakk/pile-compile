"""Employees and contractors: business rules live here, never in the screens."""
from datetime import date

from sqlalchemy import or_, select
from sqlalchemy.orm import Session

from app.core.database import session_scope
from app.models import Contractor, Employee
from app.services.audit_service import audit, snapshot
from app.utils.validators import name_key, national_id_checksum_ok, normalize_national_id

EDITABLE = ["national_id", "personnel_no", "first_name", "last_name", "father_name", "gender", "birth_date",
            "birth_place", "job_title", "contractor_id", "mobile", "education", "field_of_study", "marital_status",
            "children", "address", "postal_code", "hire_date", "termination_date", "card_no", "iban",
            "insurance_no", "notes"]


class ValidationError(ValueError):
    pass


def validate(s: Session, data: dict, employee_id: int | None = None) -> dict:
    data = dict(data)
    if not (data.get("first_name") or "").strip() or not (data.get("last_name") or "").strip():
        raise ValidationError("نام و نام خانوادگی الزامی است")
    nid = normalize_national_id(data.get("national_id"))
    if not nid:
        raise ValidationError("کد ملی الزامی است")
    if len(nid) != 10 or not national_id_checksum_ok(nid):
        raise ValidationError(f"کد ملی {nid} معتبر نیست")
    other = s.scalar(select(Employee).where(Employee.national_id == nid, Employee.id != (employee_id or 0)))
    if other:
        raise ValidationError(f"کد ملی {nid} قبلاً برای «{other.full_name}» ثبت شده است")
    data["national_id"] = nid
    return data


def list_employees(search: str = "", contractor_id: int | None = None, active: bool | None = True) -> list[Employee]:
    with session_scope() as s:
        q = select(Employee).order_by(Employee.last_name, Employee.first_name)
        if active is not None:
            q = q.where(Employee.active == active)
        if contractor_id:
            q = q.where(Employee.contractor_id == contractor_id)
        if search.strip():
            k = f"%{name_key(search)}%"
            q = q.where(or_(Employee.name_key.like(k), Employee.national_id.like(f"%{search.strip()}%"),
                            Employee.personnel_no.like(f"%{search.strip()}%"), Employee.job_title.like(f"%{search.strip()}%")))
        rows = list(s.scalars(q))
        for e in rows:  # load relationship before the session closes
            _ = e.contractor
        return rows


def save_employee(data: dict, employee_id: int | None = None) -> Employee:
    with session_scope() as s:
        data = validate(s, data, employee_id)
        if employee_id:
            e = s.get(Employee, employee_id)
            old = snapshot(e)
        else:
            e, old = Employee(), None
            s.add(e)
        for k in EDITABLE:
            if k in data:
                setattr(e, k, data[k])
        e.name_key = name_key(e.full_name)
        s.flush()
        audit(s, "update" if old else "create", "employees", e, old, snapshot(e) if old else None,
              summary=f"{'ویرایش' if old else 'افزودن'} پرسنل {e.full_name}")
        return e


def set_active(employee_id: int, active: bool, reason: str | None = None) -> None:
    """Deactivate instead of delete: attendance and production history must stay linked."""
    with session_scope() as s:
        e = s.get(Employee, employee_id)
        if e.active == active:
            return
        e.active = active
        if not active and not e.termination_date:
            e.termination_date = date.today()
        audit(s, "activate" if active else "deactivate", "employees", e, reason=reason,
              summary=f"{'فعال‌سازی' if active else 'غیرفعال‌سازی'} {e.full_name}")


def contractors(active_only: bool = True) -> list[Contractor]:
    with session_scope() as s:
        q = select(Contractor).order_by(Contractor.id)
        if active_only:
            q = q.where(Contractor.active.is_(True))
        return list(s.scalars(q))


def contractor_choices_for_employee() -> list[Contractor]:
    """Applies the spec's exclusion setting (empty until confirmed, see docs/open-questions.md #1)."""
    from app.services import settings_service
    excluded = set(settings_service.get("employee_contractor_exclusions", []) or [])
    return [c for c in contractors() if c.name not in excluded and (c.workshop_label or "") not in excluded]


def save_contractor(data: dict, contractor_id: int | None = None) -> Contractor:
    name = (data.get("name") or "").strip()
    if not name:
        raise ValidationError("نام پیمانکار الزامی است")
    with session_scope() as s:
        dup = s.scalar(select(Contractor).where(Contractor.name == name, Contractor.id != (contractor_id or 0)))
        if dup:
            raise ValidationError(f"پیمانکار «{name}» قبلاً ثبت شده است")
        c = s.get(Contractor, contractor_id) if contractor_id else Contractor()
        old = snapshot(c) if contractor_id else None
        if not contractor_id:
            s.add(c)
        c.name, c.workshop_label = name, (data.get("workshop_label") or "").strip() or None
        c.role, c.notes = data.get("role"), data.get("notes")
        c.active = data.get("active", True)
        s.flush()
        audit(s, "update" if old else "create", "contractors", c, old, snapshot(c) if old else None,
              summary=f"پیمانکار {name}")
        return c


def merge_employees(keep_id: int, drop_id: int) -> dict:
    """Same person under two national IDs: move drop's records to keep, deactivate drop (never deleted).
    A record that would clash (same day/month already on keep) stays on drop; the counts are returned."""
    from app.models import Advance, Attendance, PayrollRecord, PieceworkEntry, WageRate
    if keep_id == drop_id:
        raise ValidationError("دو نفر متفاوت انتخاب کنید")
    keys = {Attendance: ("work_date",), PieceworkEntry: ("work_date", "work_item_id"), PayrollRecord: ("year", "month"),
            Advance: None, WageRate: None}
    moved, kept = 0, 0
    with session_scope() as s:
        keep, drop = s.get(Employee, keep_id), s.get(Employee, drop_id)
        for model, key in keys.items():
            taken = ({tuple(getattr(r, k) for k in key) for r in s.scalars(select(model).where(model.employee_id == keep_id))}
                     if key else set())
            for r in s.scalars(select(model).where(model.employee_id == drop_id)).all():
                if key and tuple(getattr(r, k) for k in key) in taken:
                    kept += 1
                    continue
                r.employee_id = keep_id
                moved += 1
        drop.active = False
        drop.notes = ((drop.notes or "") + f"\nادغام شده در {keep.national_id}").strip()
        audit(s, "merge", "employees", keep, summary=f"ادغام {drop.national_id} در {keep.national_id}: "
                                                    f"{moved} سابقه منتقل، {kept} تکراری ماند")
    return {"moved": moved, "duplicates_left": kept}
