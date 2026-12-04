"""Reusable widgets: cards, KPI tiles, searchable tables with Excel export, Jalali date field, toasts."""
from datetime import date, datetime, timedelta
from pathlib import Path

import jdatetime
from PySide6.QtGui import QColor
from PySide6.QtCore import (QAbstractTableModel, QEasingCurve, QVariantAnimation, QModelIndex, QSortFilterProxyModel, Qt, QTimer, Signal)
from PySide6.QtWidgets import (QApplication, QComboBox, QFileDialog, QFrame, QGraphicsDropShadowEffect, QHBoxLayout, QHeaderView, QLabel, QLineEdit,
                               QMessageBox, QPushButton, QSpinBox, QStackedLayout, QTableView, QVBoxLayout, QWidget)

from app.core import config
from app.ui import theme
from app.utils.formatting import num
from app.utils.jalali import MONTHS, fa, parse_jalali, to_jalali_str


# ---------------------------------------------------------------- messages
def error(parent, text: str, title: str = "خطا"):
    QMessageBox.critical(parent, title, str(text))


def confirm(parent, text: str, title: str = "تأیید") -> bool:
    box = QMessageBox(QMessageBox.Question, title, text, QMessageBox.Yes | QMessageBox.No, parent)
    box.button(QMessageBox.Yes).setText("بله")
    box.button(QMessageBox.No).setText("خیر")
    box.setDefaultButton(QMessageBox.No)
    return box.exec() == QMessageBox.Yes


def button(text: str, icon_name: str | None = None, kind: str = "", tip: str = "") -> QPushButton:
    b = QPushButton(text)
    if icon_name:
        b.setIcon(theme.icon(icon_name, theme.colors()["accent_text"] if kind == "Primary" else None))
    if kind:
        b.setObjectName(kind)
    if tip:
        b.setToolTip(tip)
    b.setCursor(Qt.PointingHandCursor)
    return b


class Card(QFrame):
    def __init__(self, title: str | None = None, icon_name: str | None = None):
        super().__init__()
        self.setObjectName("Card")
        self.lay = QVBoxLayout(self)
        self.lay.setContentsMargins(18, 16, 18, 16)
        self.lay.setSpacing(10)
        if title:
            h = QHBoxLayout()
            if icon_name:
                ic = QLabel()
                ic.setPixmap(theme.icon(icon_name, theme.colors()["accent"]).pixmap(20, 20))
                h.addWidget(ic)
            t = QLabel(title)
            t.setObjectName("SectionTitle")
            h.addWidget(t)
            h.addStretch()
            self.header = h
            self.lay.addLayout(h)


class KpiCard(QFrame):
    def __init__(self, title: str, icon_name: str, color: str, hint: str = ""):
        super().__init__()
        self.setObjectName("Card")
        self.setMinimumHeight(118)
        lay = QHBoxLayout(self)
        lay.setContentsMargins(18, 14, 18, 14)
        badge = QLabel()
        badge.setFixedSize(52, 52)
        badge.setAlignment(Qt.AlignCenter)
        c = QColor(color)  # Qt reads 8-digit hex as #AARRGGBB, so build the tint with rgba()
        badge.setStyleSheet(f"background: rgba({c.red()},{c.green()},{c.blue()},40); border-radius: 14px;")
        badge.setPixmap(theme.icon(icon_name, color).pixmap(28, 28))
        col = QVBoxLayout()
        col.setSpacing(2)
        self.t = QLabel(title)
        self.t.setObjectName("KpiTitle")
        self.v = QLabel("—")
        self.v.setObjectName("KpiValue")
        self.h = QLabel(hint)
        self.h.setObjectName("KpiHint")
        for w in (self.t, self.v, self.h):
            col.addWidget(w)
        lay.addLayout(col, 1)
        lay.addWidget(badge, 0, Qt.AlignTop)
        stripe = QFrame(self)
        stripe.setStyleSheet(f"background: {color}; border-radius: 2px;")
        stripe.setGeometry(0, 18, 4, 40)  # accent tick on the card's edge
        self._stripe = stripe
        sh = QGraphicsDropShadowEffect(self)
        sh.setBlurRadius(28)
        sh.setOffset(0, 6)
        sh.setColor(QColor(0, 0, 0, 70))
        self.setGraphicsEffect(sh)
        self._anim = None

    def resizeEvent(self, e):
        super().resizeEvent(e)
        self._stripe.move(self.width() - 4 if self.layoutDirection() == Qt.RightToLeft else 0, 18)

    def set(self, value, hint: str | None = None):
        if hint is not None:
            self.h.setText(hint)
        if not isinstance(value, (int, float)):
            self.v.setText(str(value))
            return
        self._anim = QVariantAnimation(self)  # count up: numbers "roll" into place
        self._anim.setStartValue(0.0)
        self._anim.setEndValue(float(value))
        self._anim.setDuration(700)
        self._anim.setEasingCurve(QEasingCurve.OutCubic)
        self._anim.valueChanged.connect(lambda v: self.v.setText(num(round(v))))
        self._anim.finished.connect(lambda: self.v.setText(num(value)))
        self._anim.start()


class EmptyState(QWidget):
    def __init__(self, icon_name: str, title: str, text: str):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.addStretch()
        ic = QLabel()
        ic.setAlignment(Qt.AlignCenter)
        ic.setPixmap(theme.icon(icon_name, theme.colors()["muted"]).pixmap(72, 72))
        t = QLabel(title)
        t.setObjectName("EmptyTitle")
        t.setAlignment(Qt.AlignCenter)
        d = QLabel(text)
        d.setObjectName("Muted")
        d.setAlignment(Qt.AlignCenter)
        d.setWordWrap(True)
        for w in (ic, t, d):
            lay.addWidget(w)
        lay.addStretch()


# ---------------------------------------------------------------- table
class Col:
    """kind: text | date | datetime | num | money | nid (text kept with leading zeros) | bool"""

    def __init__(self, key: str, title: str, kind: str = "text", total: bool = False, width: int | None = None,
                 edit: bool = False):
        self.key, self.title, self.kind, self.total, self.width, self.edit = key, title, kind, total, width, edit


class DictModel(QAbstractTableModel):
    def __init__(self, cols: list[Col]):
        super().__init__()
        self.cols, self.rows = cols, []
        self.on_edit = None  # (row, key, typed text) -> fields to update on the row; raises ValueError to refuse

    def set_rows(self, rows: list[dict]):
        self.beginResetModel()
        self.rows = rows
        self.endResetModel()

    def rowCount(self, parent=QModelIndex()):
        return 0 if parent.isValid() else len(self.rows)

    def columnCount(self, parent=QModelIndex()):
        return len(self.cols)

    def headerData(self, section, orientation, role=Qt.DisplayRole):
        if role == Qt.DisplayRole:
            return self.cols[section].title if orientation == Qt.Horizontal else fa(section + 1)
        return None

    def display(self, c: Col, v) -> str:
        if v is None or v == "":
            return ""
        if c.kind == "date":
            return fa(to_jalali_str(v))
        if c.kind == "datetime":
            return fa(to_jalali_str(v, True))
        if c.kind in ("num", "money"):
            return num(v, 0 if float(v) == int(v) else 1)
        if c.kind == "bool":
            return "✔" if v else "✖"
        if c.kind == "nid":
            return fa(v)
        return str(v)

    def flags(self, index):
        f = super().flags(index)
        return f | Qt.ItemIsEditable if self.on_edit and self.cols[index.column()].edit else f

    def setData(self, index, value, role=Qt.EditRole):
        """Typed into a cell: the page saves it, then only this row is updated (cursor and scroll stay put)."""
        if role != Qt.EditRole or not self.on_edit:
            return False
        row, c = self.rows[index.row()], self.cols[index.column()]
        if str(value).strip() == str(row.get(c.key) if row.get(c.key) is not None else ""):
            return False
        try:
            row.update(self.on_edit(row, c.key, str(value)) or {})
        except ValueError as e:
            error(QApplication.activeWindow(), e)
            return False
        self.dataChanged.emit(self.index(index.row(), 0), self.index(index.row(), len(self.cols) - 1))
        return True

    def data(self, index, role=Qt.DisplayRole):
        row, c = self.rows[index.row()], self.cols[index.column()]
        v = row.get(c.key)
        if role == Qt.DisplayRole:
            return self.display(c, v)
        if role == Qt.EditRole:
            return "" if v is None else (int(v) if isinstance(v, float) and v == int(v) else v)
        if role == Qt.UserRole:  # sort / filter key
            return v if isinstance(v, (int, float)) else (v.isoformat() if hasattr(v, "isoformat") else str(v or ""))
        if role == Qt.TextAlignmentRole:
            return int(Qt.AlignCenter) if c.kind in ("num", "money", "date", "datetime", "nid", "bool") else int(Qt.AlignVCenter | Qt.AlignRight)
        if role == Qt.ForegroundRole:
            if row.get("_color"):
                return theme.qcolor(row["_color"])
            if c.kind == "bool":
                return theme.qcolor("good" if v else "bad")
        if role == Qt.DecorationRole and row.get("_avatar") and c.key == row.get("_avatar_col", "name"):
            return theme.avatar(row["_avatar"], 13)
        if role == Qt.ToolTipRole and row.get("_tip"):
            return row["_tip"]
        return None


class Proxy(QSortFilterProxyModel):
    def __init__(self):
        super().__init__()
        self.setSortRole(Qt.UserRole)
        self.setFilterCaseSensitivity(Qt.CaseInsensitive)
        self.needle = ""

    def set_needle(self, s: str):
        from app.utils.jalali import en_digits
        from app.utils.validators import name_key
        self.needle = name_key(en_digits(s))
        self.invalidate()

    def filterAcceptsRow(self, r, parent):
        if not self.needle:
            return True
        from app.utils.validators import name_key
        m = self.sourceModel()
        return any(self.needle in name_key(str(m.data(m.index(r, c), Qt.UserRole)))
                   or self.needle in name_key(str(m.data(m.index(r, c), Qt.DisplayRole) or "")).translate(
                       str.maketrans("۰۱۲۳۴۵۶۷۸۹", "0123456789"))
                   for c in range(m.columnCount()))

    def lessThan(self, a, b):
        x, y = a.data(Qt.UserRole), b.data(Qt.UserRole)
        try:
            return x < y
        except TypeError:
            return str(x) < str(y)


class DataTable(QWidget):
    """Search + sortable table + row count + totals + «خروجی اکسل» + empty state."""
    activated = Signal(dict)

    def __init__(self, cols: list[Col], export_title: str, empty=("table-off", "داده‌ای نیست", ""), search=True):
        super().__init__()
        self.cols, self.export_title = cols, export_title
        self.model, self.proxy = DictModel(cols), Proxy()
        self.proxy.setSourceModel(self.model)
        lay = QVBoxLayout(self)
        lay.setContentsMargins(0, 0, 0, 0)
        bar = QHBoxLayout()
        self.search = QLineEdit()
        self.search.setPlaceholderText("جستجو…")
        self.search.addAction(theme.icon("magnify", theme.colors()["muted"]), QLineEdit.LeadingPosition)
        self.search.setClearButtonEnabled(True)
        self.search.textChanged.connect(self._filter)
        self.search.setVisible(search)
        self.count = QLabel()
        self.count.setObjectName("Muted")
        self.export_btn = button("خروجی اکسل", "microsoft-excel")
        self.export_btn.clicked.connect(self.export)
        self.pdf_btn = button("PDF", "file-pdf-box")
        self.pdf_btn.clicked.connect(self.export_pdf)
        self.toolbar = bar
        bar.addWidget(self.search, 1)
        bar.addWidget(self.count)
        bar.addWidget(self.pdf_btn)
        bar.addWidget(self.export_btn)
        lay.addLayout(bar)
        self.view = QTableView()
        self.view.setModel(self.proxy)
        self.view.setSortingEnabled(True)
        self.view.horizontalHeader().setSortIndicator(-1, Qt.AscendingOrder)  # keep the service's order until clicked
        self.view.setAlternatingRowColors(True)
        self.view.setSelectionBehavior(QTableView.SelectRows)
        self.view.setSelectionMode(QTableView.SingleSelection)
        self.view.setEditTriggers(QTableView.NoEditTriggers)
        self.view.verticalHeader().setDefaultSectionSize(36)
        self.view.verticalHeader().setVisible(False)
        self.view.horizontalHeader().setSectionResizeMode(QHeaderView.Interactive)
        self.view.horizontalHeader().setStretchLastSection(True)
        self.view.doubleClicked.connect(lambda i: self.activated.emit(self.current())
                                        if self.current() and not (self.model.on_edit and self.cols[i.column()].edit) else None)
        self.stack = QStackedLayout()
        self.stack.addWidget(self.view)
        self.stack.addWidget(EmptyState(*empty))
        lay.addLayout(self.stack, 1)
        self.totals = QLabel()
        self.totals.setObjectName("Muted")
        self.totals.setWordWrap(True)
        lay.addWidget(self.totals)

    def set_rows(self, rows: list[dict]):
        self.model.set_rows(rows)
        self.stack.setCurrentIndex(0 if rows else 1)
        self.view.resizeColumnsToContents()
        for i, c in enumerate(self.cols):
            if c.width:
                self.view.setColumnWidth(i, c.width)
            elif self.view.columnWidth(i) > 320:
                self.view.setColumnWidth(i, 320)
        self._filter(self.search.text())

    def _filter(self, text):
        self.proxy.set_needle(text)
        n, total = self.proxy.rowCount(), self.model.rowCount()
        self.count.setText(fa(f"{n} ردیف" if n == total else f"{n} از {total} ردیف"))
        tot = [c for c in self.cols if c.total]
        if tot:
            rows = self.visible_rows()
            self.totals.setText("   ".join(f"جمع {c.title}: {num(sum((r.get(c.key) or 0) for r in rows))}" for c in tot))

    def visible_rows(self) -> list[dict]:
        return [self.model.rows[self.proxy.mapToSource(self.proxy.index(i, 0)).row()] for i in range(self.proxy.rowCount())]

    def editable(self, on_edit):
        """Click a cell of an edit=True column and type: on_edit(row, key, text) saves it (see DictModel.setData)."""
        self.model.on_edit = on_edit
        self.view.setSelectionBehavior(QTableView.SelectItems)
        self.view.setEditTriggers(QTableView.CurrentChanged | QTableView.SelectedClicked | QTableView.DoubleClicked
                                  | QTableView.EditKeyPressed | QTableView.AnyKeyPressed)

    def current(self) -> dict | None:
        idx = self.view.currentIndex()
        return self.model.rows[self.proxy.mapToSource(idx).row()] if idx.isValid() else None

    def export(self):
        from app.utils.excel import export_table
        default = config.exports_dir() / f"{self.export_title}-{jdatetime.date.today().strftime('%Y-%m-%d')}.xlsx"
        path, _ = QFileDialog.getSaveFileName(self, "ذخیره خروجی اکسل", str(default), "Excel (*.xlsx)")
        if not path:
            return
        rows = self.visible_rows()
        try:
            export_table(Path(path), self.export_title, [c.title for c in self.cols],
                         [[r.get(c.key) for c in self.cols] for r in rows],
                         filters=f"جستجو: {self.search.text()}" if self.search.text() else "",
                         total_cols={i for i, c in enumerate(self.cols) if c.total},
                         text_cols={i for i, c in enumerate(self.cols) if c.kind == "nid"})
            toast(self, "فایل اکسل ذخیره شد ✓")
        except OSError as e:
            error(self, f"ذخیره نشد (فایل باز است؟):\n{e}")

    def pdf_spec(self) -> tuple:
        """(title, headers, rows, total, sub) of what is on screen, for PDF and print."""
        rows = self.visible_rows()
        totals = {c.key: sum((r.get(c.key) or 0) for r in rows) for c in self.cols if c.total}
        return (self.export_title, [c.title for c in self.cols],
                [[self.model.display(c, r.get(c.key)) for c in self.cols] for r in rows],
                [self.model.display(c, totals[c.key]) if c.key in totals else ("جمع" if i == 0 else "")
                 for i, c in enumerate(self.cols)] if totals and rows else None,
                f"جستجو: {self.search.text()}" if self.search.text() else "")

    def export_pdf(self):
        default = config.exports_dir() / f"{self.export_title}-{jdatetime.date.today().strftime('%Y-%m-%d')}.pdf"
        path, _ = QFileDialog.getSaveFileName(self, "ذخیره PDF", str(default), "PDF (*.pdf)")
        if not path:
            return
        try:
            write_pdf(Path(path), *self.pdf_spec())
            toast(self, "فایل PDF ذخیره شد ✓")
        except OSError as e:
            error(self, f"ذخیره نشد (فایل باز است؟):\n{e}")


def table_html(title: str, headers: list[str], rows: list[list[str]], total: list[str] | None = None,
               sub: str = "") -> str:
    import html
    e = lambda v: html.escape(str(v if v is not None else ""))  # noqa: E731
    head = "".join(f"<th>{e(h)}</th>" for h in headers)
    body = "".join("<tr>" + "".join(f"<td>{e(v)}</td>" for v in r) + "</tr>" for r in rows)
    if total:
        body += "<tr style='font-weight:bold;background:#F3F4F6'>" + "".join(f"<td>{e(v)}</td>" for v in total) + "</tr>"
    stamp = jdatetime.datetime.now().strftime("%Y/%m/%d %H:%M")
    return (f"<h2 style='color:#B45309'>{e(title)}</h2>"
            f"<p style='color:#6B7280'>{e(config.APP_NAME)} · {fa(stamp)} {e(sub)}</p>"
            f"<table dir='rtl' border='1' cellspacing='0' cellpadding='4' width='100%' style='border-color:#D1D5DB'>"
            f"<tr style='background:#1F2937;color:white'>{head}</tr>{body}</table>")


def tables_doc(specs: list[tuple]):
    """QTextDocument with the company logo and one table per spec (see DataTable.pdf_spec)."""
    from PySide6.QtGui import QFont, QTextDocument
    doc = QTextDocument()
    doc.setDefaultFont(QFont("Vazirmatn", 8))
    logo = ""
    if config.LOGO.exists():  # company logo on every PDF the app makes
        from PySide6.QtCore import QUrl
        from PySide6.QtGui import QImage
        doc.addResource(QTextDocument.ImageResource, QUrl("logo"), QImage(str(config.LOGO)))
        logo = "<img src='logo' height='48'><br>"
    doc.setHtml(f"<div dir='rtl'>{logo}{'<br>'.join(table_html(*s) for s in specs)}</div>")
    return doc


def write_pdf(path: Path, title: str, headers: list[str], rows: list[list[str]], total: list[str] | None = None,
              sub: str = "") -> Path:
    """A4 landscape RTL table through Qt's own PDF writer (no extra dependency)."""
    from PySide6.QtGui import QPageLayout, QPageSize, QPdfWriter
    doc = tables_doc([(title, headers, rows, total, sub)])
    w = QPdfWriter(str(path))
    w.setPageSize(QPageSize(QPageSize.A4))
    w.setPageOrientation(QPageLayout.Landscape)
    w.setResolution(120)
    w.setTitle(title)
    doc.setPageSize(w.pageLayout().paintRectPixels(w.resolution()).size().toSizeF())
    doc.print_(w)
    return path


def print_page(page: QWidget):
    """Print the open page: its own pdf_spec(), else its visible tables, else its report view, else a picture of it."""
    from PySide6.QtGui import QPageLayout, QPainter
    from PySide6.QtPrintSupport import QPrintDialog, QPrinter
    from PySide6.QtWidgets import QDialog, QTextBrowser
    shown = lambda cls: [w for w in page.findChildren(cls) if w.isVisible()]  # noqa: E731
    doc = None
    if hasattr(page, "pdf_spec"):
        doc = tables_doc([page.pdf_spec()])
    elif tables := shown(DataTable):
        doc = tables_doc([t.pdf_spec() for t in tables])
    elif views := shown(QTextBrowser):
        doc = views[0].document().clone()
    printer = QPrinter(QPrinter.HighResolution)
    printer.setPageOrientation(QPageLayout.Portrait if getattr(page, "print_portrait", False) else QPageLayout.Landscape)
    printer.setDocName(getattr(page, "title", config.APP_NAME))
    if QPrintDialog(printer, page).exec() != QDialog.Accepted:
        return
    if doc is not None:
        doc.print_(printer)
        return
    pm = page.grab()  # charts and forms: print what is on screen, scaled to fit the paper
    p = QPainter(printer)
    r = p.viewport()
    size = pm.size().scaled(r.size(), Qt.KeepAspectRatio)
    p.setViewport(r.x(), r.y(), size.width(), size.height())
    p.setWindow(pm.rect())
    p.drawPixmap(0, 0, pm)
    p.end()


# ---------------------------------------------------------------- inputs
class JalaliDateEdit(QLineEdit):
    """Type ۱۴۰۵/۰۸/۰۱ (Persian or Latin digits). ↑/↓ change the day. Empty allowed if optional."""
    changed = Signal()

    def __init__(self, value: date | None = None, optional: bool = False):
        super().__init__()
        self.optional = optional
        self.setPlaceholderText("۱۴۰۵/۰۸/۰۱")
        self.setAlignment(Qt.AlignCenter)
        self.setMaximumWidth(150)
        self.setToolTip("تاریخ شمسی؛ با کلیدهای ↑ و ↓ روز را تغییر دهید")
        self.textChanged.connect(self._check)
        self.set_date(value if value or optional else date.today())

    def _check(self):
        ok = True
        try:
            d = parse_jalali(self.text())
            ok = d is not None or self.optional
        except ValueError:
            ok = False
        self.setProperty("invalid", not ok)
        self.style().unpolish(self)
        self.style().polish(self)
        if ok:
            self.changed.emit()

    def set_date(self, d: date | None):
        self.setText(fa(to_jalali_str(d)) if d else "")

    def date(self) -> date | None:
        """Raises ValueError with a Persian message when invalid."""
        d = parse_jalali(self.text())
        if d is None and not self.optional:
            raise ValueError("تاریخ را وارد کنید")
        return d

    def keyPressEvent(self, e):
        if e.key() in (Qt.Key_Up, Qt.Key_Down):
            try:
                d = parse_jalali(self.text()) or date.today()
                self.set_date(d + timedelta(days=1 if e.key() == Qt.Key_Up else -1))
            except ValueError:
                pass
            return
        super().keyPressEvent(e)


class MonthPicker(QWidget):
    changed = Signal()

    def __init__(self):
        super().__init__()
        lay = QHBoxLayout(self)
        lay.setContentsMargins(0, 0, 0, 0)
        today = jdatetime.date.today()
        self.month = QComboBox()
        self.month.addItems(MONTHS)
        self.month.setCurrentIndex(today.month - 1)
        self.year = QSpinBox()
        self.year.setRange(1390, 1499)
        self.year.setValue(today.year)
        lay.addWidget(self.month)
        lay.addWidget(self.year)
        self.month.currentIndexChanged.connect(self.changed)
        self.year.valueChanged.connect(self.changed)

    def value(self) -> tuple[int, int]:
        return self.year.value(), self.month.currentIndex() + 1

    def set_value(self, y: int, m: int):
        self.year.setValue(y)
        self.month.setCurrentIndex(m - 1)


def combo(items: list[tuple[str, object]], none_text: str | None = None) -> QComboBox:
    cb = QComboBox()
    if none_text is not None:
        cb.addItem(none_text, None)
    for text, data in items:
        cb.addItem(text, data)
    return cb


def set_combo(cb: QComboBox, data):
    i = cb.findData(data)
    cb.setCurrentIndex(max(i, 0))


# ---------------------------------------------------------------- toast
def toast(widget: QWidget, text: str, ms: int = 2600):
    win = widget.window()
    lab = QLabel(text, win)
    lab.setObjectName("Toast")
    lab.adjustSize()
    lab.move((win.width() - lab.width()) // 2, win.height() - lab.height() - 36)
    lab.show()
    lab.raise_()
    QTimer.singleShot(ms, lab.deleteLater)


def now_str() -> str:
    return fa(datetime.now().strftime("%H:%M"))
