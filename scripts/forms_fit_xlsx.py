# Copy an xlsx changing only print setup: every sheet fits on one A4 page, centred horizontally.
import re, sys, zipfile
src, out = sys.argv[1], sys.argv[2]
zi, zo = zipfile.ZipFile(src), zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED)
for it in zi.infolist():
    b = zi.read(it.filename)
    if re.match(r'xl/worksheets/sheet\d+\.xml$', it.filename):
        s = b.decode('utf-8')
        assert '<sheetPr' not in s and '<printOptions' not in s and 'fitTo' not in s, it.filename
        s = re.sub(r"(<worksheet[^>]*>)", r'\1<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>', s, count=1)
        s = s.replace('<pageMargins', '<printOptions horizontalCentered="1"/><pageMargins', 1)
        s, n = re.subn(r'<pageSetup ', '<pageSetup fitToWidth="1" fitToHeight="1" ', s, count=1)
        assert n == 1 and 'paperSize="9"' in s, it.filename
        b = s.encode('utf-8')
    zo.writestr(it, b)
zo.close()
