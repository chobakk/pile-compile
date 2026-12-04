from datetime import date

import pytest

from app.utils.jalali import fa, jalali_month_range, parse_jalali, to_jalali_str
from app.utils.validators import name_key, national_id_checksum_ok, normalize_national_id
from conftest import make_nid


def test_jalali_roundtrip_and_formats():
    d = parse_jalali("1405/08/01")
    assert to_jalali_str(d) == "1405/08/01"
    assert parse_jalali("۱۴۰۵/۸/۱") == d
    assert parse_jalali("14050801") == d
    assert parse_jalali("") is None


def test_jalali_invalid_raises_persian():
    with pytest.raises(ValueError):
        parse_jalali("1405/13/01")
    with pytest.raises(ValueError):
        parse_jalali("1405/07/31")  # Mehr has 30 days


def test_month_ranges_at_boundaries():
    s, e = jalali_month_range(1405, 6)  # Shahrivar: 31 days
    assert (e - s).days == 30
    s, e = jalali_month_range(1405, 7)  # Mehr: 30 days
    assert (e - s).days == 29
    s, e = jalali_month_range(1404, 12)
    assert to_jalali_str(e + (date(2000, 1, 2) - date(2000, 1, 1))) == "1405/01/01"


def test_national_id():
    assert normalize_national_id(123456789) == "0123456789"
    assert normalize_national_id("۰۱۲۳۴۵۶۷۸۹") == "0123456789"
    assert normalize_national_id(123456789.0) == "0123456789"
    nid = make_nid("001234567")
    assert national_id_checksum_ok(nid)
    assert not national_id_checksum_ok(nid[:9] + str((int(nid[9]) + 1) % 10))
    assert not national_id_checksum_ok("1111111111")


def test_name_key_ignores_arabic_letters_and_spaces():
    assert name_key("علي رضايي ") == name_key("علی  رضایی") == name_key("علی‌رضایی")


def test_fa_digits():
    assert fa("1405/08") == "۱۴۰۵/۰۸"
