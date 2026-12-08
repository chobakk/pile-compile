# Builds dotnet/src/web/forms/<name>.pdf from a 2-page daily form PDF (needs: pip install pypdf).
# 2-up: both copies of the form on one A4 sheet (landscape side by side, or portrait stacked if that is bigger).
# usage: python forms_twoup.py <src.pdf> <out.pdf> [<logo-src.pdf>]
#   logo-src: a form whose page draws the company logo as an image; it is put in the top-right header cell of forms without one.
import sys
from pypdf import PdfReader, PdfWriter, Transformation, PageObject
from pypdf.generic import ContentStream, NameObject, RectangleObject

def mul(a, b):  # 3x3 affine as 6-tuple, a then b
    return (a[0]*b[0]+a[1]*b[2], a[0]*b[1]+a[1]*b[3], a[2]*b[0]+a[3]*b[2], a[2]*b[1]+a[3]*b[3],
            a[4]*b[0]+a[5]*b[2]+b[4], a[4]*b[1]+a[5]*b[3]+b[5])

def logo_cell(page, reader):
    """Top-right header cell (x0, y0, x1, y1): between the header row's last inner vertical line and the right border."""
    segs, last = [], None
    for ops, op in ContentStream(page.get_contents(), reader).operations:
        op = op.decode() if isinstance(op, bytes) else op
        if op == 'm': last = (float(ops[0]), float(ops[1]))
        elif op == 'l': pt = (float(ops[0]), float(ops[1])); segs.append((last, pt)); last = pt
    hs = sorted({round(a[1], 1) for a, b in segs if abs(a[1] - b[1]) < .5}, reverse=True)
    top, inner, bottom = hs[0], hs[1], hs[2]  # outer border is drawn as two lines (thick)
    mid = (bottom + inner) / 2
    vs = sorted({round(a[0], 1) for a, b in segs if abs(a[0] - b[0]) < .5 and min(a[1], b[1]) < mid < max(a[1], b[1])})
    return vs[-2], bottom, vs[-1] - (top - inner), inner

def has_image(page):
    xo = page['/Resources'].get('/XObject', {})
    return any(v.get_object().get('/Subtype') == '/Image' for v in xo.values())

def logo_page(path):
    """A page that draws only the logo image, sized to the image's placement in that form."""
    lw = PdfWriter(clone_from=path); p = lw.pages[0]
    for ops, op in ContentStream(p.get_contents(), lw).operations:
        if op == b'cm' and float(ops[0]) > 1: w_, h_ = float(ops[0]), float(ops[3])
        if op == b'Do': name = ops[0]
    data = ('q %.2f 0 0 %.2f 0 0 cm %s Do Q' % (w_, h_, name)).encode()
    cs = ContentStream(None, lw); cs.set_data(data); p.replace_contents(cs)
    p.mediabox = RectangleObject([0, 0, w_, h_])
    return p, w_, h_

def bbox(page, reader):
    """Bounds of drawn paths (form borders) in page space; text sits inside the borders."""
    ctm, stack, pts = (1, 0, 0, 1, 0, 0), [], []
    for ops, op in ContentStream(page.get_contents(), reader).operations:
        op = op.decode() if isinstance(op, bytes) else op
        if op == 'q': stack.append(ctm)
        elif op == 'Q': ctm = stack.pop()
        elif op == 'cm': ctm = mul(tuple(float(x) for x in ops), ctm)
        elif op in ('m', 'l', 're'):
            xs = [(float(ops[0]), float(ops[1]))]
            if op == 're': xs.append((float(ops[0]) + float(ops[2]), float(ops[1]) + float(ops[3])))
            for x, y in xs: pts.append((ctm[0]*x + ctm[2]*y + ctm[4], ctm[1]*x + ctm[3]*y + ctm[5]))
    pts = [p for p in pts if -1 <= p[0] <= 600 and -1 <= p[1] <= 845]
    return min(p[0] for p in pts), min(p[1] for p in pts), max(p[0] for p in pts), max(p[1] for p in pts)

src, out = sys.argv[1], sys.argv[2]
logo = logo_page(sys.argv[3]) if len(sys.argv) > 3 else None
r = PdfReader(src)
pages = list(r.pages)
if len(pages) == 1: pages = pages * 2  # one-page form: print it twice like the others
A, B, M = 595.276, 841.89, 14  # A4 short/long side, margin
w = PdfWriter()
boxes = [bbox(p, r) for p in pages[:2]]
bw = max(b[2] - b[0] for b in boxes); bh = max(b[3] - b[1] for b in boxes)
stack = min((A - 2*M) / bw, (B - 3*M) / 2 / bh, 1.0)  # portrait A4, one above the other
side = min((B - 3*M) / 2 / bw, (A - 2*M) / bh, 1.0)   # landscape A4, side by side
s, tall = max(stack, side), stack >= side
W, H = (A, B) if tall else (B, A)
dst = PageObject.create_blank_page(width=W, height=H)
for i, (p, b) in enumerate(zip(pages[:2], boxes)):
    cw, ch = (W, H / 2) if tall else (W / 2, H)  # cell size
    cx, cy = (0, H / 2 * (1 - i)) if tall else (W / 2 * (1 - i), 0)  # RTL: first copy right/top
    tx = cx + (cw - (b[2] - b[0]) * s) / 2 - b[0] * s
    ty = cy + (ch - (b[3] - b[1]) * s) / 2 - b[1] * s
    dst.merge_transformed_page(p, Transformation().scale(s).translate(tx, ty))
    if logo and not has_image(p):
        x0, y0, x1, y1 = logo_cell(p, r); pad = 2
        k = min((x1 - x0 - 2*pad) / logo[1], (y1 - y0 - 2*pad) / logo[2])  # keep the logo's aspect, centred in the cell
        lx = (x0 + x1 - logo[1] * k) / 2; ly = (y0 + y1 - logo[2] * k) / 2
        dst.merge_transformed_page(logo[0], Transformation().scale(k).translate(lx, ly).scale(s).translate(tx, ty))
w.add_page(dst)
w.write(out)
print(src, [tuple(round(v) for v in b) for b in boxes], 'scale %.2f %s' % (s, 'portrait-stacked' if tall else 'landscape-side-by-side'))
