"""پرسنل و پیمانکاران. کد ملی کلید هر پرسنل است."""
from PySide6.QtWidgets import (QCheckBox, QDialog, QDialogButtonBox, QFormLayout, QGridLayout, QHBoxLayout, QInputDialog,
                               QLabel, QLineEdit, QPlainTextEdit, QSpinBox, QVBoxLayout, QWidget)

from app.services import employee_service as es
from app.ui.widgets import Card, Col, DataTable, JalaliDateEdit, button, combo, error, set_combo, toast

TEXT_FIELDS = [("national_id", "کد ملی *"), ("first_name", "نام *"), ("last_name", "نام خانوادگی *"),
               ("father_name", "نام پدر"), ("personnel_no", "شماره پرسنلی"), ("job_title", "سمت"),
               ("mobile", "موبایل"), ("gender", "جنسیت"), ("birth_place", "محل تولد"), ("education", "تحصیلات"),
               ("field_of_study", "رشته"), ("marital_status", "وضعیت تأهل"), ("card_no", "شماره کارت"),
               ("iban", "شبا"), ("insurance_no", "شماره بیمه"), ("postal_code", "کد پستی")]
DATE_FIELDS = [("birth_date", "تاریخ تولد"), ("hire_date", "تاریخ استخدام"), ("termination_date", "تاریخ ترک کار")]


class EmployeeDialog(QDialog):
    def __init__(self, parent, emp=None):
        super().__init__(parent)
        self.emp = emp
        self.setWindowTitle("ویرایش پرسنل" if emp else "پرسنل جدید")
        self.setMinimumWidth(760)
        lay = QVBoxLayout(self)
        grid = QGridLayout()
        grid.setHorizontalSpacing(14)
        self.w = {}
        for i, (k, t) in enumerate(TEXT_FIELDS):
            e = QLineEdit(str(getattr(emp, k, "") or "") if emp else "")
            self.w[k] = e
            grid.addWidget(QLabel(t), i // 2, (i % 2) * 2)
            grid.addWidget(e, i // 2, (i % 2) * 2 + 1)
        r = len(TEXT_FIELDS) // 2
        for i, (k, t) in enumerate(DATE_FIELDS):
            d = JalaliDateEdit(getattr(emp, k, None) if emp else None, optional=True)
            self.w[k] = d
            grid.addWidget(QLabel(t), r + i // 2, (i % 2) * 2)
            grid.addWidget(d, r + i // 2, (i % 2) * 2 + 1)
        r += 2
        self.contractor = combo([(f"{c.name} ({c.workshop_label})" if c.workshop_label and c.workshop_label != c.name
                                  else c.name, c.id) for c in es.contractor_choices_for_employee()], "—")
        set_combo(self.contractor, emp.contractor_id if emp else None)
        self.children = QSpinBox()
        self.children.setRange(0, 20)
        self.children.setValue((emp.children or 0) if emp else 0)
        grid.addWidget(QLabel("پیمانکار / کارگاه"), r, 0)
        grid.addWidget(self.contractor, r, 1)
        grid.addWidget(QLabel("تعداد فرزند"), r, 2)
        grid.addWidget(self.children, r, 3)
        lay.addLayout(grid)
        self.address = QPlainTextEdit((emp.address or "") if emp else "")
        self.address.setMaximumHeight(60)
        self.notes = QPlainTextEdit((emp.notes or "") if emp else "")
        self.notes.setMaximumHeight(60)
        f = QFormLayout()
        f.addRow("آدرس", self.address)
        f.addRow("توضیحات", self.notes)
        lay.addLayout(f)
        bb = QDialogButtonBox(QDialogButtonBox.Save | QDialogButtonBox.Cancel)
        bb.button(QDialogButtonBox.Save).setText("ذخیره")
        bb.button(QDialogButtonBox.Save).setObjectName("Primary")
        bb.button(QDialogButtonBox.Cancel).setText("انصراف")
        bb.accepted.connect(self.save)
        bb.rejected.connect(self.reject)
        lay.addWidget(bb)

    def save(self):
        try:
            data = {k: (w.text().strip() or None) for k, w in self.w.items() if isinstance(w, QLineEdit)
                    and not isinstance(w, JalaliDateEdit)}
            for k, _ in DATE_FIELDS:
                data[k] = self.w[k].date()
            data.update(contractor_id=self.contractor.currentData(), children=self.children.value() or None,
                        address=self.address.toPlainText().strip() or None, notes=self.notes.toPlainText().strip() or None)
            es.save_employee(data, self.emp.id if self.emp else None)
        except ValueError as e:
            return error(self, e)
        self.accept()


class EmployeesPage(QWidget):
    title, subtitle = "پرسنل", "بانک اطلاعات پرسنل؛ کد ملی کلید هر نفر است"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        bar = QHBoxLayout()
        self.contractor = combo([(c.name, c.id) for c in es.contractors(False)], "همه پیمانکاران")
        self.status = combo([("فعال", True), ("غیرفعال / تسویه", False)], "همه")
        set_combo(self.status, True)
        for w in (self.contractor, self.status):
            w.currentIndexChanged.connect(self.refresh)
        add, edit = button("پرسنل جدید", "plus", "Primary"), button("ویرایش", "pencil")
        self.toggle = button("غیرفعال‌سازی", "account-off", "Danger")
        add.clicked.connect(lambda: self.open(None))
        edit.clicked.connect(lambda: self.open(self.table.current()) if self.table.current()
                             else error(self, "یک نفر را انتخاب کنید"))
        self.toggle.clicked.connect(self.toggle_active)
        for w in (QLabel("پیمانکار:"), self.contractor, QLabel("وضعیت:"), self.status):
            bar.addWidget(w)
        bar.addStretch()
        for w in (self.toggle, edit, add):
            bar.addWidget(w)
        lay.addLayout(bar)
        card = Card()
        self.table = DataTable([Col("national_id", "کد ملی", "nid", width=120), Col("name", "نام و نام خانوادگی", width=190),
                                Col("father", "نام پدر"), Col("personnel_no", "ش. پرسنلی", "nid"),
                                Col("job", "سمت"), Col("contractor", "کارگاه"), Col("mobile", "موبایل", "nid"),
                                Col("hire", "استخدام", "date"), Col("active", "فعال", "bool")],
                               "پرسنل", ("account-search", "پرسنلی پیدا نشد",
                                         "از «ورود اطلاعات از اکسل» بانک اطلاعات پرسنل را وارد کنید یا «پرسنل جدید» بزنید"))
        self.table.activated.connect(self.open)
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        self._emps = {e.id: e for e in es.list_employees("", self.contractor.currentData(), self.status.currentData())}
        self.table.set_rows([{"id": e.id, "national_id": e.national_id, "name": e.full_name, "father": e.father_name,
                              "personnel_no": e.personnel_no, "job": e.job_title,
                              "contractor": e.contractor.name if e.contractor else "", "mobile": e.mobile,
                              "hire": e.hire_date, "active": e.active, "_color": None if e.active else "muted",
                              "_avatar": e.full_name}
                             for e in self._emps.values()])

    def open(self, row):
        if EmployeeDialog(self, self._emps.get(row["id"]) if row else None).exec():
            self.refresh()
            toast(self, "ذخیره شد ✓")

    def toggle_active(self):
        row = self.table.current()
        if not row:
            return error(self, "یک نفر را انتخاب کنید")
        if row["active"]:
            reason, ok = QInputDialog.getText(self, "غیرفعال‌سازی", f"دلیل غیرفعال‌سازی «{row['name']}» (اختیاری):")
            if not ok:
                return
            es.set_active(row["id"], False, reason or None)
        else:
            es.set_active(row["id"], True)
        self.refresh()


class ContractorDialog(QDialog):
    def __init__(self, parent, c=None):
        super().__init__(parent)
        self.c = c
        self.setWindowTitle("پیمانکار")
        f = QFormLayout(self)
        self.name = QLineEdit(c.name if c else "")
        self.label = QLineEdit((c.workshop_label or "") if c else "")
        self.label.setToolTip("همان مقدار ستون «کارگاه» در بانک اطلاعات پرسنل؛ مثلاً «سبد باف»")
        self.role = QLineEdit((c.role or "") if c else "")
        self.notes = QPlainTextEdit((c.notes or "") if c else "")
        self.active = QCheckBox("فعال")
        self.active.setChecked(c.active if c else True)
        for t, w in [("نام *", self.name), ("عنوان کارگاه", self.label), ("نقش / کار", self.role),
                     ("توضیحات", self.notes), ("", self.active)]:
            f.addRow(t, w)
        bb = QDialogButtonBox(QDialogButtonBox.Save | QDialogButtonBox.Cancel)
        bb.button(QDialogButtonBox.Save).setText("ذخیره")
        bb.button(QDialogButtonBox.Cancel).setText("انصراف")
        bb.accepted.connect(self.save)
        bb.rejected.connect(self.reject)
        f.addRow(bb)

    def save(self):
        try:
            es.save_contractor({"name": self.name.text(), "workshop_label": self.label.text(), "role": self.role.text() or None,
                                "notes": self.notes.toPlainText() or None, "active": self.active.isChecked()},
                               self.c.id if self.c else None)
        except ValueError as e:
            return error(self, e)
        self.accept()


class ContractorsPage(QWidget):
    title, subtitle = "پیمانکاران", "محمودیان، خوشرو (سبدباف)، دورقی (بتن‌ریز) و …"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        bar = QHBoxLayout()
        bar.addStretch()
        add, edit = button("پیمانکار جدید", "plus", "Primary"), button("ویرایش", "pencil")
        add.clicked.connect(lambda: self.open(None))
        edit.clicked.connect(lambda: self.open(self.table.current()))
        bar.addWidget(edit)
        bar.addWidget(add)
        lay.addLayout(bar)
        card = Card()
        self.table = DataTable([Col("name", "نام"), Col("label", "عنوان کارگاه"), Col("role", "نقش"),
                                Col("people", "پرسنل فعال", "num"), Col("active", "فعال", "bool"), Col("notes", "توضیحات")],
                               "پیمانکاران")
        self.table.activated.connect(self.open)
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        self._cs = {c.id: c for c in es.contractors(False)}
        people = {}
        for e in es.list_employees():
            people[e.contractor_id] = people.get(e.contractor_id, 0) + 1
        self.table.set_rows([{"id": c.id, "name": c.name, "label": c.workshop_label, "role": c.role,
                              "people": people.get(c.id, 0), "active": c.active, "notes": c.notes}
                             for c in self._cs.values()])

    def open(self, row):
        if ContractorDialog(self, self._cs.get(row["id"]) if row else None).exec():
            self.refresh()
            toast(self, "ذخیره شد ✓")
