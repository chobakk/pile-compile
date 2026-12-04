"""XLSX export: Persian RTL sheet, header style, number formats, totals, readable widths."""
from datetime import date, datetime
from pathlib import Path

from openpyxl import Workbook
from openpyxl.styles import Alignment, Font, PatternFill

from app.utils.jalali import to_jalali_str


def export_table(path: Path, title: str, headers: list[str], rows: list[list], filters: str = "",
                 total_cols: set[int] | None = None, text_cols: set[int] | None = None) -> Path:
    """text_cols: columns kept as text (national IDs, card numbers) so leading zeros survive."""
    wb = Workbook()
    ws = wb.active
    ws.title = title[:31]
    ws.sheet_view.rightToLeft = True
    bold = Font(name="Vazirmatn", bold=True)
    ws.append([title])
    ws["A1"].font = Font(name="Vazirmatn", bold=True, size=14)
    ws.append([filters or f"تاریخ خروجی: {to_jalali_str(datetime.now(), True)}"])
    ws.append(headers)
    for c in ws[3]:
        c.font, c.fill = Font(name="Vazirmatn", bold=True, color="FFFFFF"), PatternFill("solid", fgColor="1F2937")
        c.alignment = Alignment(horizontal="center", vertical="center", wrap_text=True)
    text_cols = text_cols or set()
    for r in rows:
        out = []
        for i, v in enumerate(r):
            if isinstance(v, (date, datetime)):
                v = to_jalali_str(v, isinstance(v, datetime))
            elif i in text_cols and v is not None:
                v = str(v)
            out.append(v)
        ws.append(out)
    for row in ws.iter_rows(min_row=4):
        for c in row:
            if isinstance(c.value, (int, float)):
                c.number_format = "#,##0.##" if isinstance(c.value, float) and c.value % 1 else "#,##0"
            elif c.column - 1 in text_cols:
                c.number_format = "@"
    if total_cols and rows:
        tot = ["جمع"] + [""] * (len(headers) - 1)
        for i in total_cols:
            tot[i] = sum((r[i] or 0) for r in rows if isinstance(r[i], (int, float)))
        ws.append(tot)
        for c in ws[ws.max_row]:
            c.font = bold
            if isinstance(c.value, (int, float)):
                c.number_format = "#,##0"
    for i, h in enumerate(headers, 1):
        width = max([len(str(h))] + [len(str(r[i - 1] or "")) for r in rows[:500]]) + 3
        ws.column_dimensions[ws.cell(row=3, column=i).column_letter].width = min(max(width, 8), 45)
    ws.freeze_panes = "A4"
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    wb.save(path)
    return path


EXCEL_MARK = {"present": 1, "absent": 0, "leave": "م", "mission": "ع"}


def export_attendance_grid(path: Path, title: str, days: list, rows: list[dict]) -> Path:
    """Same layout as «آمار روزانه کلی …» (ردیف، نام، کد ملی، روز ۱..۳۱، جمع) so the importer can read it back.
    rows: {"name", "national_id", "marks": {date: status}}."""
    wb = Workbook()
    ws = wb.active
    ws.title = title.split()[-2][:31] if len(title.split()) > 1 else title[:31]  # sheet = month name, like the originals
    ws.sheet_view.rightToLeft = True
    ws.append(["ردیف", "نام و نام خانوادگی", "کد ملی", *range(1, len(days) + 1), "جمع حضور"])
    for c in ws[1]:
        c.font, c.fill = Font(name="Vazirmatn", bold=True, color="FFFFFF"), PatternFill("solid", fgColor="1F2937")
        c.alignment = Alignment(horizontal="center")
    for i, r in enumerate(rows, 1):
        marks = [EXCEL_MARK.get(r["marks"].get(d)) for d in days]
        ws.append([i, r["name"], r["national_id"], *marks, sum(1 for m in marks if m == 1)])
        ws.cell(ws.max_row, 3).number_format = "@"
    for col in range(4, len(days) + 5):
        ws.column_dimensions[ws.cell(1, col).column_letter].width = 4.5
    ws.column_dimensions["B"].width, ws.column_dimensions["C"].width = 26, 14
    ws.column_dimensions[ws.cell(1, len(days) + 4).column_letter].width = 10
    ws.freeze_panes = "D2"
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    wb.save(path)
    return path
