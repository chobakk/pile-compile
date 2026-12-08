# Colours کلی.xlsx for print: navy title bar per sheet, blue header, light zebra rows, soft inner lines.
# usage: python forms_style_xlsx.py <fitted.xlsx> <out.xlsx>   (run after forms_fit_xlsx.py; keeps its A4 fit-to-page setup)
import sys
import openpyxl
from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
from openpyxl.utils import get_column_letter

NAVY, BLUE, ZEBRA, LINE = '1F3A5F', '2E6DA4', 'EAF1F8', '9FB3C8'
fill = lambda c: PatternFill('solid', fgColor=c)
soft, strong = Side('thin', color=LINE), Side('medium', color=NAVY)

wb = openpyxl.load_workbook(sys.argv[1])
for ws in wb:
    rows, cols = ws.max_row, ws.max_column
    ws.auto_filter.ref = None  # filter arrows would sit in the shifted header; not needed on a blank form
    heights = {r: ws.row_dimensions[r].height for r in range(1, rows + 1)}
    ws.insert_rows(1)
    for r, h in heights.items(): ws.row_dimensions[r + 1].height = h  # insert_rows does not move row heights
    last = get_column_letter(cols)
    ws.merge_cells('A1:%s1' % last)
    name = ws.title.strip().replace(' کلی نفر', '')
    ws['A1'] = 'آمار کلی %s – به تفکیک نفر        ماه: ..................' % name
    head_font = ws['A2'].font  # keep B Titr with its Arabic charset (Excel needs it to pick the font)
    ws['A1'].font = Font(name=head_font.name, charset=head_font.charset, size=16, bold=head_font.b, color='FFFFFF')
    ws['A1'].fill = fill(NAVY)
    ws['A1'].alignment = Alignment(horizontal='center', vertical='center')
    ws.row_dimensions[1].height = 40
    for r in range(2, rows + 2):
        for c in range(1, cols + 1):
            cell = ws.cell(r, c)
            head = r == 2
            cell.border = Border(left=strong if c == 1 else soft, right=strong if c == cols else soft,
                                 top=strong if head else soft, bottom=strong if head or r == rows + 1 else soft)
            if head:
                cell.fill = fill(BLUE)
                f = cell.font; cell.font = Font(name=f.name, charset=f.charset, size=f.sz, bold=f.b, color='FFFFFF')
                cell.alignment = Alignment(horizontal='center', vertical='center', wrap_text=True)
            elif r % 2:
                cell.fill = fill(ZEBRA)
    ws.freeze_panes = 'A3'
    assert ws.sheet_properties.pageSetUpPr.fitToPage and ws.page_setup.fitToHeight == 1 and ws.page_setup.paperSize == 9, ws.title
wb.save(sys.argv[2])
