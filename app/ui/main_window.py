"""Main window: sidebar navigation (RTL), top bar with Jalali date, clock and theme toggle, lazily built pages."""
import logging

from PySide6.QtCore import QSize, Qt, QTimer
from PySide6.QtGui import QColor, QPixmap
from PySide6.QtWidgets import (QApplication, QFrame, QHBoxLayout, QLabel, QListWidget, QListWidgetItem, QMainWindow,
                               QPushButton, QStackedWidget, QVBoxLayout, QWidget)

from app.core import config
from app.services import settings_service
from app.ui import theme
from app.ui.widgets import now_str, print_page
from app.utils.jalali import today_jalali_long


def _pages():
    from app.ui.pages.attendance import AdvancesPage, AttendancePage, DailyFormPage, PayDayPage, PayrollPage
    from app.ui.pages.checks import ChecksPage
    from app.ui.pages.dashboard import DashboardPage
    from app.ui.pages.employees import ContractorsPage, EmployeesPage
    from app.ui.pages.importer import ImporterPage
    from app.ui.pages.prices import PricesPage
    from app.ui.pages.project import ProjectControlPage
    from app.ui.pages.production import PieceworkPage, ProductionPage
    from app.ui.pages.system import AuditPage, BackupPage, SettingsPage
    # (icon, colour, page) — a str entry is a section title in the menu
    return [("view-dashboard-variant", "#F5A524", DashboardPage),
            ("chart-timeline-variant", "#F43F5E", ProjectControlPage),
            "تولید و نیرو",
            ("pillar", "#F97316", ProductionPage), ("calendar-check", "#22C55E", AttendancePage),
            ("file-document-outline", "#60A5FA", DailyFormPage),
            ("hammer-wrench", "#38BDF8", PieceworkPage), ("account-hard-hat", "#A78BFA", EmployeesPage),
            ("domain", "#2DD4BF", ContractorsPage),
            "مالی",
            ("cash-multiple", "#FACC15", PayrollPage), ("cash-check", "#22C55E", PayDayPage), ("cash-fast", "#FB7185", AdvancesPage),
            ("tag-multiple", "#34D399", PricesPage),
            "داده و سیستم",
            ("database-import", "#38BDF8", ImporterPage), ("shield-check", "#F43F5E", ChecksPage), ("backup-restore", "#22C55E", BackupPage),
            ("history", "#A78BFA", AuditPage), ("cog", "#94A3B8", SettingsPage)]


class MainWindow(QMainWindow):
    def __init__(self):
        super().__init__()
        self.setWindowTitle(f"{config.APP_NAME} — سامانه مدیریت تولید شمع بتنی")
        self.resize(1440, 900)
        self.setMinimumSize(1100, 700)
        self.dark = settings_service.get("ui_dark", False) is True  # light by default
        root = QWidget()
        self.setCentralWidget(root)
        h = QHBoxLayout(root)
        h.setContentsMargins(0, 0, 0, 0)
        h.setSpacing(0)

        side = QFrame()
        side.setObjectName("Sidebar")
        side.setFixedWidth(250)
        sv = QVBoxLayout(side)
        sv.setContentsMargins(0, 22, 0, 16)
        brand = QHBoxLayout()
        brand.setContentsMargins(22, 0, 22, 0)
        logo = QLabel()
        logo.setPixmap(QPixmap(str(config.ICON)).scaled(38, 38, Qt.KeepAspectRatio, Qt.SmoothTransformation))
        names = QVBoxLayout()
        names.setSpacing(0)
        b1, b2 = QLabel(config.APP_NAME), QLabel("تولید شمع بتنی · محمودیان")
        b1.setObjectName("Brand")
        b2.setObjectName("BrandSub")
        names.addWidget(b1)
        names.addWidget(b2)
        brand.addWidget(logo)
        brand.addLayout(names, 1)
        sv.addLayout(brand)
        sv.addSpacing(22)
        self.nav = QListWidget()
        self.nav.setObjectName("NavList")
        self.nav.setIconSize(QSize(20, 20))
        self.nav.setCursor(Qt.PointingHandCursor)
        sv.addWidget(self.nav, 1)
        ver = QLabel(f"v{config.APP_VERSION} · آفلاین")
        ver.setObjectName("BrandSub")
        ver.setAlignment(Qt.AlignCenter)
        sv.addWidget(ver)
        h.addWidget(side)

        main = QVBoxLayout()
        main.setSpacing(0)
        top = QFrame()
        top.setObjectName("TopBar")
        top.setFixedHeight(74)
        th = QHBoxLayout(top)
        th.setContentsMargins(24, 10, 24, 10)
        self.badge = QLabel()
        self.badge.setObjectName("PageBadge")
        self.badge.setFixedSize(48, 48)
        self.badge.setAlignment(Qt.AlignCenter)
        th.addWidget(self.badge)
        th.addSpacing(12)
        tv = QVBoxLayout()
        tv.setSpacing(0)
        self.page_title, self.page_sub = QLabel(), QLabel()
        self.page_title.setObjectName("PageTitle")
        self.page_sub.setObjectName("PageSub")
        tv.addWidget(self.page_title)
        tv.addWidget(self.page_sub)
        th.addLayout(tv, 1)
        self.date_lbl = QLabel(today_jalali_long())
        self.clock = QLabel(now_str())
        self.clock.setObjectName("Clock")
        self.theme_btn = QPushButton()
        self.theme_btn.setObjectName("Ghost")
        self.theme_btn.setToolTip("تم روشن / تیره")
        self.theme_btn.setCursor(Qt.PointingHandCursor)
        self.theme_btn.clicked.connect(self.toggle_theme)
        self.print_btn = QPushButton()
        self.print_btn.setObjectName("Ghost")
        self.print_btn.setToolTip("چاپ این صفحه")
        self.print_btn.setCursor(Qt.PointingHandCursor)
        self.print_btn.clicked.connect(lambda: print_page(self.stack.currentWidget()))
        for w in (self.date_lbl, self.clock, self.print_btn, self.theme_btn):
            th.addWidget(w)
            th.addSpacing(10)
        main.addWidget(top)
        self.stack = QStackedWidget()
        main.addWidget(self.stack, 1)
        h.addLayout(main, 1)

        self.entries = _pages()
        self.built: dict[int, QWidget] = {}
        for e in self.entries:
            if isinstance(e, str):
                sep = QListWidgetItem(e)
                sep.setFlags(Qt.NoItemFlags)
                sep.setForeground(QColor("#5E6B85"))
                f = sep.font()
                f.setPointSize(8)
                f.setBold(True)
                sep.setFont(f)
                sep.setSizeHint(QSize(10, 34))
                self.nav.addItem(sep)
                continue
            self.nav.addItem(QListWidgetItem(e[2].title))
        self.nav.currentRowChanged.connect(self.go)
        timer = QTimer(self)
        timer.timeout.connect(self._tick)
        timer.start(15_000)
        self.apply_theme()
        self.nav.setCurrentRow(0)
        self.nav.setIconSize(QSize(22, 22))

    def check_updates(self, manual: bool = False):
        """Runs off the UI thread so a slow or missing network never freezes the app (it is used offline)."""
        import threading
        from app.services import update_service
        box = {}

        def work():
            try:
                box["r"] = update_service.check()
            except Exception as e:  # noqa: BLE001 - offline is normal; only a manual check reports it
                box["e"] = e
        threading.Thread(target=work, daemon=True).start()
        poll = QTimer(self)

        def done():
            if "r" not in box and "e" not in box:
                return
            poll.stop()
            self._update_result(box, manual)
        poll.timeout.connect(done)
        poll.start(400)

    def _update_result(self, box, manual):
        from app.services import update_service
        from app.ui.widgets import error, toast
        if "e" in box:
            return manual and error(self, f"اتصال به گیت‌هاب ممکن نشد:\n{box['e']}")
        r = box["r"]
        if not r:
            return manual and toast(self, "برنامه به‌روز است ✓" if settings_service.get("update_repo", config.UPDATE_REPO) else
                                    "اول آدرس مخزن را در تنظیمات وارد کنید")
        if manual:
            toast(self, f"نسخه {r['version']} در حال دانلود است؛ خودکار نصب می‌شود")
        import threading

        def get():  # background download; the watcher installs it when it lands
            try:
                update_service.download(r["url"])
            except Exception:  # noqa: BLE001 - a failed download leaves the current exe working; retried next check
                logging.getLogger("pile").exception("update download failed")
        threading.Thread(target=get, daemon=True).start()

    def watch_updates(self):
        """Auto update: every minute, check for a waiting new exe (downloaded or built locally) and install it,
        but never while a dialog is open (that could be unsaved input). Every hour, check GitHub."""
        self._update_ticks = 0

        def tick():
            from app.services import update_service
            self._update_ticks += 1
            if self._update_ticks % 60 == 0:
                self.check_updates()
            if not update_service.pending() or QApplication.activeModalWidget():
                return
            try:
                update_service.install_and_restart()
            except Exception:  # noqa: BLE001 - a failed install leaves the current exe working
                logging.getLogger("pile").exception("update install failed")
                return
            QApplication.quit()
        t = QTimer(self)
        t.timeout.connect(tick)
        t.start(60_000)

    def _tick(self):
        self.clock.setText(now_str())
        self.date_lbl.setText(today_jalali_long())

    def open_page(self, cls_name: str):
        """Quick actions (dashboard buttons) jump to a page by class name."""
        for i, e in enumerate(self.entries):
            if not isinstance(e, str) and e[2].__name__ == cls_name:
                self.nav.setCurrentRow(i)

    def go(self, row: int):
        if row < 0 or isinstance(self.entries[row], str):
            return
        ic, color, cls = self.entries[row]
        if row not in self.built:
            QApplication.setOverrideCursor(Qt.WaitCursor)
            try:
                page = cls()
            finally:
                QApplication.restoreOverrideCursor()
            self.built[row] = page
            self.stack.addWidget(page)
        elif hasattr(self.built[row], "refresh"):
            self.built[row].refresh()
        self.stack.setCurrentWidget(self.built[row])
        self.page_title.setText(cls.title)
        self.page_sub.setText(cls.subtitle)
        c = QColor(color)
        self.badge.setStyleSheet(f"background: rgba({c.red()},{c.green()},{c.blue()},45); border-radius: 14px;")
        self.badge.setPixmap(theme.icon(ic, color).pixmap(28, 28))

    def apply_theme(self):
        QApplication.instance().setStyleSheet(theme.stylesheet(self.dark))
        self.theme_btn.setIcon(theme.icon("white-balance-sunny" if self.dark else "weather-night"))
        self.print_btn.setIcon(theme.icon("printer"))
        for i, e in enumerate(self.entries):
            if not isinstance(e, str):
                self.nav.item(i).setIcon(theme.icon(e[0], e[1], "#1A1203"))

    def toggle_theme(self):
        self.dark = not self.dark
        settings_service.set_value("ui_dark", self.dark)
        self.apply_theme()
        self.data_changed()  # charts and colored cells read the palette when drawn

    def data_changed(self):
        """Rebuild pages after import/restore so nothing shows stale data."""
        cur = self.nav.currentRow()
        for page in self.built.values():
            self.stack.removeWidget(page)
            page.deleteLater()
        self.built.clear()
        self.go(cur)
