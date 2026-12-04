"""Default master data. Idempotent: only inserts what is missing, never changes user edits.
Values come from the spec and the real Excel templates (docs/findings-from-excel.md). No prices."""
from sqlalchemy import select
from sqlalchemy.orm import Session

from app.models import AppSetting, BasketType, Contractor, MaterialSize, PileType, WorkItem

CONTRACTORS = [
    ("محمودیان", "محمودیان", "پیمانکار اصلی تولید شمع بتنی و نظارت تولید"),
    ("خوشرو", "سبد باف", "ساخت سبد آرماتور (سبدبافی)"),
    ("دورقی", "بتن ریز", "بتن‌ریزی، قالب‌بندی و درآوردن شمع"),
]
COMBOS = [(1, 12), (1, 15), (2, 12), (2, 15)]
SETTINGS = {
    "curing_steam_hours": 13,
    "curing_total_hours": 18,
    "employee_contractor_exclusions": [],  # spec rule awaiting confirmation (docs/open-questions.md #1)
    "auto_backup_daily": True,
}


def _work_items(pt: dict, bt: dict) -> list[dict]:
    items = []
    for i, (p, l) in enumerate(COMBOS):
        items.append(dict(code=f"basket_p{p}_{l}", title=f"سبد پارت {p} - {l} متری", group="basket", basket_type_id=bt[(p, l)], sort=10 + i))
        items.append(dict(code=f"pour_p{p}_{l}", title=f"بتن‌ریزی پارت {p} - {l} متری", group="concrete", pile_type_id=pt[(p, l)], sort=20 + i))
    ops = [("cover_make", "ساخت کاور"), ("mold_oil", "روغن‌کاری قالب"), ("pile_demold", "درآوردن شمع"),
           ("basket_place_12", "جاگذاری سبد ۱۲ متری"), ("basket_place_15", "جاگذاری سبد ۱۵ متری"), ("box_place", "جاگذاری باکس")]
    items += [dict(code=c, title=t, group="concrete_op", sort=30 + i) for i, (c, t) in enumerate(ops)]
    cons = [("rebar_used", "میلگرد مصرف‌شده"), ("stirrup_used", "خاموت مصرف‌شده"), ("box_used", "باکس مصرف‌شده")]
    items += [dict(code=c, title=t, group="consumption", sort=40 + i) for i, (c, t) in enumerate(cons)]
    per = [("rebar_cut", "rebar_cut_8", "برش میلگرد ۸"), ("rebar_cut", "rebar_cut_10", "برش میلگرد ۱۰"),
           ("rebar_cut", "rebar_cut_20_low", "برش میلگرد ۲۰ کم"), ("rebar_cut", "rebar_cut_20_high", "برش میلگرد ۲۰ زیاد"),
           ("stirrup", "stirrup_8", "خاموت ۸"), ("stirrup", "stirrup_10", "خاموت ۱۰"),
           ("box_weld", "weld_tip", "فول جوش باکس نوک با شاخک"), ("box_weld", "weld_mid", "فول جوش باکس میانی با شاخک"),
           ("box_weld", "weld_hammer", "فول جوش باکس چکش‌خور با شاخک"),
           ("box_assembly", "assembly_tip", "مونتاژ باکس نوک با شاخک"), ("box_assembly", "assembly_mid", "مونتاژ باکس میانی با شاخک"),
           ("box_assembly", "assembly_hammer", "مونتاژ باکس چکش‌خور با شاخک")]
    items += [dict(code=c, title=t, group=g, per_person=True, sort=50 + i) for i, (g, c, t) in enumerate(per)]
    return items


def seed_defaults(s: Session) -> None:
    have = set(s.scalars(select(Contractor.name)))
    for name, label, role in CONTRACTORS:
        if name not in have:
            s.add(Contractor(name=name, workshop_label=label, role=role))

    for Model, fmt in ((PileType, "پارت {p} - {l} متری"), (BasketType, "سبد پارت {p} - {l} متری")):
        have = {(r.part, r.length_m) for r in s.scalars(select(Model))}
        for p, l in COMBOS:
            if (p, l) not in have:
                s.add(Model(part=p, length_m=l, title=fmt.format(p=p, l=l)))

    have = {(r.kind, r.size_mm) for r in s.scalars(select(MaterialSize))}
    for kind, size in [("stirrup", 8), ("stirrup", 10), ("rebar", 8), ("rebar", 10), ("rebar", 20)]:
        if (kind, size) not in have:
            s.add(MaterialSize(kind=kind, size_mm=size))
    s.flush()

    pt = {(r.part, r.length_m): r.id for r in s.scalars(select(PileType))}
    bt = {(r.part, r.length_m): r.id for r in s.scalars(select(BasketType))}
    have = set(s.scalars(select(WorkItem.code)))
    for it in _work_items(pt, bt):
        if it["code"] not in have:
            s.add(WorkItem(**it))

    have = set(s.scalars(select(AppSetting.key)))
    for k, v in SETTINGS.items():
        if k not in have:
            s.add(AppSetting(key=k, value=v))
