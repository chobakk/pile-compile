"""PILE COMPILE entry point.
Hidden flags for checking a build: --screenshot <png> [page index] saves a window capture and exits; --selftest exits 0 if
the DB opens and every page's code loads."""
import logging
import sys

from PySide6.QtCore import Qt, QTimer
from PySide6.QtWidgets import QApplication, QMessageBox

from app.core import config
from app.core.logging_config import setup_logging


def _splash(theme):
    """Branded start screen while the database opens."""
    from PySide6.QtCore import QRectF
    from PySide6.QtGui import QColor, QFont, QLinearGradient, QPainter, QPixmap
    from PySide6.QtWidgets import QSplashScreen
    pm = QPixmap(560, 320)
    p = QPainter(pm)
    p.setRenderHint(QPainter.Antialiasing)
    g = QLinearGradient(0, 0, 560, 320)
    g.setColorAt(0, QColor("#0B1220"))
    g.setColorAt(1, QColor("#1C2A47"))
    p.fillRect(pm.rect(), g)
    a = QLinearGradient(0, 0, 560, 0)
    a.setColorAt(0, QColor("#E11D48"))
    a.setColorAt(1, QColor("#F5A524"))
    p.fillRect(QRectF(0, 312, 560, 8), a)
    p.drawPixmap(236, 34, QPixmap(str(config.ICON)).scaled(88, 88, Qt.KeepAspectRatio, Qt.SmoothTransformation))
    f = QFont("Vazirmatn", 26)
    f.setBold(True)
    p.setFont(f)
    p.setPen(QColor("#F5A524"))
    p.drawText(QRectF(0, 140, 560, 50), Qt.AlignCenter, config.APP_NAME)
    p.setFont(QFont("Vazirmatn", 11))
    p.setPen(QColor("#B8C2D8"))
    p.drawText(QRectF(0, 192, 560, 30), Qt.AlignCenter, "سامانه مدیریت تولید شمع بتنی · محمودیان")
    p.setPen(QColor("#5E6B85"))
    p.drawText(QRectF(0, 250, 560, 30), Qt.AlignCenter, f"نسخه {config.APP_VERSION} · در حال باز کردن اطلاعات…")
    p.end()
    s = QSplashScreen(pm)
    s.show()
    QApplication.processEvents()
    return s


def main() -> int:
    app = QApplication(sys.argv)
    app.setApplicationName(config.APP_NAME)
    app.setLayoutDirection(Qt.RightToLeft)
    from PySide6.QtGui import QIcon
    app.setWindowIcon(QIcon(str(config.ICON)))
    from app.ui import theme
    app.setFont(theme.app_font(theme.load_fonts()))
    splash = _splash(theme) if "--screenshot" not in sys.argv and "--selftest" not in sys.argv else None
    try:
        config.ensure_dirs()
        setup_logging()
        from app.core.database import init_database
        init_database()
    except Exception as e:  # noqa: BLE001 - every startup failure gets a readable Persian message
        logging.getLogger("pile").exception("startup failed")
        QMessageBox.critical(None, "خطا در اجرای برنامه", f"برنامه نتوانست اطلاعات را باز کند:\n\n{e}\n\n"
                             f"پوشه: {config.data_dir()}")
        return 1
    if "--selftest" in sys.argv:  # also loads every page's code: a syntax error must fail the check, not the user
        from app.ui.main_window import _pages
        _pages()
        return 0
    from app.services import backup_service
    try:
        backup_service.auto_backup_if_due()
    except Exception:  # noqa: BLE001 - a failed auto backup must not block work; it is logged
        logging.getLogger("pile").exception("auto backup failed")
    from app.services import update_service
    if config.FROZEN and not update_service.pending():  # startup check: a newer release is downloaded before opening
        try:
            if splash:
                splash.showMessage("در حال بررسی به‌روزرسانی…", Qt.AlignBottom | Qt.AlignHCenter, Qt.white)
                QApplication.processEvents()
            r = update_service.check(timeout=15)  # shorter: the splash waits on it
            if r:
                if splash:
                    splash.showMessage(f"در حال دانلود نسخه {r['version']}…", Qt.AlignBottom | Qt.AlignHCenter, Qt.white)
                    QApplication.processEvents()
                update_service.download(r["url"])
        except Exception:  # noqa: BLE001 - offline or a failed download: just open the current version
            logging.getLogger("pile").warning("startup update check skipped", exc_info=True)
    if update_service.pending():  # a new version is waiting: install it before opening (it restarts by itself)
        try:
            update_service.install_and_restart()
            return 0
        except Exception:  # noqa: BLE001 - a failed install leaves the current exe working
            logging.getLogger("pile").exception("update install failed")
    from app.ui.main_window import MainWindow
    win = MainWindow()
    win.show()
    if splash:
        splash.finish(win)
    if "--screenshot" not in sys.argv:
        win.watch_updates()  # startup already checked; then GitHub every hour in the background
    if "--screenshot" in sys.argv:
        i = sys.argv.index("--screenshot")
        out = sys.argv[i + 1]
        page = int(sys.argv[i + 2]) if len(sys.argv) > i + 2 and sys.argv[i + 2].isdigit() else 0
        win.nav.setCurrentRow(page)
        QTimer.singleShot(1500, lambda: (win.grab().save(out), app.quit()))
    return app.exec()


if __name__ == "__main__":
    sys.exit(main())
