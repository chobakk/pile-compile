# Builds dotnet/src/web/forms/<name>.pdf from a 2-page daily form PDF (needs: pip install pypdf).
# 2-up: both copies of the form on one A4 sheet (landscape side by side, or portrait stacked if that is bigger).
# usage: python twoup.py <src.pdf> <out.pdf>
import sys
from pypdf import PdfReader, PdfWriter, Transformation, PageObject
from pypdf.generic import ContentStream

def mul(a, b):  # 3x3 affine as 6-tuple, a then b
    return (a[0]*b[0]+a[1]*b[2], a[0]*b[1]+a[1]*b[3], a[2]*b[0]+a[3]*b[2], a[2]*b[1]+a[3]*b[3],
            a[4]*b[0]+a[5]*b[2]+b[4], a[4]*b[1]+a[5]*b[3]+b[5])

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
w.add_page(dst)
w.write(out)
print(src, [tuple(round(v) for v in b) for b in boxes], 'scale %.2f %s' % (s, 'portrait-stacked' if tall else 'landscape-side-by-side'))
