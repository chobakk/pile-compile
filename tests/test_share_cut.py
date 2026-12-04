"""برش pay is split evenly between everyone who cut that day; entered quantities stay as they are."""
from datetime import date
from types import SimpleNamespace

from app.services.production_service import _share_cut


class NS(SimpleNamespace):
    __hash__ = object.__hash__  # like ORM rows: hashed by identity


def test_cut_pay_split_between_crew():
    big, small, stir = NS(group="rebar_cut", code="b"), NS(group="rebar_cut", code="s"), NS(group="stirrup", code="x")
    a, b = NS(id=1, last_name="a"), NS(id=2, last_name="b")
    d = date(2026, 12, 1)
    # a cut 4 big, b cut 2 small: shown as entered, paid 2 big + 1 small each
    out = _share_cut([(big, a, d, 4, "n"), (small, b, d, 2, None), (stir, a, d, 5, None)])
    got = {(e.id, w.code): (q, pay) for w, e, _, q, _, pay in out}
    assert got == {(1, "b"): (4, 2), (2, "b"): (0, 2), (1, "s"): (0, 1), (2, "s"): (2, 1), (1, "x"): (5, 5)}
    assert (big, a, d, 4, "n", 2) in out  # notes kept with the person's own entry
