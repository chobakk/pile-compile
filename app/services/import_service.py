"""Excel importer for the company's existing files (see docs/findings-from-excel.md).

Flow: plan_file(path) → list[SheetPlan] (nothing written) → user reviews / fixes year, month, contractor
→ replan(plan) → commit(plans) writes everything in ONE transaction.
Each sheet is recognised by its header row, not by its name (templates were copied between months).
Re-importing is safe: rows are matched to existing records and only real changes are written.
"""
import hashlib
import re
from dataclasses import dataclass, field
from datetime import date
from pathlib import Path

import jdatetime
import openpyxl
from sqlalchemy import func, select
from sqlalchemy.orm import Session

from app.core.database import session_scope
from app.models import (Advance, Attendance, Contractor, DailyReport, DailyReportLine, Employee, ImportBatch, PayrollRecord,
                        PieceworkEntry, WageRate, WorkItem)
from app.services.audit_service import audit
from app.utils.jalali import MONTHS, en_digits, jalali_month_range, parse_jalali, to_jalali_str
from app.utils.validators import (clean_digits, clean_text, name_key, national_id_checksum_ok,
                                  normalize_national_id)

KIND_TITLES = {
    "employees": "بانک اطلاعات پرسنل",
    "wages": "مزد روزانه پرسنل",
    "attendance": "حضور و غیاب ماهانه (جدول روزها)",
    "basket_daily": "آمار روزانه سبدبافی (پیمانکار)",
    "concrete_daily": "آمار روزانه بتن‌ریزی (پیمانکار)",
    "piecework": "آمار کنتراتی پرسنل (برش/خاموت/جوش/مونتاژ)",
    "payroll": "کارکرد و حقوق ماهانه",
    "advances": "مساعده (پیش‌پرداخت حقوق)",
}
COMMIT_ORDER = ["employees", "wages", "attendance", "piecework", "payroll", "advances", "basket_daily", "concrete_daily"]
MAX_ROWS = 3000
# Attendance cells that are typing errors for 1 (present). User decision 1405/09/13: the «3» (Mordad) and the
# 10/11 cells (filled Aban grids) are typos for 1.
PRESENT_TYPOS = {3, 10, 11}


def norm(s) -> str:
    """Header key: Persian letters, no spaces/ZWNJ/newlines/dashes, no '(…)' or 'متری'."""
    s = name_key(re.sub(r"\(.*?\)", "", str(s or "")))
    return s.replace("\n", "").replace("-", "").replace("_", "").replace("متری", "").replace(":", "")


def _aliases(pairs: dict) -> dict:
    return {norm(k): v for k, v in pairs.items()}


# Basket/concrete columns changed over the months: «پارت1»/«پارت2» (Khordad–Tir) meant 12 m / 15 m,
# «پارت2 12متری» appeared in Mordad, all four combinations from Mehr (findings-from-excel.md).
_PART_COLS = {"پارت1 12": "p1_12", "پارت1 15": "p1_15", "پارت2 12": "p2_12", "پارت2 15": "p2_15",
              "پارت1": "p1_12", "پارت2": "p2_15", "پارت2 12متری": "p2_12"}
BASKET_COLS = _aliases({k: f"basket_{v}" for k, v in _PART_COLS.items()})
CONCRETE_COLS = _aliases({f"بتن ریزی {k}": f"pour_{v}" for k, v in _PART_COLS.items()})
PIECE_COLS = _aliases({
    "میلگرد8": "rebar_cut_8", "میلگرد10": "rebar_cut_10", "میلگرد20کم": "rebar_cut_20_low",
    "میلگرد20زیاد": "rebar_cut_20_high", "خاموت8": "stirrup_8", "خاموت10": "stirrup_10",
    "فول جوش باکس نوک با شاخک": "weld_tip", "فول جوش باکس میانی با شاخک": "weld_mid",
    "فول جوش باکس چکش خور با شاخک": "weld_hammer", "مونتاژ باکس نوک با شاخک": "assembly_tip",
    "مونتاژ باکس میانی با شاخک": "assembly_mid", "مونتاژ باکس چکش خور با شاخک": "assembly_hammer",
    # In «آمار فول جوش» a bare «مونتاژ» column is priced as «قیمت مونتاژ باکس نوک با شاخک».
    "مونتاژ": "assembly_tip",
})
EMP_COLS = _aliases({
    "شماره پرسنلی": "personnel_no", "per_job": "job_code", "کدشغلی": "job_code", "per_job name": "job_code_title",
    "کد ملی": "national_id", "نام": "first_name", "نام خانوادگی": "last_name", "نام و نام خانوادگی": "full_name",
    "جنسیت": "gender", "سمت": "job_title", "کارگاه": "workshop", "نام پدر": "father_name", "محل تولد": "birth_place",
    "تاریخ تولد": "birth_date", "تحصیلات": "education", "رشته تحصیلی": "field_of_study", "شماره همراه": "mobile",
    "آدرس کامل": "address", "وضعیت تاهل": "marital_status", "تعداد فرزند": "children",
    "تاریخ استخدام": "hire_date", "معرف": "referrer", "شماره کارت": "card_no", "شماره شبا": "iban",
    "شماره بیمه": "insurance_no", "کد پستی": "postal_code", "توضیحات": "notes", "تاریخ تسویه": "termination_date",
})
EMP_FIELDS = ["personnel_no", "job_code", "job_code_title", "first_name", "last_name", "gender", "job_title",
              "father_name", "birth_place", "birth_date", "education", "field_of_study", "mobile", "address",
              "marital_status", "children", "hire_date", "referrer", "card_no", "iban", "insurance_no",
              "postal_code", "notes", "termination_date", "contractor_id", "active"]
ADV_COLS = _aliases({"تاریخ": "date", "مبلغ پرداختی ریال": "amount", "مبلغ پرداختی": "amount",
                     "رسید مرحله اول": "receipt", "توضیحات": "notes"})
PAY_COLS = _aliases({
    "مزد روز کاری": "daily_wage", "کارکرد روزانه": "attendance_days", "کسر کار انضباطی": "disciplinary_h",
    "کسر کار ساعتی": "hourly_deduction_h", "اضافه کار تشویقی": "incentive_ot_h", "اضافه کار ساعتی": "hourly_ot_h",
    "کارکرد ساعتی نهایی": "final_hours", "مساعده": "advance", "حقوق نهایی": "final_pay",
})


# ----------------------------------------------------------------------------------------------- plan types
@dataclass
class Row:
    excel_row: int
    label: str
    detail: str = ""
    action: str = "create"  # create | update | unchanged | error
    errors: list = field(default_factory=list)
    warnings: list = field(default_factory=list)
    data: dict = field(default_factory=dict)


@dataclass
class SheetPlan:
    file: Path
    sheet: str
    kind: str
    params: dict = field(default_factory=dict)  # year, month, contractor_id, effective_from, active
    rows: list = field(default_factory=list)
    problems: list = field(default_factory=list)  # sheet-level errors that block import
    selected: bool = True
    already_imported: bool = False
    _grid: list = field(default_factory=list, repr=False)
    _hdr: int = 0

    @property
    def title(self) -> str:
        return KIND_TITLES[self.kind]

    def counts(self) -> dict:
        c = {"create": 0, "update": 0, "unchanged": 0, "error": 0}
        for r in self.rows:
            c[r.action] = c.get(r.action, 0) + 1
        return c


class ImportError_(ValueError):
    pass


# ----------------------------------------------------------------------------------------------- helpers
def file_hash(path: Path) -> str:
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def number(v):
    """Cell → float/None. Raises ValueError for text that is not a number."""
    if v is None:
        return None
    if isinstance(v, bool):
        return float(v)
    if isinstance(v, (int, float)):
        return float(v)
    s = en_digits(str(v)).strip().replace(",", "").replace("٬", "")
    if s in ("", "-", "—"):
        return None
    try:
        return float(s)
    except ValueError:
        raise ValueError(f"«{v}» عدد نیست") from None


def _hdr_map(header: list, aliases: dict, stop_at_price: bool = True) -> dict:
    """alias target → column index; first occurrence wins; columns after the first «قیمت…» are ignored."""
    out = {}
    for i, h in enumerate(header):
        k = norm(h)
        if not k:
            continue
        if stop_at_price and k.startswith("قیمت"):
            break
        if k in aliases and aliases[k] not in out:
            out[aliases[k]] = i
    return out


def _find_header(grid: list, test) -> int | None:
    for i, row in enumerate(grid[:8]):
        keys = {norm(v) for v in row if v not in (None, "")}
        if test(keys, row):
            return i
    return None


_MONTH_KEYS = {name_key(m): i for i, m in enumerate(MONTHS, 1)}


def _month_from_text(text: str) -> int | None:
    """Whole words only: «دی» must not match inside «جدید»."""
    words = re.split(r"[\s\d_\-/.()]+", str(text or "").translate(str.maketrans({"ي": "ی", "ك": "ک", "آ": "ا"})))
    for w in words:
        if name_key(w) in _MONTH_KEYS:
            return _MONTH_KEYS[name_key(w)]
    return None


def _guess_month_year(path: Path, sheet: str, month_sheets: int, cells: list) -> tuple[int | None, int]:
    year = jdatetime.date.today().year
    for part in [path.stem, *path.parts]:
        m = re.search(r"\b(13|14)\d{2}\b", en_digits(part))
        if m:
            year = int(m.group(0))
            break
    sheet_m = _month_from_text(sheet)
    if sheet_m and month_sheets >= 2:  # workbook with one sheet per month: sheet name is reliable
        return sheet_m, year
    file_m = _month_from_text(path.stem)
    if file_m:
        return file_m, year
    folder = en_digits(path.parent.name)
    if folder.isdigit() and 1 <= int(folder) <= 12:
        return int(folder), year
    if sheet_m:
        return sheet_m, year
    for c in cells:
        cm = _month_from_text(str(c or ""))
        if cm:
            return cm, year
    return None, year


class Resolver:
    """Finds employees by national ID, then by name. Records new people to create on commit."""

    def __init__(self, s: Session):
        self.s = s
        self.by_nid = {e.national_id: e for e in s.scalars(select(Employee)) if e.national_id}
        self.by_key: dict[str, list] = {}
        for e in s.scalars(select(Employee)):
            self.by_key.setdefault(e.name_key or name_key(e.full_name), []).append(e)

    def find(self, nid: str, name: str | None) -> tuple[Employee | None, str | None]:
        """→ (employee or None, warning). None means «new person»."""
        if nid and nid in self.by_nid:
            return self.by_nid[nid], None
        key = name_key(name)
        if not key:
            return None, None
        cands = self.by_key.get(key, [])
        if len(cands) > 1 and sum(e.active for e in cands) == 1:  # a merged duplicate stays inactive under the same name
            cands = [e for e in cands if e.active]
        if len(cands) == 1:
            e = cands[0]
            if nid and e.national_id and e.national_id != nid:
                # the personnel bank is right about names and IDs (user rule); a different ID elsewhere is a typo
                return e, f"کد ملی فایل ({nid}) با بانک اطلاعات ({e.national_id}) فرق دارد؛ کد بانک استفاده شد"
            return e, None
        if key in self.by_key:
            raise ValueError(f"چند نفر با نام «{name}» وجود دارد؛ کد ملی لازم است")
        # Unknown ID or none, name not exact: a unique partial match («قاسم باوی» ↔ «قاسم باوی پور»),
        # else a unique near spelling («طالب بریحی» ↔ «طالب بریهی»).
        active = [(k, e) for k, lst in self.by_key.items() for e in lst if e.active]
        cands = [e for k, e in active if len(key) >= 6 and (key in k or k in key)]
        if not cands:
            from difflib import SequenceMatcher
            score = {e: SequenceMatcher(None, key, k).ratio() for k, e in active}
            cands = [e for e, v in score.items() if v >= 0.85]
        if len(cands) == 1:
            return cands[0], f"«{name}» با «{cands[0].full_name}» بانک اطلاعات تطبیق داده شد"
        if len(cands) > 1 and not nid:
            raise ValueError(f"نام «{name}» با چند نفر مشابه است؛ کد ملی لازم است")
        return None, None

    def get_or_create(self, nid: str, name: str, contractor_id: int | None, job_title: str | None = None) -> Employee:
        e, _ = self.find(nid, name)
        if e:
            if contractor_id and not e.contractor_id:
                e.contractor_id = contractor_id
            if nid and not e.national_id:  # person first seen by name only; now we know the ID
                e.national_id = nid
                self.by_nid[nid] = e
            return e
        if not nid:
            raise ValueError(f"«{name}» بدون کد ملی قابل ثبت نیست")
        parts = (clean_text(name) or "").split(" ", 1)
        e = Employee(national_id=nid, first_name=parts[0], last_name=parts[1] if len(parts) > 1 else "",
                     contractor_id=contractor_id, job_title=job_title, name_key=name_key(name),
                     notes="ایجاد خودکار از فایل اکسل")
        self.s.add(e)
        self.s.flush()
        if nid:
            self.by_nid[nid] = e
        self.by_key.setdefault(e.name_key, []).append(e)
        return e


def _person(row, cols, r: Row) -> tuple[str, str | None]:
    raw = row[cols["national_id"]] if "national_id" in cols and cols["national_id"] < len(row) else None
    nid = normalize_national_id(raw)
    if len(nid) < 7 or not nid.isdigit() or set(nid) == {"0"}:
        nid = ""  # template rows leave 0/1 from formulas in the ID cell
    name = clean_text(row[cols["name"]]) if "name" in cols and cols["name"] < len(row) else None
    if name and (name.startswith("#") or name.replace(".", "").isdigit()):
        name = None  # formula leftovers: 0, 1, #N/A, #REF!
    if nid and len(nid) != 10:
        r.errors.append(f"کد ملی «{nid}» ده رقمی نیست")
    elif nid and not national_id_checksum_ok(nid):
        r.warnings.append(f"رقم کنترل کد ملی {nid} درست نیست")
    return nid, name


# ----------------------------------------------------------------------------------------------- detection
def _detect(grid: list) -> tuple[str, int] | None:
    tests = [
        # مالی.xlsx «مساعده…» sheets; the settlement sheet (تعداد روز کار) is a different thing
        ("advances", lambda k, r: {norm("تاریخ"), norm("کد ملی")} <= k and norm("مبلغ پرداختی ریال") in k
         and norm("تعداد روز کار") not in k),
        ("employees", lambda k, r: {norm("کد ملی"), norm("نام"), norm("نام خانوادگی")} <= k and norm("کارگاه") in k),
        ("payroll", lambda k, r: {norm("مزد روز کاری"), norm("کارکرد روزانه")} <= k),
        ("wages", lambda k, r: norm("مزد روز کاری") in k and norm("کد ملی") in k),
        ("attendance", lambda k, r: norm("کد ملی") in k and sum(1 for v in r if _day_no(v)) >= 28),
        ("concrete_daily", lambda k, r: norm("تاریخ") in k and any(x in CONCRETE_COLS for x in k)),
        ("basket_daily", lambda k, r: norm("تاریخ") in k and norm("تعداد نفر") in k and any(x in BASKET_COLS for x in k)),
        ("piecework", lambda k, r: norm("تاریخ") in k and norm("نام و نام خانوادگی") in k and any(x in PIECE_COLS for x in k)),
    ]
    for kind, t in tests:
        h = _find_header(grid, t)
        if h is not None:
            return kind, h
    return None


def _day_no(v) -> int | None:
    try:
        n = number(v)
    except ValueError:
        return None
    return int(n) if n is not None and n == int(n) and 1 <= n <= 31 else None


def plan_file(path: Path) -> list[SheetPlan]:
    path = Path(path)
    try:
        wb = openpyxl.load_workbook(path, read_only=True, data_only=True)
    except Exception as e:
        raise ImportError_(f"فایل «{path.name}» باز نشد: {e}") from e
    h = file_hash(path)
    with session_scope() as s:
        seen = s.scalar(select(ImportBatch.id).where(ImportBatch.file_hash == h)) is not None
    month_sheets = sum(1 for ws in wb.worksheets if _month_from_text(ws.title))
    plans = []
    for ws in wb.worksheets:
        grid = [list(r) for r in ws.iter_rows(max_row=MAX_ROWS, max_col=120, values_only=True)]
        found = _detect(grid)
        if not found:
            continue
        kind, hdr = found
        p = SheetPlan(path, ws.title, kind, already_imported=seen, _grid=grid, _hdr=hdr)
        cells = [v for r in grid[:hdr + 1] for v in r if isinstance(v, str)]
        month, year = _guess_month_year(path, ws.title, month_sheets, cells)
        p.params = {"year": year, "month": month, "contractor_id": _guess_contractor(kind, path, ws.title),
                    "active": norm(ws.title) != norm("تسویه"), "effective_from": None}
        plans.append(p)
    wb.close()
    for p in plans:
        replan(p)
    return plans


def _guess_contractor(kind: str, path: Path, sheet: str) -> int | None:
    cs = _contractors()
    label = {"basket_daily": "سبد باف", "concrete_daily": "بتن ریز"}.get(kind)
    if label:
        return next((c.id for c in cs if norm(c.workshop_label) == norm(label)), None)
    for c in cs:
        if norm(c.name) and norm(c.name) in norm(sheet):
            return c.id
    if kind in ("attendance", "piecework", "payroll", "wages") and "پرسنل" in name_key(path.stem) or kind in ("piecework", "payroll"):
        return next((c.id for c in cs if norm(c.workshop_label) == norm("محمودیان")), None)
    return None


def _contractors() -> list[Contractor]:
    with session_scope() as s:
        return list(s.scalars(select(Contractor)))


# ----------------------------------------------------------------------------------------------- planning
def replan(p: SheetPlan) -> SheetPlan:
    """(Re)build preview rows from the sheet and current params. Writes nothing."""
    p.rows, p.problems = [], []
    with session_scope() as s:
        res = Resolver(s)
        items = {w.code: w for w in s.scalars(select(WorkItem))}
        getattr(_Planner(s, res, items, p), p.kind)()
        s.rollback()  # planning never writes
    return p


class _Planner:
    def __init__(self, s, res, items, p):
        self.s, self.res, self.items, self.p = s, res, items, p
        self.header = p._grid[p._hdr]
        self.body = list(enumerate(p._grid[p._hdr + 1:], start=p._hdr + 2))

    def _month_ok(self) -> tuple[date, date] | None:
        y, m = self.p.params.get("year"), self.p.params.get("month")
        if not m or not y:
            self.p.problems.append("ماه/سال این برگه مشخص نیست؛ آن را انتخاب کنید")
            return None
        return jalali_month_range(y, m)

    def _date(self, raw, r: Row) -> date | None:
        """Parse a Jalali date; repair the common «145/06/31» typo when it fits the sheet's year (with a warning)."""
        if raw in (None, ""):
            r.errors.append("تاریخ خالی است")
            return None
        try:
            d = parse_jalali(raw)
        except ValueError as ex:
            y = str(self.p.params.get("year") or "")
            m = re.fullmatch(r"(\d{3})([/\-.]\d{1,2}[/\-.]\d{1,2})", en_digits(str(raw)).strip())
            if m and len(y) == 4 and m.group(1) == y[:2] + y[3]:
                fixed = y + m.group(2)
                r.warnings.append(f"تاریخ «{raw}» به «{fixed}» اصلاح شد")
                return parse_jalali(fixed)
            r.errors.append(str(ex))
            return None
        if d and d > date.today():
            r.errors.append(f"تاریخ «{raw}» در آینده است (اشتباه تایپی؟)")
            return None
        y = self.p.params.get("year")
        if d and y and jdatetime.date.fromgregorian(date=d).year != y:
            r.warnings.append(f"سال تاریخ «{raw}» با سال شیت ({y}) یکی نیست")
        return d

    def _person_cols(self):
        return _hdr_map(self.header, _aliases({"کد ملی": "national_id", "نام و نام خانوادگی": "name", "سمت": "job_title"}), False)

    def _resolve(self, r: Row, nid, name):
        try:
            e, warn = self.res.find(nid, name)
        except ValueError as ex:
            r.errors.append(str(ex))
            return None
        if warn:
            r.warnings.append(warn)
        if e is None and not nid:
            # National ID is the key: never create a person without one.
            r.errors.append(f"«{name or '?'}» کد ملی ندارد و با هیچ پرسنل ثبت‌شده‌ای تطبیق نشد "
                            "(اول بانک اطلاعات پرسنل را وارد کنید)")
        elif e is None:
            r.warnings.append("پرسنل جدید با این کد ملی ساخته می‌شود")
        return e

    # --- employees
    def employees(self):
        cols = _hdr_map(self.header, EMP_COLS, False)
        if "national_id" not in cols:
            self.p.problems.append("ستون «کد ملی» پیدا نشد")
            return
        # «تسویه» sheet: an unlabeled per_sex column (1/2) sits after «جنسیت», so data from «سمت» on is one column
        # right of its header. Seen when «سمت» holds mostly 1/2 while the cell after it holds text.
        if "job_title" in cols and "gender" in cols:
            j = cols["job_title"]
            looks = [isinstance(r[j], (int, float)) and r[j] in (1, 2) and isinstance(r[j + 1], str)
                     for _, r in self.body if len(r) > j + 1 and r[j] is not None]
            if looks and sum(looks) > len(looks) / 2:
                cols = {f: i + 1 if i >= j else i for f, i in cols.items()}
        labels = {norm(c.workshop_label): c.id for c in self.s.scalars(select(Contractor)) if c.workshop_label}
        named = set(cols.values())
        seen = set()
        for rn, row in self.body:
            get = lambda f: row[cols[f]] if f in cols and cols[f] < len(row) else None
            raw_nid, first, last, full = get("national_id"), clean_text(get("first_name")), clean_text(get("last_name")), clean_text(get("full_name"))
            if not any([raw_nid, first, last]):
                continue
            if not (first and last) and full:
                first, _, last = full.partition(" ")
            r = Row(rn, f"{first or ''} {last or ''}".strip(), str(raw_nid or ""))
            nid = normalize_national_id(raw_nid)
            if len(nid) != 10:
                r.errors.append(f"کد ملی «{raw_nid}» نامعتبر است")
            elif not national_id_checksum_ok(nid):
                r.warnings.append("رقم کنترل کد ملی درست نیست")
            if nid in seen:
                r.errors.append("کد ملی تکراری در همین برگه")
            seen.add(nid)
            if not first or not last:
                r.errors.append("نام یا نام خانوادگی خالی است")
            d = {"first_name": first, "last_name": last, "active": self.p.params.get("active", True)}
            for f in ["personnel_no", "job_code", "job_code_title", "gender", "job_title", "father_name", "birth_place",
                      "education", "field_of_study", "address", "marital_status", "referrer", "notes"]:
                d[f] = clean_text(get(f))
            for f in ["mobile", "card_no", "iban", "insurance_no", "postal_code"]:
                d[f] = clean_digits(get(f))
            if d["mobile"] and len(d["mobile"]) == 10 and d["mobile"].startswith("9"):
                d["mobile"] = "0" + d["mobile"]  # Excel dropped the leading zero
            if d["iban"] and d["iban"].isdigit():
                d["iban"] = "IR" + d["iban"]
            try:
                d["children"] = int(number(get("children"))) if get("children") is not None else None
            except ValueError as ex:
                r.warnings.append(f"تعداد فرزند: {ex}")
                d["children"] = None
            for f in ["birth_date", "hire_date", "termination_date"]:
                try:
                    d[f] = parse_jalali(get(f))
                except ValueError as ex:
                    r.warnings.append(str(ex))
                    d[f] = None
            ws = norm(get("workshop"))
            d["contractor_id"] = labels.get(ws) or next((cid for lab, cid in labels.items() if ws and (lab in ws or ws in lab)), None)
            if ws and not d["contractor_id"]:
                r.warnings.append(f"کارگاه «{get('workshop')}» با هیچ پیمانکاری تطبیق ندارد")
            d["extra"] = {str(self.header[i]).strip(): (v.isoformat() if hasattr(v, "isoformat") else v)
                          for i, v in enumerate(row) if i not in named and i < len(self.header)
                          and self.header[i] not in (None, "") and v not in (None, "")}
            existing = self.res.by_nid.get(nid)
            if not r.errors:
                if existing:
                    changed = [f for f in EMP_FIELDS if d.get(f) is not None and getattr(existing, f) != d[f]]
                    r.action = "update" if changed else "unchanged"
                    r.detail = "، ".join(changed[:6])
                r.data = {"nid": nid, **d}
            else:
                r.action = "error"
            self.p.rows.append(r)

    # --- wages
    def wages(self):
        cols = {**self._person_cols(), **_hdr_map(self.header, PAY_COLS, False)}
        if not self.p.params.get("effective_from"):
            # «حقوق» is the main wage list (user): valid from the first month on record unless a date is chosen
            first = self.s.scalar(select(func.min(Attendance.work_date)))
            if first:
                j = jdatetime.date.fromgregorian(date=first)
                self.p.params["effective_from"] = jalali_month_range(j.year, j.month)[0]
            else:
                self.p.problems.append("تاریخ شروع اعتبار مزد را وارد کنید")
        for rn, row in self.body:
            r = Row(rn, "")
            nid, name = _person(row, cols, r)
            if not nid and not name:
                continue
            r.label = name or nid
            try:
                wage = number(row[cols["daily_wage"]]) if "daily_wage" in cols else None
            except ValueError as ex:
                r.errors.append(str(ex))
                wage = None
            if not wage:
                r.errors.append("مزد روزانه خالی است")
            e = self._resolve(r, nid, name)
            if e and wage and not r.errors:
                cur = self.s.scalar(select(WageRate).where(WageRate.employee_id == e.id, WageRate.effective_to.is_(None)))
                r.action = "unchanged" if cur and cur.daily_wage == int(wage) else ("update" if cur else "create")
            r.detail = f"{int(wage):,}" if wage else ""
            r.data = {"nid": nid, "name": name, "wage": int(wage) if wage else None}
            if r.errors:
                r.action = "error"
            self.p.rows.append(r)

    # --- advances (مساعده) from مالی.xlsx
    def advances(self):
        cols = {**self._person_cols(), **_hdr_map(self.header, ADV_COLS, False)}
        # «شماره حساب / کارت / شبا» appears twice: bank name, then the number
        acc = [i for i, h in enumerate(self.header) if norm(h).startswith(norm("شماره حساب"))]
        for rn, row in self.body:
            cell = lambda k: row[cols[k]] if k in cols and cols[k] < len(row) else None  # noqa: E731
            r = Row(rn, "")
            nid, name = _person(row, cols, r)
            raw_amt = cell("amount")
            if not nid and not name or raw_amt in (None, "", 0):
                continue  # blank template / pivot rows
            r.label = name or nid
            d = self._date(cell("date"), r)
            try:
                amt = number(raw_amt)
            except ValueError as ex:
                r.errors.append(str(ex))
                amt = None
            if amt is not None and amt <= 0:
                r.errors.append("مبلغ باید مثبت باشد")
            e = self._resolve(r, nid, name)
            account = " ".join(str(row[i]) for i in acc if i < len(row) and row[i] not in (None, "")) or None
            receipt = clean_text(cell("receipt"))
            r.detail = f"{to_jalali_str(d) if d else ''}  {int(amt):,} ریال" if amt else ""
            r.data = {"nid": nid, "name": name, "date": d, "amount": int(amt) if amt else None,
                      "account": account, "receipt": receipt, "notes": clean_text(cell("notes"))}
            if r.errors:
                r.action = "error"
            elif e:
                rcpt = Advance.receipt.is_(None) if receipt is None else Advance.receipt == receipt
                same = self.s.scalar(select(Advance.id).where(Advance.employee_id == e.id, Advance.paid_on == d,
                                                              Advance.amount == int(amt), rcpt))
                r.action = "unchanged" if same else "create"
            self.p.rows.append(r)

    # --- attendance grid
    def attendance(self):
        rng = self._month_ok()
        cols = self._person_cols()
        days = {i: _day_no(v) for i, v in enumerate(self.header) if _day_no(v)}
        if "national_id" not in cols and "name" not in cols:
            self.p.problems.append("ستون کد ملی/نام پیدا نشد")
            return
        last_day = (rng[1] - rng[0]).days + 1 if rng else 31
        for rn, row in self.body:
            r = Row(rn, "")
            nid, name = _person(row, cols, r)
            if not nid and not name:
                continue
            r.label = name or nid
            present, bad = [], []
            for ci, dn in days.items():
                v = row[ci] if ci < len(row) else None
                try:
                    n = number(v)
                except ValueError:
                    bad.append(f"روز {dn}: «{v}»")
                    continue
                if n is None or n == 0:
                    continue
                if n in PRESENT_TYPOS:
                    r.warnings.append(f"روز {dn}: «{n:g}» اشتباه تایپی است و «حاضر» ثبت شد")
                    n = 1
                if n != 1:
                    bad.append(f"روز {dn}: {v:g}" if isinstance(v, (int, float)) else f"روز {dn}: {v}")
                elif dn > last_day:
                    bad.append(f"روز {dn} در این ماه وجود ندارد")
                else:
                    present.append(dn)
            if bad:
                r.errors.append("مقدار نامعتبر (فقط ۰ یا ۱): " + "، ".join(bad[:6]))
            e = self._resolve(r, nid, name)
            r.detail = f"{len(present)} روز حضور"
            r.data = {"nid": nid, "name": name, "days": present,
                      "job_title": clean_text(row[cols["job_title"]]) if "job_title" in cols and cols["job_title"] < len(row) else None}
            if r.errors:
                r.action = "error"
            elif e and rng:
                dates = {rng[0].toordinal() + d - 1 for d in present}
                have = {a.work_date.toordinal(): a.status for a in self.s.scalars(
                    select(Attendance).where(Attendance.employee_id == e.id, Attendance.work_date.between(*rng)))}
                new = sum(1 for d in dates if d not in have)
                upd = sum(1 for d in dates if have.get(d) not in (None, "present")) + \
                    sum(1 for d, st in have.items() if st == "present" and d not in dates)
                r.action = "create" if new and not have else ("update" if new or upd else "unchanged")
            self.p.rows.append(r)

    # --- per-person piecework
    def piecework(self):
        cols = {**self._person_cols(), **_hdr_map(self.header, _aliases({"تاریخ": "date"}), False)}
        icols = _hdr_map(self.header, PIECE_COLS)
        if not icols:
            self.p.problems.append("هیچ ستون کارکرد (میلگرد، خاموت، جوش، مونتاژ) پیدا نشد")
        seen = {}
        for rn, row in self.body:
            r = Row(rn, "")
            nid, name = _person(row, cols, r)
            raw_date = row[cols["date"]] if cols.get("date", 999) < len(row) else None
            qty = {}
            for code, ci in icols.items():
                try:
                    n = number(row[ci]) if ci < len(row) else None
                except ValueError as ex:
                    r.errors.append(f"{self.items[code].title}: {ex}")
                    continue
                if n:
                    if n < 0:
                        r.errors.append(f"{self.items[code].title}: مقدار منفی")
                    qty[code] = n
            if not qty and not r.errors:
                continue  # template row or a day with nothing done
            if not nid and not name and raw_date in (None, ""):
                continue  # formula-only template row (no person, no date)
            if not nid and not name:
                r.errors.append("ردیف کارکرد بدون نام و کد ملی")
            d = self._date(raw_date, r)
            r.label = f"{name or nid} – {raw_date}"
            r.detail = "، ".join(f"{self.items[c].title}: {q:g}" for c, q in qty.items())
            e = self._resolve(r, nid, name) if (nid or name) else None
            key = (d, nid or name_key(name))
            if d and key in seen and not r.errors:
                if seen[key] != qty:
                    r.errors.append(f"همین شخص و تاریخ در ردیف {seen[key + ('row',)]} هم آمده با مقادیر دیگر")
            seen[key], seen[key + ("row",)] = qty, rn
            r.data = {"nid": nid, "name": name, "date": d, "qty": qty}
            if r.errors:
                r.action = "error"
            elif e:
                have = {x.work_item_id: x.quantity for x in self.s.scalars(
                    select(PieceworkEntry).where(PieceworkEntry.employee_id == e.id, PieceworkEntry.work_date == d))}
                want = {self.items[c].id: q for c, q in qty.items()}
                r.action = "unchanged" if all(have.get(k) == v for k, v in want.items()) else ("update" if have else "create")
            self.p.rows.append(r)

    # --- monthly payroll
    def payroll(self):
        rng = self._month_ok()
        cols = {**self._person_cols(), **_hdr_map(self.header, PAY_COLS, False)}
        contract = [i for i, h in enumerate(self.header) if norm(h) == norm("کارکرد کنتراتی")]
        att = cols.get("attendance_days", 0)
        if len(contract) >= 2:
            cols["contract_days"], cols["piecework_amount"] = contract[0], contract[1]
        elif contract:
            cols["contract_days" if contract[0] < att else "piecework_amount"] = contract[0]
        fields = ["daily_wage", "contract_days", "attendance_days", "disciplinary_h", "hourly_deduction_h",
                  "incentive_ot_h", "hourly_ot_h", "final_hours", "piecework_amount", "advance", "final_pay"]
        for rn, row in self.body:
            r = Row(rn, "")
            nid, name = _person(row, cols, r)
            if not nid and not name:
                continue
            r.label = name or nid
            vals = {}
            for f in fields:
                if f in cols and cols[f] < len(row):
                    try:
                        vals[f] = number(row[cols[f]])
                    except ValueError as ex:
                        r.errors.append(f"{f}: {ex}")
            for f in ("daily_wage", "piecework_amount", "advance", "final_pay"):
                if vals.get(f) is not None:
                    vals[f] = int(round(vals[f]))
            e = self._resolve(r, nid, name)
            r.detail = f"حقوق نهایی: {vals.get('final_pay') or 0:,}"
            r.data = {"nid": nid, "name": name, "vals": vals}
            if r.errors:
                r.action = "error"
            elif e and rng:
                cur = self.s.scalar(select(PayrollRecord).where(PayrollRecord.employee_id == e.id,
                                    PayrollRecord.year == self.p.params["year"], PayrollRecord.month == self.p.params["month"]))
                r.action = "create" if not cur else ("unchanged" if all(getattr(cur, k) == v for k, v in vals.items()) else "update")
            self.p.rows.append(r)

    # --- contractor daily sheets
    def basket_daily(self):
        self._daily(BASKET_COLS)

    def concrete_daily(self):
        self._daily(CONCRETE_COLS)

    def _daily(self, aliases):
        cid = self.p.params.get("contractor_id")
        if not cid:
            self.p.problems.append("پیمانکار این برگه مشخص نیست")
        icols = _hdr_map(self.header, aliases)
        base = _hdr_map(self.header, _aliases({"تاریخ": "date", "تعداد نفر": "headcount", "تعداد سرویس": "transport",
                                               "توضیحات": "notes"}), False)
        seen = {}
        for rn, row in self.body:
            raw = row[base["date"]] if base["date"] < len(row) else None
            if raw in (None, ""):
                continue
            if not re.search(r"\d", str(raw)):
                continue  # a label like «جمع کل»
            r = Row(rn, str(raw))
            d = self._date(raw, r)
            vals = {}
            for key, ci in [("headcount", base.get("headcount")), ("transport", base.get("transport")), *icols.items()]:
                if ci is None or ci >= len(row):
                    continue
                try:
                    n = number(row[ci])
                except ValueError as ex:
                    r.errors.append(f"{key}: {ex}")
                    continue
                if n is not None and n < 0:
                    r.errors.append(f"{key}: مقدار منفی")
                elif n:
                    vals[key] = n
            if not vals and not r.errors:
                continue  # no work recorded that day
            if d in seen and not r.errors:
                r.errors.append(f"تاریخ تکراری (ردیف {seen[d]})")
            seen[d] = rn
            notes = clean_text(row[base["notes"]]) if "notes" in base and base["notes"] < len(row) else None
            r.detail = "، ".join(f"{self.items[k].title if k in self.items else {'headcount': 'نفر', 'transport': 'سرویس'}[k]}: {v:g}" for k, v in vals.items())
            r.data = {"date": d, "vals": vals, "notes": notes}
            if r.errors:
                r.action = "error"
            elif cid:
                rep = self.s.scalar(select(DailyReport).where(DailyReport.report_date == d, DailyReport.contractor_id == cid))
                if rep:
                    lines = {self.s.get(WorkItem, l.work_item_id).code: l.quantity for l in rep.lines}
                    same = (rep.headcount or 0) == vals.get("headcount", 0) and (rep.transport_count or 0) == vals.get("transport", 0) \
                        and all(lines.get(k) == v for k, v in vals.items() if k in self.items)
                    r.action = "unchanged" if same else "update"
            self.p.rows.append(r)


# ----------------------------------------------------------------------------------------------- commit
def commit(plans: list[SheetPlan]) -> dict:
    """Write every selected plan in one transaction. Rows with errors are left out (they were shown)."""
    todo = sorted([p for p in plans if p.selected and not p.problems], key=lambda p: COMMIT_ORDER.index(p.kind))
    totals = {"create": 0, "update": 0, "unchanged": 0, "error": 0, "sheets": 0}
    with session_scope() as s:
        res = Resolver(s)
        items = {w.code: w for w in s.scalars(select(WorkItem))}
        batches = {}
        for p in todo:
            fn = getattr(_Writer(s, res, items, p), p.kind)
            for r in p.rows:
                if r.action in ("error", "unchanged"):
                    totals[r.action] += 1
                    continue
                fn(r)
                totals[r.action] += 1
            totals["sheets"] += 1
            c = p.counts()
            key = str(p.file)
            if key not in batches:
                batches[key] = ImportBatch(module="excel", file_name=p.file.name, file_hash=file_hash(p.file))
                s.add(batches[key])
            b = batches[key]
            b.created, b.updated, b.errors = (b.created or 0) + c["create"], (b.updated or 0) + c["update"], (b.errors or 0) + c["error"]
            audit(s, "import", "import", summary=f"ورود «{p.title}» از {p.file.name} / {p.sheet}: "
                  f"{c['create']} جدید، {c['update']} اصلاح، {c['error']} خطا")
    return totals


class _Writer:
    def __init__(self, s, res, items, p):
        self.s, self.res, self.items, self.p = s, res, items, p
        self.cid = p.params.get("contractor_id")

    def _emp(self, r):
        return self.res.get_or_create(r.data["nid"], r.data["name"], self.cid, r.data.get("job_title"))

    def employees(self, r):
        d = dict(r.data)
        nid = d.pop("nid")
        e = self.res.by_nid.get(nid)
        if e is None:
            e = Employee(national_id=nid)
            self.s.add(e)
            self.res.by_nid[nid] = e
        for k, v in d.items():
            if k == "extra":
                e.extra = {**(e.extra or {}), **v}
            elif v is not None or k == "active":
                setattr(e, k, v)
        e.name_key = name_key(e.full_name)
        self.s.flush()
        self.res.by_key.setdefault(e.name_key, [])
        if e not in self.res.by_key[e.name_key]:
            self.res.by_key[e.name_key].append(e)

    def wages(self, r):
        e = self._emp(r)
        start = self.p.params["effective_from"]
        cur = self.s.scalar(select(WageRate).where(WageRate.employee_id == e.id, WageRate.effective_to.is_(None)))
        if cur:
            cur.effective_to = date.fromordinal(start.toordinal() - 1) if start > cur.effective_from else cur.effective_from
        self.s.add(WageRate(employee_id=e.id, daily_wage=r.data["wage"], effective_from=start, notes=f"ورود از {self.p.file.name}"))

    def advances(self, r):
        e = self._emp(r)
        self.s.add(Advance(employee_id=e.id, paid_on=r.data["date"], amount=r.data["amount"], account=r.data["account"],
                           receipt=r.data["receipt"], notes=r.data["notes"], source="import"))

    def attendance(self, r):
        e = self._emp(r)
        first, last = jalali_month_range(self.p.params["year"], self.p.params["month"])
        have = {a.work_date: a for a in self.s.scalars(select(Attendance).where(
            Attendance.employee_id == e.id, Attendance.work_date.between(first, last)))}
        want = {date.fromordinal(first.toordinal() + d - 1) for d in r.data["days"]}
        for d in want:
            if d in have:
                have[d].status = "present"
            else:
                self.s.add(Attendance(work_date=d, employee_id=e.id, status="present"))
        for d, a in have.items():
            if d not in want and a.status == "present":
                a.status = "absent"  # the sheet now says 0 for that day

    def piecework(self, r):
        e = self._emp(r)
        d = r.data["date"]
        have = {x.work_item_id: x for x in self.s.scalars(select(PieceworkEntry).where(
            PieceworkEntry.employee_id == e.id, PieceworkEntry.work_date == d))}
        for code, q in r.data["qty"].items():
            wid = self.items[code].id
            if wid in have:
                have[wid].quantity = q
            else:
                self.s.add(PieceworkEntry(work_date=d, employee_id=e.id, work_item_id=wid, quantity=q))
        self.s.flush()

    def payroll(self, r):
        e = self._emp(r)
        y, m = self.p.params["year"], self.p.params["month"]
        rec = self.s.scalar(select(PayrollRecord).where(PayrollRecord.employee_id == e.id, PayrollRecord.year == y, PayrollRecord.month == m))
        if rec is None:
            rec = PayrollRecord(employee_id=e.id, year=y, month=m, source="import")
            self.s.add(rec)
        for k, v in r.data["vals"].items():
            setattr(rec, k, v)
        rec.notes = f"ورود از {self.p.file.name}"
        self.s.flush()

    def basket_daily(self, r):
        self._daily(r)

    def concrete_daily(self, r):
        self._daily(r)

    def _daily(self, r):
        d, vals = r.data["date"], r.data["vals"]
        rep = self.s.scalar(select(DailyReport).where(DailyReport.report_date == d, DailyReport.contractor_id == self.cid))
        if rep is None:
            rep = DailyReport(report_date=d, contractor_id=self.cid)
            self.s.add(rep)
        rep.headcount = int(vals["headcount"]) if "headcount" in vals else rep.headcount
        rep.transport_count = int(vals["transport"]) if "transport" in vals else rep.transport_count
        if r.data["notes"]:
            rep.notes = r.data["notes"]
        lines = {l.work_item_id: l for l in rep.lines}
        for code, q in vals.items():
            if code not in self.items:
                continue
            wid = self.items[code].id
            if wid in lines:
                lines[wid].quantity = q
            else:
                rep.lines.append(DailyReportLine(work_item_id=wid, quantity=q))
        self.s.flush()
