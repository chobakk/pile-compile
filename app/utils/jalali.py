"""Jalali <-> Gregorian. The DB stores Gregorian dates; the UI shows and accepts Jalali."""
import re
from datetime import date, datetime

import jdatetime

FA_DIGITS = str.maketrans("0123456789", "۰۱۲۳۴۵۶۷۸۹")
TO_EN_DIGITS = str.maketrans("۰۱۲۳۴۵۶۷۸۹٠١٢٣٤٥٦٧٨٩", "01234567890123456789")
MONTHS = ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"]
WEEKDAYS = ["شنبه", "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه"]


def fa(value) -> str:
    return str(value).translate(FA_DIGITS)


def en_digits(text: str) -> str:
    return text.translate(TO_EN_DIGITS)


def to_jalali_str(d: date | datetime | None, with_time: bool = False) -> str:
    if d is None:
        return ""
    if isinstance(d, datetime):
        j = jdatetime.datetime.fromgregorian(datetime=d)
        return j.strftime("%Y/%m/%d %H:%M" if with_time else "%Y/%m/%d")
    return jdatetime.date.fromgregorian(date=d).strftime("%Y/%m/%d")


def parse_jalali(text) -> date | None:
    """'1405/8/1', '۱۴۰۵-۰۸-۰۱', 14050801 → Gregorian date. Empty → None. Bad → ValueError (Persian message)."""
    if text is None:
        return None
    if isinstance(text, (date, datetime)):
        d = text.date() if isinstance(text, datetime) else text
        if d.year < 1700:  # Excel turned "1405/08/01" into a fake Gregorian date: its parts are Jalali
            return jdatetime.date(d.year, d.month, d.day).togregorian()
        return d  # a real Gregorian date
    s = en_digits(str(text)).strip()
    if not s:
        return None
    m = re.fullmatch(r"(\d{4})[/\-.](\d{1,2})[/\-.](\d{1,2})", s) or re.fullmatch(r"(\d{4})(\d{2})(\d{2})", s)
    if not m:
        raise ValueError(f"تاریخ «{text}» نامعتبر است (نمونه درست: ۱۴۰۵/۰۸/۰۱)")
    y, mo, d = map(int, m.groups())
    try:
        return jdatetime.date(y, mo, d).togregorian()
    except ValueError:
        raise ValueError(f"تاریخ «{text}» در تقویم شمسی وجود ندارد") from None


def jalali_month_range(year: int, month: int) -> tuple[date, date]:
    """First and last Gregorian day of a Jalali month (handles 29/30/31-day months and leap Esfand)."""
    first = jdatetime.date(year, month, 1)
    nxt = jdatetime.date(year + (month == 12), month % 12 + 1, 1)
    return first.togregorian(), date.fromordinal(nxt.togregorian().toordinal() - 1)


def today_jalali_long() -> str:
    j = jdatetime.date.today()
    return fa(f"{WEEKDAYS[j.weekday()]} {j.day} {MONTHS[j.month - 1]} {j.year}")
