"""قیمت‌ها: قیمت هر کار برای یک بازه (گذشته یا آینده)؛ مبلغ تولید هر روز با قیمت همان روز حساب می‌شود."""
from PySide6.QtWidgets import (QCheckBox, QDialog, QDialogButtonBox, QDoubleSpinBox, QFormLayout, QHBoxLayout, QLabel, QLineEdit,
                               QVBoxLayout, QWidget)

from app.services import production_service as ps
from app.utils.jalali import fa
from app.ui.widgets import Card, Col, DataTable, JalaliDateEdit, button, combo, error, set_combo, toast


class PriceDialog(QDialog):
    def __init__(self, parent, item_id=None):
        super().__init__(parent)
        self.setWindowTitle("تغییر قیمت")
        self.setMinimumWidth(480)
        f = QFormLayout(self)
        self.item = combo([(f"{r['group']} – {r['item']}", r["id"]) for r in ps.price_list()])
        set_combo(self.item, item_id)
        self.price = QDoubleSpinBox()  # QSpinBox stops at 2.1 billion
        self.price.setDecimals(0)
        self.price.setRange(0, 1e11)
        self.price.setSingleStep(50_000)
        self.price.setGroupSeparatorShown(True)
        self.price.setSuffix(" ریال")
        self.start = JalaliDateEdit()
        self.end = JalaliDateEdit(optional=True)
        self.end.setPlaceholderText("خالی = تا تغییر بعدی")
        self.group = QCheckBox("همه کارهای همین گروه (مثلاً هر سه نوع مونتاژ)")
        self.notes = QLineEdit()
        self.now = QLabel()
        self.now.setObjectName("Muted")
        self.item.currentIndexChanged.connect(self._show_current)
        for t, w in [("کار", self.item), ("قیمت فعلی", self.now), ("قیمت جدید", self.price), ("از تاریخ", self.start),
                     ("تا تاریخ", self.end), ("", self.group), ("توضیحات", self.notes)]:
            f.addRow(t, w)
        hint = QLabel("می‌شود قیمت گذشته را هم عوض کرد: همه تولید آن بازه با قیمت جدید حساب می‌شود و "
                      "بیرون از بازه دست نمی‌خورد. «تا تاریخ» خالی یعنی تا تغییر قیمت بعدی.")
        hint.setObjectName("Muted")
        hint.setWordWrap(True)
        f.addRow(hint)
        bb = QDialogButtonBox(QDialogButtonBox.Save | QDialogButtonBox.Cancel)
        bb.button(QDialogButtonBox.Save).setText("ثبت قیمت")
        bb.button(QDialogButtonBox.Save).setObjectName("Primary")
        bb.button(QDialogButtonBox.Cancel).setText("انصراف")
        bb.accepted.connect(self.save)
        bb.rejected.connect(self.reject)
        f.addRow(bb)
        self._show_current()

    def _show_current(self):
        r = next((r for r in ps.price_list() if r["id"] == self.item.currentData()), None)
        self.now.setText(fa(f"{r['price']:,} ریال {r['basis']}") if r and r["price"] is not None else "ثبت نشده")
        if r and r["price"] is not None:
            self.price.setValue(r["price"])

    def save(self):
        try:
            ids = self.item.currentData()
            if self.group.isChecked():
                grp = next(r["group"] for r in ps.price_list() if r["id"] == ids)
                ids = [r["id"] for r in ps.price_list() if r["group"] == grp]
            ps.set_price(ids, int(self.price.value()), self.start.date(), self.end.date(), self.notes.text().strip() or None)
        except ValueError as e:
            return error(self, e)
        self.accept()


class PricesPage(QWidget):
    title, subtitle = "قیمت‌ها", "قیمت هر کار برای هر بازه؛ تولید هر روز با قیمت همان روز حساب می‌شود"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        lay.setSpacing(14)
        bar = QHBoxLayout()
        self.on = JalaliDateEdit()
        self.on.editingFinished.connect(self.refresh)
        change = button("تغییر قیمت", "tag-arrow-up", "Primary")
        change.clicked.connect(lambda: self.change(self.table.current()))
        for w in (QLabel("قیمت‌ها در تاریخ:"), self.on):
            bar.addWidget(w)
        bar.addStretch()
        bar.addWidget(change)
        lay.addLayout(bar)
        card = Card()
        self.table = DataTable([Col("group", "گروه", width=150), Col("item", "کار", width=230),
                                Col("price", "قیمت (ریال)", "money"), Col("basis", "واحد قیمت"), Col("since", "از تاریخ", "date")],
                               "قیمت‌ها", ("tag-off", "کاری برای قیمت‌گذاری نیست", ""))
        self.table.activated.connect(self.show_history)
        self.table.view.clicked.connect(lambda _i: self.show_history(self.table.current()))
        card.lay.addWidget(self.table)
        lay.addWidget(card, 3)
        hist = Card("سابقه قیمت کار انتخاب‌شده", "history")
        self.history = DataTable([Col("from", "از", "date"), Col("to", "تا", "date"), Col("price", "قیمت (ریال)", "money"),
                                  Col("notes", "توضیحات")], "سابقه قیمت", ("history", "یک کار را انتخاب کنید", ""), search=False)
        hist.lay.addWidget(self.history)
        lay.addWidget(hist, 2)
        self.refresh()

    def refresh(self):
        self.table.set_rows([{**r, "_color": None if r["price"] is not None else "muted"} for r in ps.price_list(self.on.date())])

    def show_history(self, row):
        if row:
            self.history.set_rows(ps.price_history(row["id"]))

    def change(self, row):
        if PriceDialog(self, row["id"] if row else None).exec():
            self.refresh()
            self.show_history(row)
            toast(self, "قیمت ثبت شد ✓")
