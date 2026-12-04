"""حضور و غیاب ماهانه (جدول روزها، مثل فایل اکسل) و تاریخچه کارکرد و حقوق."""
import jdatetime
from PySide6.QtCore import Qt
from PySide6.QtGui import QColor, QIcon
from PySide6.QtWidgets import (QDialog, QDialogButtonBox, QFormLayout, QHBoxLayout, QHeaderView, QLabel, QLineEdit,
                               QDoubleSpinBox, QTableWidget, QTableWidgetItem, QVBoxLayout, QWidget)

from app.services import employee_service as es
from app.services import production_service as ps
from app.ui import theme
from app.ui.pages.production import _month_bar
from app.ui.widgets import (Card, Col, DataTable, JalaliDateEdit, KpiCard, button, combo, error, set_combo, toast)
from app.utils.jalali import jalali_month_range
from app.utils.jalali import MONTHS, WEEKDAYS, fa

CYCLE = [None, "present", "absent", "leave", "mission"]
MARK = {"present": ("۱", "good"), "absent": ("۰", "bad"), "leave": ("م", "warn"), "mission": ("ع", "info")}


class AttendancePage(QWidget):
    title, subtitle = "حضور و غیاب", "روی هر خانه کلیک کنید: حاضر ← غایب ← مرخصی ← مأموریت ← خالی"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        self.contractor = combo([(c.name, c.id) for c in es.contractors()], "همه")
        self.contractor.currentIndexChanged.connect(self.refresh)
        bar = _month_bar(self, (QLabel("پیمانکار:"), self.contractor))
        legend = QLabel("   ".join(f"<span style='color:{theme.colors()[c]}'>■</span> {t}" for t, c in
                                   [("حاضر", "good"), ("غایب", "bad"), ("مرخصی", "warn"), ("مأموریت", "info")]))
        bar.addWidget(legend)
        for text, ic, fn in (("PDF", "file-pdf-box", self.export_pdf), ("خروجی اکسل", "microsoft-excel", self.export_xlsx)):
            b = button(text, ic)
            b.clicked.connect(fn)
            bar.addWidget(b)
        lay.addLayout(bar)
        card = Card()
        self.grid = QTableWidget()
        self.grid.setEditTriggers(QTableWidget.NoEditTriggers)
        self.grid.verticalHeader().setVisible(False)
        self.grid.cellClicked.connect(self.toggle)
        card.lay.addWidget(self.grid)
        self.summary = QLabel()
        self.summary.setObjectName("Muted")
        card.lay.addWidget(self.summary)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        y, m = self.month.value()
        self.days, self.rows = ps.attendance_month(y, m, self.contractor.currentData())
        g = self.grid
        g.clear()
        g.setRowCount(len(self.rows))
        g.setColumnCount(len(self.days) + 3)
        heads = ["پرسنل", "کد ملی"] + [f"{fa(i + 1)}\n{WEEKDAYS[jdatetime.date.fromgregorian(date=d).weekday()][0]}"
                                       for i, d in enumerate(self.days)] + ["جمع حضور"]
        g.setHorizontalHeaderLabels(heads)
        for r, row in enumerate(self.rows):
            g.setItem(r, 0, QTableWidgetItem(QIcon(theme.avatar(row["name"], 12)), row["name"]))
            g.setItem(r, 1, QTableWidgetItem(fa(row["national_id"])))
            for c, d in enumerate(self.days):
                g.setItem(r, c + 2, self._cell(row["marks"].get(d), d))
            self._total(r)
        hh = g.horizontalHeader()
        hh.setSectionResizeMode(QHeaderView.Fixed)
        for c in range(2, len(self.days) + 2):
            g.setColumnWidth(c, 34)
        g.setColumnWidth(0, 170)
        g.setColumnWidth(1, 110)
        g.setColumnWidth(len(self.days) + 2, 80)
        present = sum(1 for row in self.rows for v in row["marks"].values() if v == "present")
        self.summary.setText(fa(f"{len(self.rows)} نفر   ·   {present} نفر-روز حضور در این ماه"))

    def _export_path(self, ext):
        from pathlib import Path
        from PySide6.QtWidgets import QFileDialog
        from app.core import config
        y, m = self.month.value()
        who = self.contractor.currentText() if self.contractor.currentData() else "همه"
        self._export_title = f"آمار روزانه کلی {who} {MONTHS[m - 1]} {y}"  # month name lets the importer read it back
        path, _ = QFileDialog.getSaveFileName(self, "ذخیره", str(config.exports_dir() / f"{self._export_title}.{ext}"),
                                              f"{ext.upper()} (*.{ext})")
        return Path(path) if path else None

    def export_xlsx(self):
        from app.utils.excel import export_attendance_grid
        if path := self._export_path("xlsx"):
            try:
                export_attendance_grid(path, self._export_title, self.days, self.rows)
                toast(self, "فایل اکسل ذخیره شد ✓")
            except OSError as e:
                error(self, f"ذخیره نشد (فایل باز است؟):\n{e}")

    def export_pdf(self):
        from app.ui.widgets import write_pdf
        if path := self._export_path("pdf"):
            marks = {"present": "۱", "absent": "۰", "leave": "م", "mission": "ع"}
            rows = [[fa(i), r["name"], fa(r["national_id"]), *[marks.get(r["marks"].get(d), "") for d in self.days],
                     fa(sum(1 for v in r["marks"].values() if v == "present"))] for i, r in enumerate(self.rows, 1)]
            try:
                write_pdf(path, self._export_title, ["ردیف", "نام", "کد ملی", *[fa(i + 1) for i in range(len(self.days))],
                                                     "جمع"], rows)
                toast(self, "فایل PDF ذخیره شد ✓")
            except OSError as e:
                error(self, f"ذخیره نشد (فایل باز است؟):\n{e}")

    def _cell(self, status, d):
        text, color = MARK.get(status, ("", None))
        it = QTableWidgetItem(text)
        it.setTextAlignment(Qt.AlignCenter)
        if color:
            c = QColor(theme.colors()[color])
            it.setForeground(c)
            c.setAlpha(45)
            it.setBackground(c)
        elif jdatetime.date.fromgregorian(date=d).weekday() == 6:  # جمعه
            it.setBackground(QColor(theme.colors()["card2"]))
        return it

    def _total(self, r):
        n = sum(1 for v in self.rows[r]["marks"].values() if v == "present")
        it = QTableWidgetItem(fa(n))
        it.setTextAlignment(Qt.AlignCenter)
        self.grid.setItem(r, len(self.days) + 2, it)

    def toggle(self, r, c):
        if not 2 <= c < len(self.days) + 2:
            return
        d, row = self.days[c - 2], self.rows[r]
        nxt = CYCLE[(CYCLE.index(row["marks"].get(d)) + 1) % len(CYCLE)]
        try:
            ps.set_attendance(row["id"], d, nxt)
        except ValueError as e:
            return error(self, e)
        if nxt:
            row["marks"][d] = nxt
        else:
            row["marks"].pop(d, None)
        self.grid.setItem(r, c, self._cell(nxt, d))
        self._total(r)


class PayrollPage(QWidget):
    title, subtitle = "کارکرد و حقوق", "سوابق کارکرد ماهانه که از فایل‌های «کارکرد» وارد شده‌اند"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        bar = _month_bar(self)
        months = ps.payroll_months()
        if months:
            self.month.blockSignals(True)
            self.month.set_value(*months[0])
            self.month.blockSignals(False)
        note = QLabel("فقط پرسنل محمودیان · ساعت نهایی = (روز حضور − روز کنتراتی) × ۱۰ − کسورات + اضافه‌کار · "
                      "خالص پرداختی = حقوق نهایی − مساعده‌های همان ماه − بدهی ماه قبل · خالص منفی، بدهی ماه بعد می‌شود")
        note.setObjectName("Muted")
        note.setWordWrap(True)
        lay.addLayout(bar)
        lay.addWidget(note)
        card = Card()
        self.table = DataTable([Col("national_id", "کد ملی", "nid"), Col("name", "نام"), Col("job", "سمت"),
                                Col("daily_wage", "مزد روزانه", "money"), Col("attendance_days", "روز حضور", "num", True),
                                Col("contract_days", "روز کنتراتی", "num", True), Col("disciplinary_h", "کسر انضباطی", "num"),
                                Col("hourly_deduction_h", "کسر ساعتی", "num"), Col("incentive_ot_h", "اضافه‌کار تشویقی", "num"),
                                Col("hourly_ot_h", "اضافه‌کار ساعتی", "num"), Col("final_hours", "ساعت نهایی", "num", True),
                                Col("piecework_amount", "کنتراتی", "money", True), Col("final_pay", "حقوق نهایی", "money", True),
                                Col("advance", "مساعده ماه", "money", True), Col("debt", "بدهی ماه قبل", "money", True), Col("net_pay", "خالص پرداختی", "money", True)],
                               "کارکرد و حقوق", ("cash-multiple", "سابقه‌ای برای این ماه نیست",
                                                 "فایل «کارکرد» ماه را از بخش ورود اطلاعات وارد کنید"))
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        self.table.set_rows([{**r, "_avatar": r["name"]} for r in ps.payroll_month(*self.month.value())])


class AdvanceDialog(QDialog):
    def __init__(self, parent):
        super().__init__(parent)
        self.setWindowTitle("ثبت مساعده")
        self.setMinimumWidth(460)
        f = QFormLayout(self)
        self.date = JalaliDateEdit()
        self.emp = combo([(f"{e.full_name} – {e.national_id}", e.id) for e in es.list_employees()])
        self.emp.setEditable(True)
        self.amount = QDoubleSpinBox()  # QSpinBox tops out at 2.1 billion; real advances reach 5 billion rial
        self.amount.setDecimals(0)
        self.amount.setRange(0, 1e12)
        self.amount.setSingleStep(1_000_000)
        self.amount.setGroupSeparatorShown(True)
        self.amount.setSuffix(" ریال")
        self.account, self.notes = QLineEdit(), QLineEdit()
        for t, w in [("تاریخ", self.date), ("پرسنل", self.emp), ("مبلغ", self.amount),
                     ("کارت / حساب / شبا", self.account), ("توضیحات", self.notes)]:
            f.addRow(t, w)
        bb = QDialogButtonBox(QDialogButtonBox.Save | QDialogButtonBox.Cancel)
        bb.button(QDialogButtonBox.Save).setText("ذخیره")
        bb.button(QDialogButtonBox.Save).setObjectName("Primary")
        bb.button(QDialogButtonBox.Cancel).setText("انصراف")
        bb.accepted.connect(self.save)
        bb.rejected.connect(self.reject)
        f.addRow(bb)

    def save(self):
        try:
            ps.save_advance(self.date.date(), self.emp.currentData(), int(self.amount.value()),
                            self.account.text().strip() or None, self.notes.text().strip() or None)
        except ValueError as e:
            return error(self, e)
        self.accept()


class AdvancesPage(QWidget):
    title, subtitle = "مساعده", "پیش‌پرداخت حقوق؛ از حقوق همان ماه کسر می‌شود"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        lay.setSpacing(14)
        bar = _month_bar(self)
        if ps.latest_advance_month():
            self.month.blockSignals(True)
            self.month.set_value(*ps.latest_advance_month())
            self.month.blockSignals(False)
        add = button("ثبت مساعده", "plus", "Primary")
        add.clicked.connect(self.add)
        bar.addWidget(add)
        lay.addLayout(bar)
        k = QHBoxLayout()
        k.setSpacing(14)
        self.k_total = KpiCard("جمع مساعده ماه", "cash-fast", "#F59E0B", "ریال")
        self.k_people = KpiCard("تعداد نفرات", "account-cash", "#38BDF8", "نفر که مساعده گرفته‌اند")
        self.k_count = KpiCard("تعداد پرداخت", "receipt-text", "#A78BFA", "پرداخت در این ماه")
        for w in (self.k_total, self.k_people, self.k_count):
            k.addWidget(w)
        lay.addLayout(k)
        card = Card()
        self.table = DataTable([Col("date", "تاریخ", "date"), Col("national_id", "کد ملی", "nid"), Col("name", "نام"),
                                Col("job", "سمت"), Col("amount", "مبلغ (ریال)", "money", True), Col("account", "حساب / کارت"),
                                Col("receipt", "رسید"), Col("notes", "توضیحات")], "مساعده",
                               ("cash-remove", "مساعده‌ای در این ماه ثبت نشده", "از «ثبت مساعده» یا ورود فایل مالی.xlsx"))
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        rows = [{**r, "_avatar": r["name"]} for r in ps.list_advances(*jalali_month_range(*self.month.value()))]
        self.table.set_rows(rows)
        self.k_total.set(sum(r["amount"] for r in rows))
        self.k_people.set(len({r["national_id"] for r in rows}))
        self.k_count.set(len(rows))

    def add(self):
        if AdvanceDialog(self).exec():
            self.refresh()
            toast(self, "مساعده ثبت شد ✓")
