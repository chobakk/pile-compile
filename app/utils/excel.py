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
