"""Every page can be printed from the top-bar print button (dialog faked, output to PDF)."""
import os

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")


def test_print_every_page(db, monkeypatch):
    from PySide6.QtPrintSupport import QPrinter
    from PySide6.QtWidgets import QApplication, QDialog
    app = QApplication.instance() or QApplication([])
    from app.ui import widgets
    from app.ui.main_window import MainWindow
    out = []

    class FakeDialog:
        def __init__(self, printer, parent):
            printer.setOutputFormat(QPrinter.PdfFormat)
            printer.setOutputFileName(str(db / f"page{len(out)}.pdf"))
            out.append(printer.outputFileName())

        def exec(self):
            return QDialog.Accepted

    monkeypatch.setattr("PySide6.QtPrintSupport.QPrintDialog", FakeDialog)
    win = MainWindow()
    win.show()
    for row, e in enumerate(win.entries):
        if isinstance(e, str):
            continue
        win.nav.setCurrentRow(row)
        app.processEvents()
        widgets.print_page(win.stack.currentWidget())
    assert out and all(os.path.getsize(f) > 0 for f in out)
    win.close()
