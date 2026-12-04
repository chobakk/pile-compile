"""تولید پیمانکاری (سبد بافی خوشرو / بتن ریزی دورقی) و تولید پرسنل؛ شکل جدول‌ها مثل فایل‌های اکسل شرکت."""
from datetime import date, timedelta

from PySide6.QtWidgets import (QDialog, QDialogButtonBox, QDoubleSpinBox, QFormLayout, QGridLayout, QGroupBox,
                               QHBoxLayout, QLabel, QPlainTextEdit, QSpinBox, QTabWidget, QVBoxLayout, QWidget)

from app.services import employee_service as es
from app.services import production_service as ps
from app.ui import theme
from app.ui.widgets import (Card, Col, DataTable, JalaliDateEdit, MonthPicker, button, combo, error, set_combo, toast)
from app.utils.jalali import en_digits, jalali_month_range

GROUP_TITLES = {"basket": "سبدبافی (عدد)", "concrete": "بتن‌ریزی (عدد شمع)", "concrete_op": "عملیات",
                "consumption": "مصرف مصالح", "rebar_cut": "برش میلگرد (بندل)", "stirrup": "خاموت", "box_weld": "فول جوش باکس",
                "box_assembly": "مونتاژ باکس"}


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
    def __init__(self, parent, report_id=None, contractor_id=None, day=None):
        super().__init__(parent)
        self.report_id = report_id
        rep = ps.get_report(report_id) if report_id else {"lines": {}, "contractor_id": contractor_id, "date": day}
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


def _short(w) -> str:
    """Column title like the Excel sheets: «پارت1 12», «میلگرد ۸», «نوک»."""
    parts = w.code.split("_")
    if w.group in ("basket", "concrete"):
        return f"پارت{parts[1][1]} {parts[2]}"
    return {"tip": "نوک", "mid": "میانی", "hammer": "چکش‌خور"}.get(parts[-1]) or         w.title.replace("برش ", "").replace("مونتاژ باکس ", "").replace("فول جوش باکس ", "")


def _parse_num(text: str) -> float | int:
    """A typed cell: Persian or English digits, thousands separators allowed; empty = 0."""
    text = en_digits(text.strip()).replace(",", "").replace("٬", "")
    try:
        val = float(text) if text else 0
    except ValueError:
        raise ValueError("فقط عدد وارد کنید") from None
    if val < 0:
        raise ValueError("مقدار منفی مجاز نیست")
    return int(val) if val == int(val) else val


def _sheet_cols(items, edit=False):
    """Counts only: money is shown in «کارکرد و حقوق»."""
    return [Col(f"q_{w.code}", _short(w), "num", True, edit=edit) for w in items]


class ProductionPage(QWidget):
    title, subtitle = "تولید پیمانکاری", "روی هر خانه کلیک کنید و عدد را بنویسید؛ خودکار ذخیره می‌شود · مبلغ در «کارکرد و حقوق»"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        bar = _month_bar(self)
        add, edit = button("گزارش جدید", "plus", "Primary"), button("ویرایش", "pencil")
        add.clicked.connect(lambda: self.open(None))
        edit.clicked.connect(lambda: self.open(self._table().current()) if self._table().current()
                             else error(self, "یک روز را انتخاب کنید"))
        bar.addWidget(edit)
        bar.addWidget(add)
        lay.addLayout(bar)
        self.tabs = QTabWidget()
        self.tables, self.item_ids, self.cids = {}, {}, {}
        for kind, title, icon_name in (("basket", "سبد بافی – خوشرو", "basket"), ("concrete", "بتن ریزی – دورقی", "pillar")):
            items, _ = ps.contractor_sheet(date.today(), date.today(), kind)
            self.item_ids.update({w.code: w.id for w in items})
            self.cids[kind] = next((c.id for c in es.contractors() if ps.contractor_kind(c) == kind), None)
            cols = [Col("date", "تاریخ", "date"), Col("headcount", "تعداد نفر", "num", True, edit=True)]
            if kind == "basket":
                cols.append(Col("transport", "تعداد سرویس", "num", True, edit=True))
            main = [w for w in items if w.group in ("basket", "concrete")]
            cols += _sheet_cols(main, edit=True)
            cols += [Col(f"q_{w.code}", w.title, "num", True, edit=True) for w in items if w.group == "concrete_op"]
            cols.append(Col("notes", "توضیحات", edit=True))
            tbl = DataTable(cols, title.split(" –")[0], ("clipboard-text-off", "گزارشی در این ماه نیست",
                                                       "«گزارش جدید» بزنید یا از اکسل وارد کنید"))
            tbl.activated.connect(self.open)
            tbl.editable(lambda row, key, text, kind=kind: self.save_cell(kind, row, key, text))
            self.tables[kind] = tbl
            self.tabs.addTab(tbl, theme.icon(icon_name), title)
        card = Card()
        card.lay.addWidget(self.tabs)
        lay.addWidget(card, 1)
        self.refresh()

    def _table(self):
        return self.tabs.currentWidget()

    def refresh(self):
        start, end = jalali_month_range(*self.month.value())
        for kind, tbl in self.tables.items():
            have = {r["date"]: r for r in ps.contractor_sheet(start, end, kind)[1]}
            # every day of the month gets a row, so a new day is entered by just typing into it
            tbl.set_rows([have.get(start + timedelta(i)) or {"id": None, "date": start + timedelta(i),
                                                             "contractor_id": self.cids[kind]}
                          for i in range((end - start).days + 1)])

    def save_cell(self, kind, row, key, text) -> dict:
        """One typed cell → the day's report (created on first entry). Returns the fields to show on the row."""
        if not self.cids[kind]:
            raise ValueError("پیمانکار این بخش تعریف نشده")
        rep = ps.get_report(row["id"]) if row.get("id") else {"date": row["date"], "contractor_id": self.cids[kind],
                                                               "lines": {}}
        val = (text.strip() or None) if key == "notes" else _parse_num(text)
        if not val and not row.get("id"):
            return {}  # clearing a cell of a day with no report: nothing to save
        out = {key: val or None}
        if key.startswith("q_"):
            rep["lines"][self.item_ids[key[2:]]] = val
        else:
            rep[key] = val
        if key == "headcount" and kind == "basket":  # services follow headcount (⌈نفر ÷ ۵⌉), still editable
            rep["transport"] = out["transport"] = ps.services_for(val) or None
        out["id"] = ps.save_report(rep, row.get("id"))
        return out

    def open(self, row):
        kind = "basket" if self.tabs.currentIndex() == 0 else "concrete"
        cid = row["contractor_id"] if row else self.cids[kind]
        if ReportDialog(self, row["id"] if row else None, cid, row["date"] if row else None).exec():
            self.refresh()
            toast(self, "گزارش ذخیره شد ✓")


class PieceworkDialog(QDialog):
    def __init__(self, parent, emp_id=None, work_date=None):
        super().__init__(parent)
        self.setWindowTitle("تولید پرسنل")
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
    title, subtitle = "تولید پرسنل", "«ردیف جدید» بزنید، نفر و تاریخ را انتخاب کنید و عددها را در خانه‌ها بنویسید؛ خودکار ذخیره می‌شود"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        bar = _month_bar(self)
        form = button("فرم کامل", "form-select")
        form.clicked.connect(lambda: self.open(self.tabs.currentWidget().current()))
        add = button("ردیف جدید", "plus", "Primary")
        add.clicked.connect(self.new_row)
        bar.addWidget(form)
        bar.addWidget(add)
        lay.addLayout(bar)
        self.tabs = QTabWidget()
        self.tables, self.item_ids = {}, {}
        sheets = ps.personnel_sheets(date.today(), date.today())
        icons = {"برش": "content-cut", "خاموت": "vector-square", "فول جوش": "fire", "مونتاژ": "puzzle", "کل": "sigma"}
        for title, sh in sheets.items():
            if title == "کل":
                cols = [Col("national_id", "کد ملی", "nid"), Col("name", "نام و نام خانوادگی", width=190)]
                cols += [Col(f"q_{g}", t, "num", True) for t, g in ps.PERSON_SHEETS]
            else:
                cols = [Col("name", "نام و نام خانوادگی", width=190), Col("national_id", "کد ملی", "nid"),
                        Col("date", "تاریخ", "date")] + _sheet_cols(sh["items"], edit=True) + [Col("notes", "توضیحات", edit=True)]
                self.item_ids.update({w.code: w.id for w in sh["items"]})
            tbl = DataTable(cols, f"{title}", ("hammer-wrench", "تولیدی در این ماه ثبت نشده", "«ردیف جدید» بزنید"))
            tbl.activated.connect(self.open)
            if title != "کل":
                tbl.editable(self.save_cell)
            self.tables[title] = tbl
            self.tabs.addTab(tbl, theme.icon(icons.get(title, "table")), title)
        card = Card()
        card.lay.addWidget(self.tabs)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        sheets = ps.personnel_sheets(*jalali_month_range(*self.month.value()))
        for title, tbl in self.tables.items():
            tbl.set_rows(sheets[title]["rows"])

    def new_row(self):
        """Pick person and date, then an empty row appears on top of this tab ready for typing numbers."""
        tbl = self.tabs.currentWidget()
        if self.tabs.tabText(self.tabs.currentIndex()) == "کل":
            return error(self, "یکی از برگه‌های برش، خاموت، فول جوش یا مونتاژ را انتخاب کنید")
        dlg = QDialog(self)
        dlg.setWindowTitle("ردیف جدید")
        f = QFormLayout(dlg)
        day = JalaliDateEdit(getattr(self, "_last_day", None) or date.today())
        emp = combo([(f"{e.full_name} – {e.national_id}", e.id) for e in es.list_employees() if e.active])
        emp.setEditable(True)
        emp.setCurrentIndex(-1)
        f.addRow("تاریخ", day)
        f.addRow("پرسنل", emp)
        f.addRow(_buttons(dlg, dlg.accept))
        if not dlg.exec():
            return
        try:
            d = day.date()
        except ValueError as e:
            return error(self, e)
        if not emp.currentData():
            return error(self, "پرسنل را انتخاب کنید")
        self._last_day = d
        rows = tbl.model.rows
        i = next((i for i, r in enumerate(rows) if r.get("employee_id") == emp.currentData() and r.get("date") == d), None)
        if i is None:
            e = next(x for x in es.list_employees() if x.id == emp.currentData())
            rows = [{"name": e.full_name, "national_id": e.national_id, "date": d, "employee_id": e.id,
                     "_avatar": e.full_name, "notes": None}] + rows
            tbl.set_rows(rows)
            i = 0
        first = next(c for c, col in enumerate(tbl.cols) if col.edit)
        tbl.view.setCurrentIndex(tbl.proxy.mapFromSource(tbl.model.index(i, first)))
        tbl.view.setFocus()

    def save_cell(self, row, key, text) -> dict:
        """One typed cell → that person's piecework for that day."""
        if key == "notes":
            q = {self.item_ids[k[2:]]: v for k, v in row.items() if k.startswith("q_") and v}
            if not q:
                raise ValueError("اول عدد کار را وارد کنید، بعد توضیحات")
            ps.save_piecework(row["date"], row["employee_id"], q, text.strip() or None)
            return {"notes": text.strip() or None}
        val = _parse_num(text)
        ps.save_piecework(row["date"], row["employee_id"], {self.item_ids[key[2:]]: val}, row.get("notes"))
        return {key: val or None}

    def open(self, row):
        eid = row.get("employee_id") if row else None
        if PieceworkDialog(self, eid, row.get("date") if row and row.get("date") else date.today()).exec():
            self.refresh()
            toast(self, "ذخیره شد ✓")
