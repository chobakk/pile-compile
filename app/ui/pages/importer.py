"""ورود اطلاعات قدیمی از فایل‌های اکسل: انتخاب فایل → پیش‌نمایش هر شیت → اصلاح ماه/پیمانکار → ثبت در یک تراکنش."""
from pathlib import Path

from PySide6.QtCore import Qt
from PySide6.QtWidgets import (QApplication, QCheckBox, QComboBox, QFileDialog, QHBoxLayout, QLabel, QProgressDialog,
                               QSpinBox, QSplitter, QTableWidget, QTableWidgetItem, QVBoxLayout, QWidget)

from app.services import employee_service as es
from app.services import import_service as imp
from app.ui import theme
from app.ui.widgets import Card, Col, DataTable, JalaliDateEdit, button, combo, confirm, error, set_combo, toast
from app.utils.jalali import MONTHS, fa

ACTION = {"create": ("جدید", "good"), "update": ("اصلاح", "info"), "unchanged": ("بدون تغییر", "muted"),
          "error": ("خطا", "bad")}


class ImporterPage(QWidget):
    title, subtitle = "ورود اطلاعات از اکسل", "نوع هر شیت از روی سرستون‌ها تشخیص داده می‌شود؛ قبل از ثبت همه‌چیز را ببینید"

    def __init__(self):
        super().__init__()
        self.plans: list[imp.SheetPlan] = []
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        bar = QHBoxLayout()
        f, d = button("انتخاب فایل‌ها", "file-excel", "Primary"), button("انتخاب پوشه", "folder-open")
        f.clicked.connect(self.pick_files)
        d.clicked.connect(self.pick_folder)
        self.commit_btn = button("ثبت در دیتابیس", "database-import", "Primary")
        self.commit_btn.clicked.connect(self.commit)
        clear = button("پاک کردن لیست", "close-circle", "Ghost")
        clear.clicked.connect(lambda: self.load([]))
        hint = QLabel("نکته: اول «بانک اطلاعات پرسنلی» را ثبت کنید؛ بقیه فایل‌ها پرسنل را با کد ملی یا نام پیدا می‌کنند")
        hint.setObjectName("Muted")
        for w in (f, d, hint):
            bar.addWidget(w)
        bar.addStretch()
        bar.addWidget(clear)
        bar.addWidget(self.commit_btn)
        lay.addLayout(bar)

        split = QSplitter(Qt.Vertical)
        top = Card("شیت‌های پیدا شده", "text-box-search")
        self.sheets = QTableWidget(0, 9)
        self.sheets.setHorizontalHeaderLabels(["ثبت؟", "فایل", "شیت", "نوع", "ماه/سال", "جدید", "اصلاح", "بدون تغییر", "خطا"])
        self.sheets.verticalHeader().setVisible(False)
        self.sheets.setSelectionBehavior(QTableWidget.SelectRows)
        self.sheets.setEditTriggers(QTableWidget.NoEditTriggers)
        self.sheets.horizontalHeader().setStretchLastSection(True)
        self.sheets.currentCellChanged.connect(lambda r, *_: self.show_plan(r))
        top.lay.addWidget(self.sheets)
        split.addWidget(top)

        bottom = Card("پیش‌نمایش ردیف‌ها", "table-eye")
        pbar = QHBoxLayout()
        self.p_year = QSpinBox()
        self.p_year.setRange(1390, 1499)
        self.p_month = combo([(m, i + 1) for i, m in enumerate(MONTHS)], "—")
        self.p_contractor = combo([(c.name, c.id) for c in es.contractors()], "—")
        self.p_eff = JalaliDateEdit(None, optional=True)
        self.p_active = QCheckBox("پرسنل فعال")
        replan = button("اعمال و بازخوانی", "refresh")
        replan.clicked.connect(self.replan)
        self.p_lbls = []
        for t, w in [("سال", self.p_year), ("ماه", self.p_month), ("پیمانکار", self.p_contractor),
                     ("مزد از تاریخ", self.p_eff), ("", self.p_active)]:
            lbl = QLabel(t)
            self.p_lbls.append((lbl, w))
            pbar.addWidget(lbl)
            pbar.addWidget(w)
        pbar.addStretch()
        pbar.addWidget(replan)
        bottom.lay.addLayout(pbar)
        self.problems = QLabel()
        self.problems.setWordWrap(True)
        bottom.lay.addWidget(self.problems)
        self.rows = DataTable([Col("excel_row", "ردیف اکسل", "num", width=80), Col("action", "نتیجه", width=90),
                               Col("label", "شرح", width=240), Col("detail", "جزئیات", width=300),
                               Col("msgs", "خطا / هشدار")], "پیش‌نمایش ورود اطلاعات",
                              ("database-import", "فایلی انتخاب نشده",
                               "فایل‌های اکسل قدیمی (بانک پرسنل، حضور و غیاب، آمار روزانه، کارکرد…) را انتخاب کنید"))
        self.filter = combo([("همه ردیف‌ها", None)] + [(t, k) for k, (t, _) in ACTION.items()])
        self.filter.currentIndexChanged.connect(lambda: self.show_plan(self.sheets.currentRow()))
        self.rows.toolbar.insertWidget(1, self.filter)
        bottom.lay.addWidget(self.rows, 1)
        split.addWidget(bottom)
        split.setSizes([260, 520])
        lay.addWidget(split, 1)
        self.load([])

    # ----------------------------------------------------------- picking
    def pick_files(self):
        paths, _ = QFileDialog.getOpenFileNames(self, "انتخاب فایل‌های اکسل", "", "Excel (*.xlsx *.xlsm)")
        if paths:
            self.plan([Path(p) for p in paths])

    def pick_folder(self):
        d = QFileDialog.getExistingDirectory(self, "انتخاب پوشه (همه زیرپوشه‌ها خوانده می‌شوند)")
        if d:
            self.plan(sorted(p for p in Path(d).rglob("*.xls[xm]") if not p.name.startswith("~$")))

    def plan(self, paths: list[Path]):
        # employee bank first, so the other sheets can resolve people by name
        paths = sorted((p for p in paths if not p.name.startswith("~$")), key=lambda p: (0 if "بانک" in p.stem else 1, str(p)))
        prog = QProgressDialog("در حال خواندن فایل‌ها…", "توقف", 0, len(paths), self)
        prog.setWindowModality(Qt.WindowModal)
        plans, failed = [], []
        for i, p in enumerate(paths):
            prog.setValue(i)
            prog.setLabelText(f"در حال خواندن: {p.name}")
            QApplication.processEvents()
            if prog.wasCanceled():
                break
            try:
                plans += imp.plan_file(p)
            except imp.ImportError_ as e:
                failed.append(str(e))
        prog.close()
        if failed:
            error(self, "\n".join(failed[:15]), "این فایل‌ها خوانده نشدند")
        if not plans:
            return error(self, "در فایل‌های انتخابی، شیت قابل‌شناسایی پیدا نشد")
        self.load(self.plans + plans)

    # ----------------------------------------------------------- display
    def load(self, plans):
        self.plans = plans
        t = self.sheets
        t.setRowCount(len(plans))
        for r, p in enumerate(plans):
            cb = QCheckBox()
            cb.setChecked(p.selected and not p.problems)
            cb.setEnabled(not p.problems)
            cb.toggled.connect(lambda v, p=p: setattr(p, "selected", v))
            t.setCellWidget(r, 0, cb)
            self._fill(r)
        t.resizeColumnsToContents()
        self.commit_btn.setEnabled(bool(plans))
        if plans:
            t.selectRow(0)
            self.show_plan(0)
        else:
            self.rows.set_rows([])
            self.problems.setText("")

    def _fill(self, r):
        p, c = self.plans[r], self.plans[r].counts()
        y, m = p.params.get("year"), p.params.get("month")
        vals = [p.file.name, p.sheet, p.title, fa(f"{MONTHS[m - 1]} {y}") if m and y else "—",
                fa(c["create"]), fa(c["update"]), fa(c["unchanged"]), fa(c["error"])]
        for i, v in enumerate(vals, 1):
            it = QTableWidgetItem(v)
            if p.problems or (i == 8 and c["error"]):
                it.setForeground(theme.qcolor("bad"))
            elif p.already_imported and i == 1:
                it.setForeground(theme.qcolor("warn"))
                it.setToolTip("این فایل قبلاً وارد شده؛ ثبت دوباره فقط تغییرات را اعمال می‌کند")
            self.sheets.setItem(r, i, it)

    def show_plan(self, r):
        if not 0 <= r < len(self.plans):
            return
        p = self.plans[r]
        self.p_year.setValue(p.params.get("year") or 1405)
        set_combo(self.p_month, p.params.get("month"))
        set_combo(self.p_contractor, p.params.get("contractor_id"))
        self.p_eff.set_date(p.params.get("effective_from"))
        self.p_active.setChecked(bool(p.params.get("active", True)))
        show = {"year": p.kind in ("attendance", "payroll", "piecework", "basket_daily", "concrete_daily"),
                "month": p.kind in ("attendance", "payroll"), "contractor": p.kind != "wages",
                "eff": p.kind == "wages", "active": p.kind == "employees"}
        for (lbl, w), key in zip(self.p_lbls, ["year", "month", "contractor", "eff", "active"]):
            lbl.setVisible(show[key])
            w.setVisible(show[key])
        msgs = [f"⛔ {x}" for x in p.problems]
        if p.already_imported:
            msgs.append("⚠ این فایل قبلاً وارد شده؛ ردیف‌های تکراری «بدون تغییر» می‌مانند")
        self.problems.setText("<br>".join(msgs))
        self.problems.setStyleSheet(f"color:{theme.colors()['bad' if p.problems else 'warn']}")
        want = self.filter.currentData()
        self.rows.set_rows([{"excel_row": x.excel_row, "action": ACTION[x.action][0], "label": x.label,
                             "detail": fa(x.detail), "msgs": " | ".join(x.errors + [f"⚠ {w}" for w in x.warnings]),
                             "_color": ACTION[x.action][1] if x.action in ("error", "unchanged") else
                             ("warn" if x.warnings else None)}
                            for x in p.rows if want is None or x.action == want])

    def replan(self):
        r = self.sheets.currentRow()
        if not 0 <= r < len(self.plans):
            return
        p = self.plans[r]
        try:
            p.params.update(year=self.p_year.value(), month=self.p_month.currentData(),
                            contractor_id=self.p_contractor.currentData(), effective_from=self.p_eff.date(),
                            active=self.p_active.isChecked())
        except ValueError as e:
            return error(self, e)
        imp.replan(p)
        self._fill(r)
        self.sheets.cellWidget(r, 0).setEnabled(not p.problems)
        self.show_plan(r)

    def commit(self):
        todo = [p for p in self.plans if p.selected and not p.problems]
        if not todo:
            return error(self, "هیچ شیتی برای ثبت انتخاب نشده")
        c = {k: sum(p.counts()[k] for p in todo) for k in ("create", "update", "error")}
        if not confirm(self, fa(f"{len(todo)} شیت ثبت شود؟\n\n{c['create']} ردیف جدید، {c['update']} اصلاح\n"
                                f"{c['error']} ردیف خطادار ثبت نمی‌شوند.\n\nاول بانک پرسنل ثبت می‌شود و بقیه شیت‌ها دوباره "
                                "با پرسنل جدید تطبیق داده می‌شوند (تعداد خطاها ممکن است کم شود).\n"
                                "قبل از ثبت یک پشتیبان خودکار گرفته می‌شود.")):
            return
        QApplication.setOverrideCursor(Qt.WaitCursor)
        try:
            from app.services import backup_service
            backup_service.create_backup(kind="pre_import")
            emp = [p for p in todo if p.kind == "employees"]
            rest = [p for p in todo if p.kind != "employees"]
            res = imp.commit(emp) if emp else {"create": 0, "update": 0}
            if emp and rest:  # people just added can now be matched by name in the other sheets
                rest = [imp.replan(p) for p in rest]
                more = imp.commit([p for p in rest if not p.problems])
                res = {k: res[k] + more[k] for k in ("create", "update")}
            elif rest:
                res = imp.commit(rest)
        except Exception as e:  # noqa: BLE001 - shown to the user, nothing was written
            QApplication.restoreOverrideCursor()
            return error(self, f"ثبت انجام نشد و هیچ تغییری ذخیره نشد:\n{e}")
        QApplication.restoreOverrideCursor()
        toast(self, fa(f"ثبت شد ✓  {res['create']} جدید، {res['update']} اصلاح"), 4000)
        # re-plan what is left so the counts show the new state (rows now "unchanged")
        rest = [imp.replan(p) for p in self.plans]
        for p in rest:
            p.already_imported = True
        self.load(rest)
        win = self.window()
        if hasattr(win, "data_changed"):
            win.data_changed()
