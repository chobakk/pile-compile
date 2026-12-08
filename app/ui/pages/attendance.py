"""حضور و غیاب ماهانه (جدول روزها، مثل فایل اکسل) و تاریخچه کارکرد و حقوق."""
import jdatetime
from PySide6.QtCore import Qt
from PySide6.QtGui import QColor, QIcon
from PySide6.QtWidgets import (QDialog, QDialogButtonBox, QFormLayout, QHBoxLayout, QHeaderView, QLabel, QLineEdit,
                               QDoubleSpinBox, QTabWidget, QTableWidget, QTableWidgetItem, QVBoxLayout, QWidget)

from app.services import employee_service as es
from app.services import production_service as ps
from app.ui import theme
from app.ui.pages.production import _month_bar
from app.ui.widgets import (Card, Col, DataTable, JalaliDateEdit, KpiCard, button, combo, confirm, error, set_combo,
                             toast)
from app.utils.formatting import num
from app.utils.jalali import jalali_month_range
from app.utils.jalali import MONTHS, WEEKDAYS, fa, to_jalali_str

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
        add = button("افزودن نفر", "account-plus", "Primary")
        add.clicked.connect(self.add_person)
        bar.addWidget(add)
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

    def add_person(self):
        """New person straight into the list (under the chosen contractor); saved in the personnel bank too."""
        from app.ui.pages.employees import EmployeeDialog
        if EmployeeDialog(self, contractor_id=self.contractor.currentData()).exec():
            self.refresh()
            toast(self, "نفر جدید به لیست اضافه شد ✓")

    @property
    def _export_title(self) -> str:
        y, m = self.month.value()
        who = self.contractor.currentText() if self.contractor.currentData() else "همه"
        return f"آمار روزانه کلی {who} {MONTHS[m - 1]} {y}"  # month name lets the importer read it back

    def _export_path(self, ext):
        from pathlib import Path
        from PySide6.QtWidgets import QFileDialog
        from app.core import config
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

    def pdf_spec(self) -> tuple:
        marks = {"present": "۱", "absent": "۰", "leave": "م", "mission": "ع"}
        rows = [[fa(i), r["name"], fa(r["national_id"]), *[marks.get(r["marks"].get(d), "") for d in self.days],
                 fa(sum(1 for v in r["marks"].values() if v == "present"))] for i, r in enumerate(self.rows, 1)]
        return self._export_title, ["ردیف", "نام", "کد ملی", *[fa(i + 1) for i in range(len(self.days))], "جمع"], rows

    def export_pdf(self):
        from app.ui.widgets import write_pdf
        if path := self._export_path("pdf"):
            try:
                write_pdf(path, *self.pdf_spec())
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


class ContractorPay(QWidget):
    """کارکرد one contractor: month-by-month counts and money (like «امار کلی پیمانکاری»), then the chosen month's
    items × prices, so it is clear what we pay for and why."""

    def __init__(self, kind: str, name: str):
        super().__init__()
        self.kind, self.name = kind, name
        self.lay = QVBoxLayout(self)
        self.lay.setContentsMargins(0, 8, 0, 0)
        self.summary = None
        self.detail = DataTable([Col("item", "کار"), Col("quantity", "تعداد", "num", True), Col("meters", "متراژ", "num", True),
                                 Col("unit_price", "قیمت واحد", "money"), Col("basis", "مبنا"),
                                 Col("piece_price", "قیمت هر عدد", "money"),
                                 Col("amount", "مبلغ (ریال)", "money", True)],
                                f"ریز کارکرد {name}", ("cash-remove", "در این ماه کاری ثبت نشده", ""), search=False)
        self.detail_title = QLabel()
        self.detail_title.setObjectName("Muted")

    def refresh(self, year: int, month: int):
        months, rows = ps.contractor_summary(self.kind, year, month)
        if self.summary:
            self.summary.setParent(None)
        cols = [Col("label", "", width=150)] + [Col(f"m{i}", MONTHS[m - 1], "num") for i, (_, m) in enumerate(months)]
        self.summary = DataTable(cols + [Col("total", "جمع کل", "num")], f"کارکرد {self.name} {year}",
                                 ("clipboard-text-off", "گزارشی در این سال نیست", ""), search=False)
        self.summary.set_rows(rows)
        self.lay.insertWidget(0, self.summary, 3)
        if self.lay.count() == 1:
            self.lay.addWidget(self.detail_title)
            self.lay.addWidget(self.detail, 2)
        self.detail_title.setText(f"ریز {MONTHS[month - 1]} {fa(year)}: کار × قیمت همان روز = مبلغ")
        self.detail.set_rows(ps.contractor_pay(*jalali_month_range(year, month), self.kind))


class PayrollPage(QWidget):
    title, subtitle = "کارکرد و حقوق", "همه پول‌ها اینجاست: حقوق پرسنل، کارکرد خوشرو و دورقی، مبلغ تولید پرسنل"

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
        lay.addLayout(bar)
        self.tabs = QTabWidget()
        staff = QWidget()
        sl = QVBoxLayout(staff)
        sl.setContentsMargins(0, 8, 0, 0)
        note = QLabel("فقط پرسنل محمودیان · ساعت نهایی = (روز حضور − روز کنتراتی) × ۱۰ − کسورات + اضافه‌کار · "
                      "حقوق نهایی = ساعت نهایی × مزد روزانه ÷ ۱۰ + کنتراتی · "
                      "خالص پرداختی = حقوق نهایی − مساعده‌های همان ماه − بدهی ماه قبل · خالص منفی، بدهی ماه بعد می‌شود · "
                      "ماه‌های بعد از آخرین فایل «کارکرد» را برنامه خودش حساب می‌کند؛ روز کنتراتی، کسورات و اضافه‌کار را "
                      "در جدول تایپ کنید")
        note.setObjectName("Muted")
        note.setWordWrap(True)
        sl.addWidget(note)
        self.table = DataTable([Col("national_id", "کد ملی", "nid"), Col("name", "نام"), Col("job", "سمت"),
                                Col("daily_wage", "مزد روزانه", "money"), Col("attendance_days", "روز حضور", "num", True),
                                Col("contract_days", "روز کنتراتی", "num", True, edit=True),
                                Col("disciplinary_h", "کسر انضباطی (ساعت)", "num", edit=True),
                                Col("hourly_deduction_h", "کسر ساعتی", "num", edit=True),
                                Col("incentive_ot_h", "اضافه‌کار تشویقی", "num", edit=True),
                                Col("hourly_ot_h", "اضافه‌کار ساعتی", "num", edit=True),
                                Col("final_hours", "ساعت نهایی", "num", True),
                                Col("piecework_amount", "کنتراتی", "money", True), Col("final_pay", "حقوق نهایی", "money", True),
                                Col("advance", "مساعده ماه", "money", True), Col("debt", "بدهی ماه قبل", "money", True), Col("net_pay", "خالص پرداختی", "money", True)],
                               "کارکرد و حقوق", ("cash-multiple", "حضور یا تولیدی برای این ماه ثبت نشده", ""))
        self.table.editable(self.save_cell)
        sl.addWidget(self.table)
        self.tabs.addTab(staff, theme.icon("account-hard-hat"), "حقوق پرسنل")
        self.contractors = []
        for kind, icon_name in (("basket", "basket"), ("concrete", "pillar")):
            c = next((c for c in es.contractors() if ps.contractor_kind(c) == kind), None)
            name = c.name if c else {"basket": "خوشرو", "concrete": "دورقی"}[kind]
            w = ContractorPay(kind, name)
            self.contractors.append(w)
            self.tabs.addTab(w, theme.icon(icon_name), f"کارکرد {name}")
        self.piece = DataTable([Col("national_id", "کد ملی", "nid"), Col("name", "نام و نام خانوادگی", width=190)]
                               + [Col(g, t, "money", True) for t, g in ps.PERSON_SHEETS]
                               + [Col("total", "جمع کل (ریال)", "money", True)],
                               "مبلغ تولید پرسنل", ("hammer-wrench", "تولیدی در این ماه ثبت نشده", ""))
        self.tabs.addTab(self.piece, theme.icon("hammer-wrench"), "مبلغ تولید پرسنل")
        card = Card()
        card.lay.addWidget(self.tabs)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        y, m = self.month.value()
        self.table.set_rows([{**r, "_avatar": r["name"]} for r in ps.payroll_month(y, m)])
        for w in self.contractors:
            w.refresh(y, m)
        self.piece.set_rows(ps.personnel_sheets(*jalali_month_range(y, m))["کل"]["rows"])

    def save_cell(self, row, key, text) -> dict:
        """Typed hours / contract days → saved, the month recalculated, this row refreshed."""
        from app.ui.pages.production import _parse_num
        y, m = self.month.value()
        ps.set_payroll_input(row["employee_id"], y, m, key, _parse_num(text) if text.strip() else None)
        return next(r for r in ps.payroll_month(y, m) if r["employee_id"] == row["employee_id"])


class PayDayPage(QWidget):
    """Like «پرداخت حقوق شهریور مهر.xlsx»: pick the unpaid month(s); the database fills each person's pay."""
    title, subtitle = "روز پرداخت", ("پرسنل محمودیان · پرداخت = جمع حقوق نهایی ماه‌ها − مساعده‌های همان ماه‌ها − بدهی قبلی · "
                                  "منفی یعنی بدهی به ما")

    def __init__(self):
        super().__init__()
        from app.ui.widgets import MonthPicker
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        lay.setSpacing(14)
        bar = QHBoxLayout()
        self.start, self.end = MonthPicker(), MonthPicker()
        last = ps.payroll_months()
        for w in (self.start, self.end):
            if last:
                w.set_value(*last[0])
            w.changed.connect(self.refresh)
        for w in (QLabel("از ماه:"), self.start, QLabel("تا ماه:"), self.end):
            bar.addWidget(w)
        bar.addStretch()
        lay.addLayout(bar)
        k = QHBoxLayout()
        k.setSpacing(14)
        self.k_pay = KpiCard("جمع پرداختی", "cash-multiple", "#22C55E", "ریال – به پرسنل")
        self.k_owed = KpiCard("جمع بدهی به ما", "account-cash-outline", "#EF4444", "ریال – پرداختی منفی")
        self.k_people = KpiCard("تعداد نفرات", "account-group", "#38BDF8", "نفر")
        for w in (self.k_pay, self.k_owed, self.k_people):
            k.addWidget(w)
        lay.addLayout(k)
        self.card = Card()
        lay.addWidget(self.card, 1)
        self.table = None
        self.refresh()

    def refresh(self):
        a, b = self.start.value(), self.end.value()
        if a > b:
            a, b = b, a
        months, rows = ps.pay_day(a, b)
        if self.table:
            self.table.setParent(None)
        cols = [Col("name", "نام و نام خانوادگی", width=190), Col("national_id", "کد ملی", "nid"),
                Col("daily_wage", "مزد روزانه", "money")]
        cols += [Col(f"m{i}", f"حقوق نهایی {MONTHS[m - 1]}", "money", True) for i, (_, m) in enumerate(months)]
        cols += [Col("advance", "مساعده", "money", True), Col("debt", "بدهی قبلی", "money", True),
                 Col("pay", "پرداخت (ریال)", "money", True), Col("owed", "بدهی به ما", "money", True),
                 Col("card_no", "شماره کارت", "nid"), Col("iban", "شماره شبا", "nid")]
        span = MONTHS[a[1] - 1] + ("" if a == b else f" تا {MONTHS[b[1] - 1]}")
        self.table = DataTable(cols, f"پرداخت حقوق {span} {b[0]}",
                               ("cash-remove", "حقوقی برای این ماه‌ها ثبت نشده", "فایل «کارکرد» ماه را وارد کنید"))
        self.table.set_rows(rows)
        self.card.lay.addWidget(self.table)
        self.k_pay.set(sum(r["pay"] for r in rows))
        self.k_owed.set(sum(r["owed"] for r in rows))
        self.k_people.set(len(rows))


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
        self.k_owed = KpiCard("بدهی همه به ما", "account-cash-outline", "#EF4444", "مساعده کسرنشده + بدهی منتقل‌شده")
        for w in (self.k_total, self.k_people, self.k_count, self.k_owed):
            k.addWidget(w)
        lay.addLayout(k)
        card = Card()
        self.tabs = QTabWidget()
        month_tab = QWidget()
        ml = QVBoxLayout(month_tab)
        ml.setContentsMargins(0, 8, 0, 0)
        mb = QHBoxLayout()
        tick, untick = button("کسر شد ✓", "check-circle", "Primary"), button("کسر نشده", "undo")
        tick.clicked.connect(lambda: self.tick(True))
        untick.clicked.connect(lambda: self.tick(False))
        hint = QLabel("«کسر از حقوق»: با حقوق همان ماه در برنامه کم می‌شود · «کسر شد ✓»: جای دیگر تسویه شده و دیگر هیچ‌جا کم نمی‌شود")
        hint.setObjectName("Muted")
        mb.addWidget(hint, 1)
        mb.addWidget(untick)
        mb.addWidget(tick)
        ml.addLayout(mb)
        self.table = DataTable([Col("date", "تاریخ", "date"), Col("national_id", "کد ملی", "nid"), Col("name", "نام"),
                                Col("job", "سمت"), Col("amount", "مبلغ (ریال)", "money", True), Col("status", "وضعیت"),
                                Col("account", "حساب / کارت"), Col("receipt", "رسید"), Col("notes", "توضیحات")], "مساعده",
                               ("cash-remove", "مساعده‌ای در این ماه ثبت نشده", "از «ثبت مساعده» یا ورود فایل مالی.xlsx"))
        ml.addWidget(self.table)
        self.tabs.addTab(month_tab, theme.icon("calendar-month"), "مساعده‌های ماه")
        owe_tab = QWidget()
        ol = QVBoxLayout(owe_tab)
        ol.setContentsMargins(0, 8, 0, 0)
        ob = QHBoxLayout()
        settle = button("همه مساعده‌های باز این نفر کسر شد ✓", "check-all", "Primary")
        settle.clicked.connect(self.settle)
        hint2 = QLabel("هر نفر یک ردیف · «بدهی به ما» = مساعده‌های کسرنشده + بدهی‌ای که از حقوق ماه‌های قبل منتقل شده")
        hint2.setObjectName("Muted")
        ob.addWidget(hint2, 1)
        ob.addWidget(settle)
        ol.addLayout(ob)
        self.owe = DataTable([Col("national_id", "کد ملی", "nid"), Col("name", "نام"), Col("job", "سمت"),
                              Col("owed", "بدهی به ما (ریال)", "money", True),
                              Col("open_count", "تعداد مساعده باز", "num", True),
                              Col("open_amount", "مساعده کسرنشده", "money", True),
                              Col("total", "جمع همه مساعده‌ها", "money", True), Col("last", "آخرین مساعده", "date")],
                             "بدهی هر نفر", ("cash-check", "مساعده‌ای ثبت نشده", ""))
        ol.addWidget(self.owe)
        self.tabs.addTab(owe_tab, theme.icon("account-cash"), "بدهی هر نفر")
        card.lay.addWidget(self.tabs)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        rows = [{**r, "_avatar": r["name"]} for r in ps.list_advances(*jalali_month_range(*self.month.value()))]
        self.table.set_rows(rows)
        self.k_total.set(sum(r["amount"] for r in rows))
        self.k_people.set(len({r["national_id"] for r in rows}))
        self.k_count.set(len(rows))
        bal = ps.advance_balances()
        self.owe.set_rows(bal)
        self.k_owed.set(sum(r["owed"] for r in bal))

    def tick(self, deducted: bool):
        row = self.table.current()
        if not row:
            return error(self, "یک مساعده را انتخاب کنید")
        ps.set_deducted([row["id"]], deducted)
        self.refresh()
        toast(self, "ثبت شد ✓")

    def settle(self):
        row = self.owe.current()
        if not row:
            return error(self, "یک نفر را انتخاب کنید")
        if not row["open_ids"]:
            return error(self, "این نفر مساعده باز ندارد" + ("؛ بدهی او از حقوق ماه‌های قبل است و با حقوق بعدی کسر می‌شود"
                                                             if row["owed"] else ""))
        if not confirm(self, f"{len(row['open_ids'])} مساعده باز {row['name']} به مبلغ {num(row['open_amount'])} ریال "
                             "«کسر شد» علامت بخورد؟"):
            return
        ps.set_deducted(row["open_ids"], True)
        self.refresh()
        toast(self, "کسر شد ✓")

    def add(self):
        if AdvanceDialog(self).exec():
            self.refresh()
            toast(self, "مساعده ثبت شد ✓")


NOTE = {"absent": "غایب", "leave": "مرخصی", "mission": "مأموریت"}


MAIN_CONTRACTOR = "محمودیان"
# shortcut: contractor names hard-coded; move to a contractor setting if this list starts changing
LUNCH_OPT_IN = {"خوشرو"}  # ناهار only when the person asks (ticked on the form page); everyone else present gets lunch


def _main_id():
    return next((c.id for c in es.contractors(False) if c.name == MAIN_CONTRACTOR), None)


def _opt_in_ids() -> set:
    return {c.id for c in es.contractors(False) if c.name in LUNCH_OPT_IN}


def has_lunch(r: dict, day, opt_in: set) -> bool:
    return r["marks"].get(day) == "present" and (r["contractor_id"] not in opt_in or day in r["lunch"])


def daily_form_html(day, rows: list[dict]) -> str:
    """Same layout as the «آمار روزانه پیمانکاری» Excel sheet: page 1 محمودیان, page 2 the other contractors,
    ردیف continues across pages. rows: attendance_month rows (all contractors); only people marked on `day`."""
    import html
    e = lambda v: html.escape(str(v or ""))  # noqa: E731
    main, opt_in = _main_id(), _opt_in_ids()
    here = [r for r in rows if r["marks"].get(day)]
    pages = [sorted((r for r in here if r["contractor_id"] == main), key=lambda r: r["id"]),
             sorted((r for r in here if r["contractor_id"] != main), key=lambda r: (r["contractor_id"] or 0, r["id"]))]
    td = "style='border:1px solid #000;padding:7px;text-align:center;vertical-align:middle;font-weight:bold'"
    green = "style='border:1px solid #000;padding:7px;text-align:center;vertical-align:middle;font-weight:bold;background:#A9D08E'"
    cols = (("ردیف", 4), ("نام و نام خانوادگی", 20), ("شماره ملی", 13), ("سمت", 11), ("از ساعت", 6),
            ("الی ساعت", 6), ("تعداد حضور", 7), ("تعداد ناهار", 8), ("توضیحات", 25))
    heads = "".join(f"<td {green} width='{w}%'>{h}</td>" for h, w in cols)
    sign = "".join(f"<td {td} colspan='{c}' height='110' valign='top'>{t}<br><br>امضا :</td>"
                   for t, c in (("پیمانکار", 2), ("واحد اجرایی", 2), ("مدیریت کارگاه", 5)))
    out, n = [], 0
    for i, page in enumerate(p for p in pages if p):
        present = sum(1 for r in page if r["marks"][day] == "present")
        lunches = sum(1 for r in page if has_lunch(r, day, opt_in))
        body = ""
        for r in page:
            n += 1
            one = fa(1) if r["marks"][day] == "present" else ""
            eat = fa(1) if has_lunch(r, day, opt_in) else ""
            cells = (fa(n), e(r["name"]), fa(r["national_id"]), e(r["job"]), "", "", one, eat, NOTE.get(r["marks"][day], ""))
            body += "<tr>" + "".join(f"<td {td} width='{w}%'>{v}</td>" for v, (_, w) in zip(cells, cols)) + "</tr>"
        brk = "page-break-before:always;" if i else ""
        out.append(
            f"<table dir='rtl' width='100%' border='2' cellspacing='0' style='{brk}border-collapse:collapse;font-size:9pt'>"
            f"<tr><td {td} colspan='2'><img src='logo' width='170'></td>"
            f"<td {td}>آمار روزانه پیمانکاری<br>{MAIN_CONTRACTOR}</td>"
            f"<td {td} colspan='2'>تعداد شام</td><td {td} colspan='2'>تعداد حضور &nbsp; {fa(present)}</td>"
            f"<td {td}>تعداد ناهار &nbsp; {fa(lunches)}</td><td {td}>تاریخ : &nbsp; {fa(to_jalali_str(day))}</td></tr>"
            f"<tr>{heads}</tr>{body}<tr>{sign}</tr></table>")
    return _flip_rows(f"<div dir='rtl'>{''.join(out)}</div>")


def _flip_rows(h: str) -> str:
    """Qt rich text ignores dir='rtl' on tables, so reverse each row's cells: ردیف and the logo land on the right."""
    import re
    return re.sub(r"<tr>(.*?)</tr>", lambda m: "<tr>" + "".join(reversed(re.findall(r"<td.*?</td>", m[1], re.S))) + "</tr>",
                  h, flags=re.S)


def _rtl(doc):
    from PySide6.QtGui import QTextOption
    opt = doc.defaultTextOption()
    opt.setTextDirection(Qt.RightToLeft)
    doc.setDefaultTextOption(opt)


def write_daily_form_pdf(path, day, rows: list[dict]):
    from PySide6.QtCore import QUrl
    from PySide6.QtGui import QFont, QImage, QPageLayout, QPageSize, QPdfWriter, QTextDocument
    from app.core import config
    doc = QTextDocument()
    doc.setDefaultFont(QFont("Vazirmatn", 9))
    _rtl(doc)
    doc.addResource(QTextDocument.ImageResource, QUrl("logo"), QImage(str(config.RESOURCE_DIR / "app" / "resources" / "logo.jpg")))
    doc.setHtml(daily_form_html(day, rows))
    w = QPdfWriter(str(path))
    w.setPageSize(QPageSize(QPageSize.A4))
    w.setPageOrientation(QPageLayout.Portrait)
    w.setResolution(120)
    w.setTitle(f"آمار روزانه {to_jalali_str(day)}")
    doc.setPageSize(w.pageLayout().paintRectPixels(w.resolution()).size().toSizeF())
    doc.print_(w)
    return path


class DailyFormPage(QWidget):
    print_portrait = True
    title, subtitle = "فرم آمار روزانه", "از حضور و غیاب همان روز پر می‌شود: صفحه ۱ محمودیان، صفحه ۲ سایر پیمانکاران"

    def __init__(self):
        super().__init__()
        from PySide6.QtWidgets import QTextBrowser
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        bar = QHBoxLayout()
        self.day = JalaliDateEdit()
        self.day.changed.connect(self.refresh)
        pdf = button("PDF برای چاپ", "file-pdf-box", "Primary")
        pdf.clicked.connect(self.export_pdf)
        for w in (QLabel("تاریخ:"), self.day):
            bar.addWidget(w)
        bar.addStretch()
        bar.addWidget(pdf)
        lay.addLayout(bar)
        self.setLayoutDirection(Qt.RightToLeft)
        self.view = QTextBrowser()
        self.view.setLayoutDirection(Qt.RightToLeft)
        self.view.setStyleSheet("background:white;color:black")
        _rtl(self.view.document())
        from PySide6.QtWidgets import QListWidget
        side = Card()
        side.lay.addWidget(QLabel("ناهار " + "، ".join(sorted(LUNCH_OPT_IN)) + " (فقط درخواستی)"))
        self.lunch = QListWidget()
        self.lunch.itemChanged.connect(self.toggle_lunch)
        side.lay.addWidget(self.lunch)
        side.setMaximumWidth(260)
        row = QHBoxLayout()
        row.addWidget(side)
        row.addWidget(self.view, 1)
        lay.addLayout(row, 1)
        self.refresh()

    def _data(self):
        d = self.day.date()
        j = jdatetime.date.fromgregorian(date=d)
        return d, ps.attendance_month(j.year, j.month, None)[1]

    def refresh(self):
        from PySide6.QtCore import QUrl
        from PySide6.QtGui import QImage, QTextDocument
        from app.core import config
        try:
            d, rows = self._data()
        except ValueError:
            return
        doc = self.view.document()
        doc.addResource(QTextDocument.ResourceType.ImageResource, QUrl("logo"), QImage(str(config.RESOURCE_DIR / "app" / "resources" / "logo.jpg")))
        self.view.setHtml(daily_form_html(d, rows) if any(r["marks"].get(d) for r in rows)
                          else "<p dir='rtl' style='color:#666'>برای این روز حضور و غیابی ثبت نشده است.</p>")
        from PySide6.QtWidgets import QListWidgetItem
        opt_in = _opt_in_ids()
        self.lunch.blockSignals(True)
        self.lunch.clear()
        for r in sorted(rows, key=lambda r: r["id"]):
            if r["contractor_id"] in opt_in and r["marks"].get(d) == "present":
                it = QListWidgetItem(r["name"])
                it.setData(Qt.UserRole, r["id"])
                it.setCheckState(Qt.Checked if d in r["lunch"] else Qt.Unchecked)
                self.lunch.addItem(it)
        self.lunch.blockSignals(False)

    def toggle_lunch(self, it):
        try:
            ps.set_lunch(it.data(Qt.UserRole), self.day.date(), it.checkState() == Qt.Checked)
        except ValueError as ex:
            return error(self, ex)
        from PySide6.QtCore import QTimer
        QTimer.singleShot(0, self.refresh)  # not inside itemChanged: refresh clears the list

    def export_pdf(self):
        from PySide6.QtCore import QUrl
        from PySide6.QtGui import QDesktopServices
        from PySide6.QtWidgets import QFileDialog
        from app.core import config
        try:
            d, rows = self._data()
        except ValueError as ex:
            return error(self, ex)
        name = f"آمار روزانه {to_jalali_str(d).replace('/', '-')}.pdf"
        path, _ = QFileDialog.getSaveFileName(self, "ذخیره", str(config.exports_dir() / name), "PDF (*.pdf)")
        if not path:
            return
        try:
            write_daily_form_pdf(path, d, rows)
        except OSError as ex:
            return error(self, f"ذخیره نشد (فایل باز است؟):\n{ex}")
        QDesktopServices.openUrl(QUrl.fromLocalFile(path))
