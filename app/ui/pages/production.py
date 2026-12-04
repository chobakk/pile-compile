"""گزارش روزانه پیمانکاران (فرم سبدبافی خوشرو / بتن‌ریزی دورقی) و کارکرد کنتراتی پرسنل."""
from datetime import date

from PySide6.QtWidgets import (QDialog, QDialogButtonBox, QDoubleSpinBox, QFormLayout, QGridLayout, QGroupBox,
                               QHBoxLayout, QLabel, QPlainTextEdit, QSpinBox, QVBoxLayout, QWidget)

from app.services import employee_service as es
from app.services import production_service as ps
from app.ui.widgets import (Card, Col, DataTable, JalaliDateEdit, MonthPicker, button, combo, error, set_combo, toast)
from app.utils.jalali import jalali_month_range

GROUP_TITLES = {"basket": "سبدبافی (عدد)", "concrete": "بتن‌ریزی (عدد شمع)", "concrete_op": "عملیات",
                "consumption": "مصرف مصالح", "cut": "برش آرماتور", "stirrup": "خاموت", "weld": "جوش", "assembly": "مونتاژ"}


def _spin():
    s = QDoubleSpinBox()
    s.setRange(0, 1_000_000)
    s.setDecimals(1)
    s.setMinimumWidth(110)
    return s


def _buttons(dlg, save):
    bb = QDialogButtonBox(QDialogButtonBox.Save | QDialogButtonBox.Cancel)
    bb.button(QDialogButtonBox.Save).setText("ذخیره")
    bb.button(QDialogButtonBox.Save).setObjectName("Primary")
    bb.button(QDialogButtonBox.Cancel).setText("انصراف")
    bb.accepted.connect(save)
    bb.rejected.connect(dlg.reject)
    return bb


def _item_boxes(items, values: dict) -> tuple[QHBoxLayout, dict]:
    """One group box per work-item group, a spin box per item."""
    row, spins, groups = QHBoxLayout(), {}, {}
    for w in items:
        if w.group not in groups:
            g = QGroupBox(GROUP_TITLES.get(w.group, w.group))
            groups[w.group] = QFormLayout(g)
            row.addWidget(g)
        sp = _spin()
        sp.setDecimals(0 if (w.unit or "عدد") == "عدد" else 1)
        sp.setValue(values.get(w.id, 0) or 0)
        if w.unit:
            sp.setSuffix(f" {w.unit}")
        spins[w.id] = sp
        groups[w.group].addRow(w.title, sp)
    return row, spins


class ReportDialog(QDialog):
    def __init__(self, parent, report_id=None, contractor_id=None):
        super().__init__(parent)
        self.report_id = report_id
        rep = ps.get_report(report_id) if report_id else {"lines": {}, "contractor_id": contractor_id}
        self.setWindowTitle("گزارش روزانه پیمانکار")
        self.setMinimumWidth(900)
        lay = QVBoxLayout(self)
        top = QHBoxLayout()
        self.date = JalaliDateEdit(rep.get("date"))
        self.cs = [c for c in es.contractors() if ps.contractor_kind(c)]
        self.contractor = combo([(f"{c.name} – {c.workshop_label}", c.id) for c in self.cs])
        set_combo(self.contractor, rep.get("contractor_id"))
        self.contractor.setEnabled(not report_id)
        self.heads, self.trans = QSpinBox(), QSpinBox()
        for sp, k in ((self.heads, "headcount"), (self.trans, "transport")):
            sp.setRange(0, 999)
            sp.setValue(rep.get(k) or 0)
        # services follow headcount (⌈نفر ÷ ۵⌉); still editable for an odd day
        self.heads.valueChanged.connect(lambda n: self.trans.setValue(ps.services_for(n)) if self.trans.isEnabled() else None)
        for w in (QLabel("تاریخ"), self.date, QLabel("پیمانکار"), self.contractor, QLabel("تعداد نفرات"), self.heads,
                  QLabel("سرویس ایاب‌وذهاب"), self.trans):
            top.addWidget(w)
        top.addStretch()
        lay.addLayout(top)
        self.box = QVBoxLayout()
        lay.addLayout(self.box)
        self.values = rep["lines"]
        self.contractor.currentIndexChanged.connect(self._items)
        f = QFormLayout()
        self.problems = QPlainTextEdit(rep.get("problems") or "")
        self.notes = QPlainTextEdit(rep.get("notes") or "")
        for w in (self.problems, self.notes):
            w.setMaximumHeight(56)
        f.addRow("مشکلات", self.problems)
        f.addRow("توضیحات", self.notes)
        lay.addLayout(f)
        lay.addWidget(_buttons(self, self.save))
        self._items()

    def _items(self):
        while self.box.count():
            it = self.box.takeAt(0)
            if it.layout():
                while it.layout().count():
                    w = it.layout().takeAt(0).widget()
                    if w:
                        w.deleteLater()
        c = next((c for c in self.cs if c.id == self.contractor.currentData()), None)
        kind = ps.contractor_kind(c) if c else None
        self.trans.setEnabled(kind == "basket")
        row, self.spins = _item_boxes(ps.work_items(ps.DAILY_GROUPS.get(kind, []), per_person=False), self.values)
        self.box.addLayout(row)

    def save(self):
        try:
            ps.save_report({"date": self.date.date(), "contractor_id": self.contractor.currentData(),
                            "headcount": self.heads.value(), "transport": self.trans.value() if self.trans.isEnabled() else None,
                            "lines": {i: s.value() for i, s in self.spins.items()},
                            "problems": self.problems.toPlainText().strip() or None,
                            "notes": self.notes.toPlainText().strip() or None}, self.report_id)
        except ValueError as e:
            return error(self, e)
        self.accept()


def _month_bar(page, extra=()):
    bar = QHBoxLayout()
    page.month = MonthPicker()
    if ps.latest_month():
        page.month.set_value(*ps.latest_month())
    page.month.changed.connect(page.refresh)
    bar.addWidget(QLabel("ماه:"))
    bar.addWidget(page.month)
    for w in extra:
        bar.addWidget(w)
    bar.addStretch()
    return bar


class ProductionPage(QWidget):
    title, subtitle = "تولید روزانه پیمانکاران", "سبدبافی (خوشرو) و بتن‌ریزی (دورقی)؛ سبد، شمع و عملیات جدا شمرده می‌شوند"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        self.contractor = combo([(c.name, c.id) for c in es.contractors() if ps.contractor_kind(c)], "همه")
        self.contractor.currentIndexChanged.connect(self.refresh)
        bar = _month_bar(self, (QLabel("پیمانکار:"), self.contractor))
        add, edit = button("گزارش جدید", "plus", "Primary"), button("ویرایش", "pencil")
        add.clicked.connect(lambda: self.open(None))
        edit.clicked.connect(lambda: self.open(self.table.current()) if self.table.current()
                             else error(self, "یک گزارش را انتخاب کنید"))
        bar.addWidget(edit)
        bar.addWidget(add)
        lay.addLayout(bar)
        self.items = ps.work_items(["basket", "concrete", "concrete_op", "consumption"], per_person=False)
        cols = [Col("date", "تاریخ", "date"), Col("contractor", "پیمانکار"), Col("headcount", "نفرات", "num", True),
                Col("transport", "سرویس", "num", True), Col("service_cost", "هزینه سرویس", "money", True)]
        cols += [Col(w.code, w.title.replace("بتن‌ریزی ", "بتن ").replace("پارت ", "P"), "num", True) for w in self.items]
        cols.append(Col("notes", "توضیحات"))
        card = Card()
        self.table = DataTable(cols, "گزارش روزانه پیمانکاران",
                               ("clipboard-text-off", "گزارشی در این ماه نیست", "«گزارش جدید» بزنید یا از اکسل وارد کنید"))
        self.table.activated.connect(self.open)
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        start, end = jalali_month_range(*self.month.value())
        rows = ps.list_reports(start, end, self.contractor.currentData())
        price = ps.service_price()
        self.table.set_rows([{**r, **r["lines"], "service_cost": (r["transport"] or 0) * price or None} for r in rows])

    def open(self, row):
        if ReportDialog(self, row["id"] if row else None, self.contractor.currentData()).exec():
            self.refresh()
            toast(self, "گزارش ذخیره شد ✓")


class PieceworkDialog(QDialog):
    def __init__(self, parent, emp_id=None, work_date=None):
        super().__init__(parent)
        self.setWindowTitle("کارکرد کنتراتی پرسنل")
        lay = QVBoxLayout(self)
        top = QHBoxLayout()
        self.date = JalaliDateEdit(work_date)
        self.emp = combo([(f"{e.full_name} – {e.national_id}", e.id) for e in es.list_employees()])
        self.emp.setEditable(True)
        set_combo(self.emp, emp_id)
        for w in (QLabel("تاریخ"), self.date, QLabel("پرسنل"), self.emp):
            top.addWidget(w)
        top.addStretch()
        lay.addLayout(top)
        self.items = ps.work_items(per_person=True)
        self.host = QVBoxLayout()
        lay.addLayout(self.host)
        self.notes = QPlainTextEdit()
        self.notes.setMaximumHeight(50)
        self.notes.setPlaceholderText("توضیحات")
        lay.addWidget(self.notes)
        lay.addWidget(_buttons(self, self.save))
        self.date.changed.connect(self._load)
        self.emp.currentIndexChanged.connect(self._load)
        self._load()

    def _load(self):
        while self.host.count():
            it = self.host.takeAt(0)
            while it.layout() and it.layout().count():
                w = it.layout().takeAt(0).widget()
                if w:
                    w.deleteLater()
        values = {}
        try:
            d = self.date.date()
        except ValueError:
            d = None
        if d and self.emp.currentData():
            names = {w.title: w.id for w in self.items}
            values = {names[r["item"]]: r["quantity"] for r in ps.list_piecework(d, d, self.emp.currentData())
                      if r["item"] in names}
        row, self.spins = _item_boxes(self.items, values)
        self.host.addLayout(row)

    def save(self):
        try:
            ps.save_piecework(self.date.date(), self.emp.currentData(), {i: s.value() for i, s in self.spins.items()},
                              self.notes.toPlainText().strip() or None)
        except ValueError as e:
            return error(self, e)
        self.accept()


class PieceworkPage(QWidget):
    title, subtitle = "کارکرد کنتراتی پرسنل", "برش آرماتور، خاموت، جوش و مونتاژ؛ به ازای هر نفر و هر روز"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        bar = _month_bar(self)
        add = button("ثبت / ویرایش کارکرد", "plus", "Primary")
        add.clicked.connect(lambda: self.open(self.table.current()))
        bar.addWidget(add)
        lay.addLayout(bar)
        card = Card()
        self.table = DataTable([Col("date", "تاریخ", "date"), Col("national_id", "کد ملی", "nid"), Col("employee", "پرسنل"),
                                Col("item", "کار"), Col("quantity", "مقدار", "num", True), Col("notes", "توضیحات")],
                               "کارکرد کنتراتی پرسنل", ("hammer-wrench", "کارکردی در این ماه ثبت نشده", ""))
        self.table.activated.connect(self.open)
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        self.table.set_rows([{**r, "_avatar": r["employee"], "_avatar_col": "employee"}
                             for r in ps.list_piecework(*jalali_month_range(*self.month.value()))])

    def open(self, row):
        if PieceworkDialog(self, row["employee_id"] if row else None, row["date"] if row else date.today()).exec():
            self.refresh()
            toast(self, "ذخیره شد ✓")
