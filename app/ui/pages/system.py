"""پشتیبان‌گیری و انتقال بین کامپیوترها، تاریخچه تغییرات، تنظیمات."""
import os
from datetime import datetime
from pathlib import Path

from PySide6.QtCore import Qt
from PySide6.QtWidgets import (QApplication, QDoubleSpinBox, QFileDialog, QFormLayout, QHBoxLayout, QLabel, QLineEdit, QVBoxLayout,
                               QWidget)
from sqlalchemy import select

from app.core import config
from app.core.database import session_scope
from app.models import AuditLog
from app.services import backup_service as bs
from app.services import production_service as ps
from app.services import settings_service
from app.ui.widgets import Card, Col, DataTable, button, confirm, error, toast
from app.utils.jalali import fa, to_jalali_str


def _open(path: Path):
    os.startfile(str(path))  # noqa: S606 - Windows only app


class BackupPage(QWidget):
    title, subtitle = "پشتیبان‌گیری و انتقال", "کار روی یک کامپیوتر ← فایل انتقال ← بازیابی روی کامپیوتر دیگر (و برعکس)"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        lay.setSpacing(14)
        row = QHBoxLayout()
        row.setSpacing(14)
        a = Card("۱. گرفتن فایل انتقال", "export")
        t = QLabel("کل اطلاعات (یک فایل ‎.pcbackup‎) را روی فلش یا هر پوشه‌ای ذخیره کنید و روی کامپیوتر دیگر بازیابی کنید.")
        t.setWordWrap(True)
        t.setObjectName("Muted")
        b1 = button("ذخیره فایل انتقال…", "content-save", "Primary")
        b1.clicked.connect(self.make)
        a.lay.addWidget(t)
        a.lay.addWidget(b1)
        b = Card("۲. بازیابی از فایل انتقال", "backup-restore")
        t2 = QLabel("فایل بررسی می‌شود؛ اگر اطلاعات این کامپیوتر جدیدتر باشد هشدار می‌گیرید. "
                    "قبل از بازیابی همیشه یک نسخه ایمنی از اطلاعات فعلی گرفته می‌شود.")
        t2.setWordWrap(True)
        t2.setObjectName("Muted")
        b2 = button("بازیابی از فایل…", "backup-restore", "Danger")
        b2.clicked.connect(self.restore)
        b.lay.addWidget(t2)
        b.lay.addWidget(b2)
        c = Card("وضعیت این کامپیوتر", "monitor")
        self.state = QLabel()
        self.state.setWordWrap(True)
        b3 = button("باز کردن پوشه پشتیبان‌ها", "folder-open")
        b3.clicked.connect(lambda: _open(config.backups_dir()))
        c.lay.addWidget(self.state)
        c.lay.addWidget(b3)
        for w in (a, b, c):
            row.addWidget(w, 1)
        lay.addLayout(row)
        card = Card("پشتیبان‌های موجود در پوشه برنامه", "history")
        self.table = DataTable([Col("name", "فایل"), Col("at", "زمان", "datetime"), Col("kind", "نوع"),
                                Col("size", "حجم (KB)", "num")], "فهرست پشتیبان‌ها")
        rb = button("بازیابی همین", "backup-restore")
        rb.clicked.connect(lambda: self.restore(self.table.current()["path"]) if self.table.current() else None)
        self.table.toolbar.addWidget(rb)
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        last = bs.live_last_change()
        self.state.setText(fa(f"کامپیوتر: <b>{os.environ.get('COMPUTERNAME', '?')}</b><br>"
                              f"دیتابیس: {config.db_path()}<br>"
                              f"آخرین تغییر اطلاعات: <b>{to_jalali_str(last, True) if last else '—'}</b>"))
        kinds = {"manual": "دستی", "auto": "خودکار روزانه", "pre_restore": "ایمنی قبل از بازیابی",
                 "pre_migration": "قبل از به‌روزرسانی", "pre_import": "قبل از ورود اکسل"}
        rows = []
        for p in bs.list_backups():
            kind = next((v for k, v in kinds.items() if p.stem.endswith(k)), "")
            rows.append({"path": p, "name": p.name, "at": datetime.fromtimestamp(p.stat().st_mtime).replace(microsecond=0),
                         "kind": kind, "size": round(p.stat().st_size / 1024)})
        self.table.set_rows(rows)

    def make(self):
        d = QFileDialog.getExistingDirectory(self, "پوشه مقصد (مثلاً فلش)", str(config.backups_dir()))
        if not d:
            return
        try:
            p = bs.create_backup(Path(d), "manual")
        except Exception as e:  # noqa: BLE001
            return error(self, f"پشتیبان گرفته نشد:\n{e}")
        self.refresh()
        toast(self, f"فایل انتقال ذخیره شد ✓  {p.name}", 4000)

    def restore(self, path=None):
        if not path:
            path, _ = QFileDialog.getOpenFileName(self, "انتخاب فایل انتقال", "", f"PILE COMPILE (*{bs.EXT})")
            if not path:
                return
        try:
            info = bs.read_backup(Path(path))
        except ValueError as e:
            return error(self, e)
        text = fa(f"بازیابی از:\n{Path(path).name}\n\nکامپیوتر: {info.computer}\n"
                  f"زمان پشتیبان: {to_jalali_str(info.created_at, True) if info.created_at else '?'}\n"
                  f"آخرین تغییر در آن: {to_jalali_str(info.last_change_at, True) if info.last_change_at else '?'}\n"
                  f"تعداد پرسنل: {info.employees}\n\n")
        warn = bs.restore_warning(info)
        if warn:
            text += "⚠ " + warn + "\n\n"
        if not confirm(self, text + "همه اطلاعات فعلی این کامپیوتر با این فایل جایگزین شود؟", "بازیابی"):
            return
        QApplication.setOverrideCursor(Qt.WaitCursor)
        try:
            safety = bs.restore_backup(Path(path))
        except Exception as e:  # noqa: BLE001
            QApplication.restoreOverrideCursor()
            return error(self, f"بازیابی انجام نشد؛ اطلاعات فعلی دست‌نخورده است:\n{e}")
        QApplication.restoreOverrideCursor()
        toast(self, "بازیابی انجام شد ✓", 4000)
        win = self.window()
        if hasattr(win, "data_changed"):
            win.data_changed()
        self.refresh()
        if safety:
            toast(self, f"نسخه ایمنی اطلاعات قبلی: {safety.name}", 5000)


ACTIONS = {"create": "افزودن", "update": "ویرایش", "deactivate": "غیرفعال‌سازی", "activate": "فعال‌سازی",
           "import": "ورود اکسل", "backup": "پشتیبان", "restore": "بازیابی"}


class AuditPage(QWidget):
    title, subtitle = "تاریخچه تغییرات", "هر افزودن، ویرایش، ورود اطلاعات و بازیابی ثبت می‌شود"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        card = Card()
        self.table = DataTable([Col("at", "زمان", "datetime", width=150), Col("action", "عمل", width=100),
                                Col("module", "بخش", width=100), Col("summary", "شرح", width=380),
                                Col("changes", "تغییرات")], "تاریخچه تغییرات")
        card.lay.addWidget(self.table)
        lay.addWidget(card, 1)
        self.refresh()

    def refresh(self):
        with session_scope() as s:
            logs = list(s.scalars(select(AuditLog).order_by(AuditLog.id.desc()).limit(3000)))
        rows = []
        for a in logs:
            old, new = a.old_value or {}, a.new_value or {}
            ch = "، ".join(f"{k}: {old.get(k)} ← {new.get(k)}" for k in new) if old and new else ""
            rows.append({"at": a.at, "action": ACTIONS.get(a.action, a.action), "module": a.module,
                         "summary": (a.summary or "") + (f" (دلیل: {a.reason})" if a.reason else ""), "changes": ch[:400]})
        self.table.set_rows(rows)


class SettingsPage(QWidget):
    title, subtitle = "تنظیمات", "مسیر اطلاعات و مقادیر پایه"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        lay.setSpacing(14)
        a = Card("محل اطلاعات (قابل حمل)", "folder")
        info = QLabel(fa(f"فایل دیتابیس: {config.db_path()}<br>پوشه پشتیبان‌ها: {config.backups_dir()}<br>"
                         f"پوشه گزارش خطا: {config.logs_dir()}<br>پوشه خروجی اکسل: {config.exports_dir()}<br><br>"
                         "پوشه برنامه فقط PileCompile.exe و pile-compile.db دارد؛ برای انتقال همین دو فایل را کپی کنید."))
        info.setWordWrap(True)
        info.setTextInteractionFlags(Qt.TextSelectableByMouse)
        a.lay.addWidget(info)
        h = QHBoxLayout()
        for t, ic, p in [("پوشه برنامه", "folder-open", config.data_dir()), ("گزارش خطاها", "text-box-search", config.logs_dir()),
                         ("خروجی‌ها", "microsoft-excel", config.exports_dir())]:
            b = button(t, ic)
            b.clicked.connect(lambda _=False, p=p: _open(p))
            h.addWidget(b)
        h.addStretch()
        a.lay.addLayout(h)
        lay.addWidget(a)
        c = Card("سرویس ایاب‌وذهاب (خوشرو)", "bus")
        fc = QFormLayout()
        self.price = QDoubleSpinBox()
        self.price.setDecimals(0)
        self.price.setRange(0, 1e10)
        self.price.setSingleStep(500_000)
        self.price.setGroupSeparatorShown(True)
        self.price.setSuffix(" ریال")
        self.price.setValue(ps.service_price())
        fc.addRow("قیمت هر سرویس", self.price)
        c.lay.addLayout(fc)
        rule = QLabel("هر ۵ نفر حاضر در روز = ۱ سرویس؛ اضافه بر مضرب ۵ هم ۱ سرویس (۶ نفر = ۲ سرویس). "
                      "با «ذخیره تنظیمات» پایین ذخیره می‌شود.")
        rule.setObjectName("Muted")
        rule.setWordWrap(True)
        c.lay.addWidget(rule)
        lay.addWidget(c)
        b = Card("به‌روزرسانی از گیت‌هاب", "github")
        f = QFormLayout()
        self.repo = QLineEdit(settings_service.get("update_repo", config.UPDATE_REPO) or "")
        self.repo.setPlaceholderText("owner/repo  مثلاً  ali/pile-compile")
        self.repo.setLayoutDirection(Qt.LeftToRight)
        f.addRow("مخزن (Releases)", self.repo)
        b.lay.addLayout(f)
        note = QLabel("هنگام باز شدن برنامه، آخرین Release این مخزن بررسی می‌شود؛ اگر نسخه جدیدتر باشد، "
                      "بعد از تأیید شما دانلود و جایگزین می‌شود. اطلاعات (pile-compile.db) دست نمی‌خورد و قبلش پشتیبان گرفته می‌شود.")
        note.setObjectName("Muted")
        note.setWordWrap(True)
        b.lay.addWidget(note)
        h2 = QHBoxLayout()
        save = button("ذخیره تنظیمات", "content-save", "Primary")
        save.clicked.connect(self.save)
        chk = button("بررسی الان", "update")
        chk.clicked.connect(lambda: self.window().check_updates(manual=True))
        h2.addWidget(save)
        h2.addWidget(chk)
        h2.addStretch()
        b.lay.addLayout(h2)
        lay.addWidget(b)
        v = QLabel(fa(f"{config.APP_NAME} نسخه {config.APP_VERSION}  ·  تک‌کاربره، آفلاین"))
        v.setObjectName("Muted")
        lay.addWidget(v)
        lay.addStretch()

    def save(self):
        settings_service.set_value("update_repo", self.repo.text().strip().strip("/"))
        settings_service.set_value("service_price", int(self.price.value()))
        toast(self, "ذخیره شد ✓")

    def refresh(self):
        pass
