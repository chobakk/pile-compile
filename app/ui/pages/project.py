"""کنترل پروژه: «گزارش روزانه گروه اجرایی ساخت شمع» for a chosen day, filled from the daily entries;
one-page PDF per day (and a whole month in one PDF)."""
import html
from datetime import date, timedelta

from PySide6.QtWidgets import (QFileDialog, QGridLayout, QHBoxLayout, QLabel, QPlainTextEdit, QVBoxLayout, QWidget)

from app.core import config
from app.services import project_service as pj
from app.ui.widgets import Card, Col, DataTable, JalaliDateEdit, KpiCard, button, error, toast
from app.utils.formatting import num
from app.utils.jalali import MONTHS, fa, jalali_month_range, to_jalali_str

TITLE = "گزارش روزانه گروه اجرایی  ساخت شمع ( کاروان)"


def _n(v) -> str:
    return "" if v is None else fa(num(v, 0 if float(v) == int(v) else 1))


def day_html(r: dict) -> str:
    """One day laid out like the Excel sheet (A4 landscape), with colour so it reads at a glance.
    Qt lays tables out left-to-right whatever dir says, so cells are written in visual order (the sheet reads
    right-to-left). Colours go on each cell (bgcolor): Qt does not paint row or div backgrounds reliably."""
    e = html.escape
    navy, amber, zebra, today_bg = "#D9D9D9", "#111111", "#F5F5F5", "#E7E7E7"  # white and grey only (user)
    t = "border='1' cellspacing='0' cellpadding='7' width='100%'"

    def cell(v, bg=None, bold=False, align="center", color=None, size=None):
        st = ";".join(x for x in ("font-weight:bold" if bold else "", f"color:{color}" if color else "",
                                  f"font-size:{size}" if size else "") if x)
        return f"<td align='{align}'{f' bgcolor={bg}' if bg else ''}{f' style={chr(39)}{st}{chr(39)}' if st else ''}>{v}</td>"

    def block(title, color, heads, rows):
        out = f"<table {t}><tr>{cell(title, color, True, 'right', None, '12pt').replace('<td', f'<td colspan={len(heads)}', 1)}</tr>"
        out += "<tr>" + "".join(cell(h, navy, True) for h in heads) + "</tr>"
        for i, row in enumerate(rows):
            out += "<tr>" + "".join(cell(v, **({"bg": zebra} if i % 2 else {}) | kw) for v, kw in row) + "</tr>"
        return out + "</table>"

    mach = [[(m["unit"], {}), (_n(m["ready"]), {}), (_n(m["active"]), {"bold": True}), (e(m["name"]), {"align": "right"})]
            for m in r["machines"]]
    staff = [[(_n(x["present"]), {"bold": True}), (_n(x["total"]), {}), (e(x["role"]), {"align": "right"})]
             for x in r["staff"]]
    staff.append([(_n(r["staff_present"]), {"bold": True, "bg": "#D9D9D9"}), (_n(r["staff_total"]), {"bold": True, "bg": "#D9D9D9"}),
                  ("جمع کل", {"bold": True, "bg": "#D9D9D9", "align": "right"})])
    work = [[(w["unit"], {}), (_n(w["total"]), {"bold": True}), (_n(w["today"]), {"bold": True, "bg": today_bg}),
             (_n(w["before"]), {}), (e(w["label"]), {"align": "right"}), (fa(i), {})] for i, w in enumerate(r["work"], 1)]

    base = fa(to_jalali_str(date.fromisoformat(r["plan"]["plan_baseline_date"])))
    col = lambda v: "#111111"  # noqa: E731
    stat = lambda title, v, color="#111111": (f"<td align='center' width='20%'><span style='color:#555555'>{title}</span><br>"  # noqa: E731
                                              f"<span style='font-size:20pt;font-weight:bold;color:{color}'>{_n(v)}</span></td>")
    problems = e(r["problems"] or "—").replace(chr(10), "<br>")
    closed = "" if r["worked"] else "<br><span style='font-size:10pt;color:#444444'>بدون بتن ریزی – در برنامه حساب نشد</span>"
    logo = lambda side: (f"<td width='9%' align='center' bgcolor='white'><img src='logo_{side}' height='64'></td>"  # noqa: E731
                         if r.get(f"logo_{side}") else "")
    return (f"<table {t}><tr>{logo('left')}{cell('تاریخ: <b>' + fa(to_jalali_str(r['day'])) + '</b>', navy, size='14pt')}"
            f"{cell(TITLE + closed, navy, True, size='17pt')}{logo('right')}</tr></table><br>"
            f"<table border='0' cellspacing='0' cellpadding='4' width='100%'><tr>"
            f"<td width='31%' valign='top'>{block('ماشین آلات', '#BFBFBF', ['واحد', 'آماده به کار', 'فعال', 'نام دستگاه'], mach)}</td>"
            f"<td width='22%' valign='top'>{block('نیروی انسانی', '#BFBFBF', ['حضور', 'تعداد کلی', 'شرح نفرات'], staff)}</td>"
            f"<td width='47%' valign='top'>{block('کار های اجرایی', '#BFBFBF', ['واحد', 'مجموع', 'امروز', 'تا دیروز', 'شرح', 'ردیف'], work)}</td>"
            f"</tr></table><br>"
            f"<table {t}><tr>{cell('امار کلی تولید شمع', '#BFBFBF', True, 'right', None, '12pt').replace('<td', '<td colspan=5', 1)}</tr><tr>"
            + stat(f"اختلاف کلی برنامه (از {base})", r["dev_all"], col(r["dev_all"]))
            + stat(f"اختلاف امروز برنامه ({fa(r['plan']['plan_daily_target'])} در روز)", r["dev_today"], col(r["dev_today"]))
            + stat("مجموع", r["pours_total"]) + stat("تولید شمع امروز", r["pours_today"], amber)
            + stat("تولید شمع تا دیروز", r["pours_before"])
            + f"</tr></table><br>"
            f"<table {t}><tr>"
            f"<td width='22%' height='120' valign='top' align='center'>امضاء سرپرست اجرائی کارفرما</td>"
            f"<td width='22%' valign='top' align='center'>امضاء سرپرست اجرائی (کاروان)</td>"
            f"<td valign='top' align='right'><b>موانع و مشکلات :</b><br>{problems}</td>"
            f"</tr></table>")


def write_days_pdf(path, days: list[date]) -> None:
    """Each day on its own A4 landscape page."""
    from PySide6.QtGui import QFont, QPageLayout, QPageSize, QPdfWriter, QTextDocument
    from PySide6.QtCore import QByteArray, QUrl
    from PySide6.QtGui import QImage
    logos = {side: pj.logo(side) for side in ("right", "left")}
    pages = [day_html({**pj.day_report(d), **{f"logo_{k}": bool(v) for k, v in logos.items()}}) for d in days]
    from PySide6.QtCore import Qt
    from PySide6.QtGui import QTextOption
    doc = QTextDocument()
    doc.setDefaultFont(QFont("Vazirmatn", 8))
    opt = QTextOption()
    opt.setTextDirection(Qt.RightToLeft)  # Persian text right-aligned; table cells are already in visual order
    opt.setAlignment(Qt.AlignRight)
    doc.setDefaultTextOption(opt)
    for side, data in logos.items():
        if data:
            doc.addResource(QTextDocument.ImageResource, QUrl(f"logo_{side}"),
                            QImage.fromData(QByteArray(data)))
    doc.setHtml("".join(f"<div style='page-break-before:always'>{p}</div>" if i else p for i, p in enumerate(pages)))
    w = QPdfWriter(str(path))
    w.setPageSize(QPageSize(QPageSize.A4))
    w.setPageOrientation(QPageLayout.Landscape)
    w.setResolution(110)
    w.setTitle(TITLE)
    doc.setPageSize(w.pageLayout().paintRectPixels(w.resolution()).size().toSizeF())
    doc.print_(w)


class ProjectControlPage(QWidget):
    title, subtitle = "کنترل پروژه", "گزارش روزانه از روی ورودی‌های همان روز ساخته می‌شود · فقط موانع و تعداد ماشین‌ها را اینجا بنویسید"

    def __init__(self):
        super().__init__()
        lay = QVBoxLayout(self)
        lay.setContentsMargins(24, 18, 24, 24)
        lay.setSpacing(12)
        bar = QHBoxLayout()
        prev, nxt = button("روز قبل", "chevron-right"), button("روز بعد", "chevron-left")
        self.day = JalaliDateEdit(date.today())
        prev.clicked.connect(lambda: self._step(-1))
        nxt.clicked.connect(lambda: self._step(1))
        self.day.changed.connect(self.refresh)
        pdf_day, pdf_month = button("PDF این روز", "file-pdf-box", "Primary"), button("PDF کل ماه", "file-pdf-box")
        pdf_day.clicked.connect(lambda: self.export(False))
        pdf_month.clicked.connect(lambda: self.export(True))
        for w in (QLabel("تاریخ:"), prev, self.day, nxt):
            bar.addWidget(w)
        bar.addStretch()
        for side, text in (("right", "لوگو راست"), ("left", "لوگو چپ")):
            b = button(text, "image")
            b.setToolTip("تصویر لوگو برای بالای PDF؛ برای حذف، در پنجره انتخاب «انصراف» بزنید و «بله» را بزنید")
            b.clicked.connect(lambda _=False, sd=side: self.pick_logo(sd))
            bar.addWidget(b)
        bar.addWidget(pdf_month)
        bar.addWidget(pdf_day)
        lay.addLayout(bar)

        k = QHBoxLayout()
        self.k_before = KpiCard("تولید شمع تا دیروز", "pillar", "#38BDF8", "بتن ریزی")
        self.k_today = KpiCard("تولید شمع امروز", "calendar-today", "#22C55E", "")
        self.k_total = KpiCard("مجموع", "sigma", "#A78BFA", "")
        self.k_dev = KpiCard("اختلاف امروز برنامه", "target", "#F59E0B", "")
        self.k_all = KpiCard("اختلاف کلی برنامه", "chart-line", "#EF4444", "")
        for w in (self.k_before, self.k_today, self.k_total, self.k_dev, self.k_all):
            k.addWidget(w)
        lay.addLayout(k)

        g = QGridLayout()
        g.setSpacing(12)
        self.work = DataTable([Col("label", "کار های اجرایی", width=190), Col("before", "تا دیروز", "num"),
                               Col("today", "امروز", "num"), Col("total", "مجموع", "num"), Col("unit", "واحد"),
                               Col("stock", "کیج آماده بتن", "num")], "کار های اجرایی", search=False)
        self.staff = DataTable([Col("role", "نیروی انسانی", width=150), Col("total", "تعداد کلی", "num", True),
                                Col("present", "حضور", "num", True)], "نیروی انسانی", search=False)
        self.mach = DataTable([Col("name", "ماشین آلات", width=170), Col("active", "فعال", "num", edit=True),
                               Col("ready", "آماده به کار", "num"), Col("unit", "واحد")], "ماشین آلات", search=False)
        self.mach.editable(self._save_machine)
        for col, (t, w) in enumerate(((self.work, 5), (self.staff, 3), (self.mach, 4))):
            c = Card()
            c.lay.addWidget(t)
            g.addWidget(c, 0, col)
            g.setColumnStretch(col, w)
        lay.addLayout(g, 1)

        pc = Card()
        ph = QHBoxLayout()
        self.problems = QPlainTextEdit()
        self.problems.setPlaceholderText("موانع و مشکلات امروز…")
        self.problems.setMaximumHeight(80)
        save = button("ذخیره موانع", "content-save", "Primary")
        save.clicked.connect(self._save_problems)
        ph.addWidget(QLabel("موانع و مشکلات:"))
        ph.addWidget(self.problems, 1)
        ph.addWidget(save)
        pc.lay.addLayout(ph)
        lay.addWidget(pc)
        self.refresh()

    def _date(self) -> date | None:
        try:
            return self.day.date()
        except ValueError:
            return None

    def _step(self, n):
        if d := self._date():
            self.day.set_date(d + timedelta(n))

    def refresh(self):
        d = self._date()
        if not d:
            return
        r = pj.day_report(d)
        self.work.set_rows([{**w, "stock": w.get("stock")} for w in r["work"]])
        self.staff.set_rows(r["staff"])
        self.mach.set_rows(r["machines"])
        self.problems.setPlainText(r["problems"] or "")
        self.k_before.set(r["pours_before"])
        self.k_today.set(r["pours_today"], "روز کاری" if r["worked"] else "تعطیل – در برنامه حساب نمی‌شود")
        self.k_total.set(r["pours_total"])
        self.k_dev.set(r["dev_today"], f"برنامه روزانه {fa(r['plan']['plan_daily_target'])} شمع")
        self.k_all.set(r["dev_all"], f"از {fa(to_jalali_str(date.fromisoformat(r['plan']['plan_baseline_date'])))} "
                                     f"با {fa(r['plan']['plan_baseline'])}")

    def _save_machine(self, row, key, text):
        from app.ui.pages.production import _parse_num
        v = int(_parse_num(text))
        pj.save_day(self._date(), machine_id=row["id"], active=v)
        return {"active": v, "ready": max(row["total"] - v, 0) if row["kind"] == "equipment" else None}

    def _save_problems(self):
        if d := self._date():
            pj.save_day(d, problems=self.problems.toPlainText())
            toast(self, "ذخیره شد ✓")

    def pick_logo(self, side: str):
        from app.ui.widgets import confirm
        path, _ = QFileDialog.getOpenFileName(self, "انتخاب لوگو", "", "تصویر (*.png *.jpg *.jpeg *.bmp)")
        if path:
            pj.set_logo(side, open(path, "rb").read())
            toast(self, "لوگو ذخیره شد؛ در PDF می‌آید ✓")
        elif pj.logo(side) and confirm(self, "لوگوی این طرف حذف شود؟"):
            pj.set_logo(side, None)
            toast(self, "لوگو حذف شد")

    def export(self, month: bool):
        d = self._date()
        if not d:
            return error(self, "تاریخ درست نیست")
        if self.problems.toPlainText().strip() != (pj.day_report(d)["problems"] or ""):
            pj.save_day(d, problems=self.problems.toPlainText())  # what is on screen is what gets printed
        import jdatetime
        j = jdatetime.date.fromgregorian(date=d)
        if month:
            start, end = jalali_month_range(j.year, j.month)
            days = [start + timedelta(i) for i in range((min(end, date.today()) - start).days + 1)] or [start]
            name = f"گزارش روزانه عملکرد {MONTHS[j.month - 1]} ماه {j.year}"
        else:
            days, name = [d], f"گزارش روزانه {j.year}-{j.month:02d}-{j.day:02d}"
        path, _ = QFileDialog.getSaveFileName(self, "ذخیره PDF", str(config.exports_dir() / f"{name}.pdf"), "PDF (*.pdf)")
        if not path:
            return
        try:
            write_days_pdf(path, days)
            toast(self, f"PDF ذخیره شد ({fa(len(days))} صفحه) ✓")
        except OSError as e:
            error(self, f"ذخیره نشد (فایل باز است؟):\n{e}")
