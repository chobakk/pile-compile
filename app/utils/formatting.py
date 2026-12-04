from app.utils.jalali import fa


def num(value, decimals: int = 0) -> str:
    """1234567 → '۱٬۲۳۴٬۵۶۷'. None → ''."""
    if value is None:
        return ""
    s = f"{value:,.{decimals}f}".replace(",", "٬")
    return fa(s)
