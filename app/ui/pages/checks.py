"""بررسی داده‌ها: نفرات تکراری، کد ملی نامعتبر، تاریخ آینده، خالص منفی؛ با ادغام نفر تکراری."""
from PySide6.QtWidgets import QHBoxLayout, QLabel, QVBoxLayout, QWidget

from app.services import checks_service
from app.services import employee_service as es
from app.ui.widgets import Card, Col, DataTable, KpiCard, button, confirm, error, toast

SEV = {"bad": "مهم", "warn": "هشدار", "info": "اطلاع"}


class ChecksPage(QWidget):
    title, subtitle = "بررسی داده‌ها", "مشکلاتی که باید یک نفر نگاه کند؛ نفر تکراری را می‌شود ادغام کرد"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        lay.setSpacing(14)
        k = QHBoxLayout()
        self.kpis = {s: KpiCard(t, ic, c, "مورد") for s, t, ic, c in
                     [("bad", "مهم", "alert-octagon", "#F43F5E"), ("warn", "هشدار", "alert", "#F59E0B"),
                      ("info", "اطلاع", "information", "#38BDF8")]}
        for w in self.kpis.values():
            k.addWidget(w)
        lay.addLayout(k)
        bar = QHBoxLayout()
        hint = QLabel("برای «نفر تکراری»: ردیف را انتخاب کنید و «ادغام» بزنید. کد ملی اول نگه داشته می‌شود (کد معتبر)، "
                      "سوابق دومی به آن منتقل و دومی غیرفعال می‌شود؛ چیزی حذف نمی‌شود و قبلش پشتیبان گرفته می‌شود.")
        hint.setObjectName("Muted")
        hint.setWordWrap(True)
        merge, again = button("ادغام", "account-multiple-check", "Primary"), button("بررسی دوباره", "refresh")
        merge.clicked.connect(self.merge)
        again.clicked.connect(self.refresh)
        bar.addWidget(hint, 1)
        bar.addWidget(again)
        bar.addWidget(merge)
        lay.addLayout(bar)
        card = Card()
        self.table = DataTable([Col("sev_t", "اهمیت", width=70), Col("kind", "نوع", width=120), Col("name", "نام / بخش"),
                                Col("national_id", "کد ملی", "nid"), Col("date", "تاریخ", "date"), Col("detail", "توضیح")],
                               "بررسی داده‌ها", ("check-decagram", "مشکلی پیدا نشد", "داده‌ها مرتب‌اند ✓"))
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        rows = checks_service.run()
        self.table.set_rows([{**r, "sev_t": SEV[r["sev"]], "_color": r["sev"] if r["sev"] != "info" else None} for r in rows])
        for s, w in self.kpis.items():
            w.set(sum(1 for r in rows if r["sev"] == s))

    def merge(self):
        row = self.table.current()
        if not row or row["kind"] != "نفر تکراری":
            return error(self, "یک ردیف «نفر تکراری» را انتخاب کنید")
        keep, *drops = row["ids"]
        nids = row["national_id"].split(" / ")
        if not confirm(self, f"«{row['name']}» با کد ملی {nids[0]} نگه داشته شود و {' و '.join(nids[1:])} در آن ادغام شود؟\n\n"
                             "قبل از ادغام پشتیبان گرفته می‌شود."):
            return
        from app.services import backup_service
        try:
            backup_service.create_backup(kind="pre_merge")
            res = [es.merge_employees(keep, d) for d in drops]
        except Exception as e:  # noqa: BLE001 - shown to the user; the backup is there to undo
            return error(self, f"ادغام انجام نشد:\n{e}")
        self.refresh()
        toast(self, f"ادغام شد ✓  {sum(r['moved'] for r in res)} سابقه منتقل شد")
