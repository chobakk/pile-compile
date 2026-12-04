from app.utils.jalali import en_digits


def normalize_national_id(value) -> str:
    """Excel stores national IDs as numbers and drops leading zeros: 123456789 → '0123456789'."""
    if value is None:
        return ""
    s = en_digits(str(value)).strip()
    if s.endswith(".0"):
        s = s[:-2]
    s = "".join(ch for ch in s if ch.isdigit())
    return s.zfill(10) if 7 <= len(s) <= 10 else s


def national_id_checksum_ok(nid: str) -> bool:
    if len(nid) != 10 or not nid.isdigit() or len(set(nid)) == 1:
        return False
    s = sum(int(nid[i]) * (10 - i) for i in range(9)) % 11
    check = int(nid[9])
    return check == s if s < 2 else check == 11 - s


_AR_TO_FA = str.maketrans({"ي": "ی", "ى": "ی", "ك": "ک", "ة": "ه", "ۀ": "ه", "أ": "ا", "إ": "ا", "آ": "ا",
                           "‌": "", "‏": "", "‎": "", " ": ""})


def name_key(name) -> str:
    """'علي رضايي ' and 'علی  رضایی' → same key (Arabic letters, ZWNJ and spaces ignored)."""
    return str(name or "").translate(_AR_TO_FA).strip()


def clean_text(value) -> str | None:
    if value is None:
        return None
    s = " ".join(str(value).split())  # collapses the double spaces common in the sheets
    return s or None


def clean_digits(value) -> str | None:
    if value is None:
        return None
    s = en_digits(str(value)).strip()
    if s.endswith(".0"):
        s = s[:-2]
    return s.replace(" ", "").replace("-", "") or None
