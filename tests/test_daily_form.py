from datetime import date

from app.ui.pages.attendance import has_lunch

D = date(2026, 11, 17)


def row(cid, status="present", lunch=()):
    return {"contractor_id": cid, "marks": {D: status}, "lunch": set(lunch)}


def test_lunch_rule():
    opt_in = {2}  # خوشرو
    assert has_lunch(row(1), D, opt_in)               # محمودیان: always when present
    assert has_lunch(row(3), D, opt_in)               # دورقی: always when present
    assert not has_lunch(row(2), D, opt_in)           # خوشرو: only on request
    assert has_lunch(row(2, lunch=[D]), D, opt_in)
    assert not has_lunch(row(1, "absent"), D, opt_in)
