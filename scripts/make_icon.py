"""Draws the app icon: a cheeky stack of square precast concrete piles, the top one in a hard hat.
Writes app/resources/icon.png (512) and app/resources/icon.ico (16–256). Run: .venv\\Scripts\\python scripts\\make_icon.py"""
import random
import sys
from pathlib import Path

from PySide6.QtCore import QPointF, QRectF, Qt
from PySide6.QtGui import (QBrush, QColor, QGuiApplication, QImage, QLinearGradient, QPainter, QPainterPath, QPen,
                           QRadialGradient)

OUT = Path(__file__).resolve().parents[1] / "app" / "resources"


def pile_end(p: QPainter, x: float, y: float, s: float, rnd: random.Random, rebar: bool = True):
    """One pile seen from its end: chamfered concrete square, speckles, four rebar dots."""
    c = s * 0.14
    path = QPainterPath()
    path.moveTo(x + c, y)
    for px, py in ((x + s - c, y), (x + s, y + c), (x + s, y + s - c), (x + s - c, y + s), (x + c, y + s),
                   (x, y + s - c), (x, y + c)):
        path.lineTo(px, py)
    path.closeSubpath()
    g = QLinearGradient(x, y, x + s, y + s)
    g.setColorAt(0, QColor("#D9DEE6"))
    g.setColorAt(1, QColor("#8F99A8"))
    p.setPen(QPen(QColor("#4B5563"), s * 0.05))
    p.setBrush(g)
    p.drawPath(path)
    p.setPen(Qt.NoPen)
    for _ in range(14):  # concrete speckles
        p.setBrush(QColor(90, 98, 110, rnd.randint(60, 130)))
        r = s * rnd.uniform(0.015, 0.035)
        p.drawEllipse(QPointF(x + s * rnd.uniform(0.18, 0.82), y + s * rnd.uniform(0.18, 0.82)), r, r)
    p.setBrush(QColor("#B45309"))  # rusty rebar ends (not on the face pile)
    for fx, fy in ((0.27, 0.27), (0.73, 0.27), (0.27, 0.73), (0.73, 0.73)) if rebar else ():
        p.drawEllipse(QPointF(x + s * fx, y + s * fy), s * 0.055, s * 0.055)


def draw(size: int) -> QImage:
    img = QImage(size, size, QImage.Format_ARGB32)
    img.fill(Qt.transparent)
    p = QPainter(img)
    p.setRenderHint(QPainter.Antialiasing)
    k = size / 512
    bg = QLinearGradient(0, 0, size, size)
    bg.setColorAt(0, QColor("#FBBF24"))
    bg.setColorAt(0.55, QColor("#F97316"))
    bg.setColorAt(1, QColor("#E11D48"))
    p.setPen(Qt.NoPen)
    p.setBrush(bg)
    p.drawRoundedRect(QRectF(16 * k, 16 * k, 480 * k, 480 * k), 110 * k, 110 * k)
    glow = QRadialGradient(256 * k, 120 * k, 260 * k)
    glow.setColorAt(0, QColor(255, 255, 255, 70))
    glow.setColorAt(1, QColor(255, 255, 255, 0))
    p.setBrush(glow)
    p.drawRoundedRect(QRectF(16 * k, 16 * k, 480 * k, 480 * k), 110 * k, 110 * k)
    p.setBrush(QColor(0, 0, 0, 60))  # ground shadow
    p.drawEllipse(QRectF(84 * k, 416 * k, 344 * k, 34 * k))
    rnd = random.Random(7)
    s, gap = 108 * k, 6 * k
    base_y = 318 * k
    for row, n in enumerate((3, 2)):  # pyramid: 3 on the ground, 2 on them
        y = base_y - row * (s + gap)
        x0 = 256 * k - (n * s + (n - 1) * gap) / 2
        for i in range(n):
            pile_end(p, x0 + i * (s + gap), y, s, rnd)
    # the boss on top: bigger, with a face and a hard hat
    bs = 122 * k
    bx, by = 256 * k - bs / 2, base_y - 2 * (s + gap) + (s - bs) + 4 * k
    pile_end(p, bx, by, bs, random.Random(3), rebar=False)
    p.setBrush(QColor("#1F2937"))
    for fx in (0.36, 0.64):  # eyes with a sparkle
        p.drawEllipse(QPointF(bx + bs * fx, by + bs * 0.5), bs * 0.07, bs * 0.085)
    p.setBrush(QColor("white"))
    for fx in (0.38, 0.66):
        p.drawEllipse(QPointF(bx + bs * fx, by + bs * 0.47), bs * 0.025, bs * 0.025)
    p.setBrush(QColor(244, 114, 182, 150))  # cheeks
    for fx in (0.24, 0.76):
        p.drawEllipse(QPointF(bx + bs * fx, by + bs * 0.66), bs * 0.07, bs * 0.045)
    smile = QPainterPath()
    smile.moveTo(bx + bs * 0.38, by + bs * 0.68)
    smile.quadTo(bx + bs * 0.5, by + bs * 0.84, bx + bs * 0.62, by + bs * 0.68)
    p.setPen(QPen(QColor("#1F2937"), bs * 0.05, Qt.SolidLine, Qt.RoundCap))
    p.setBrush(Qt.NoBrush)
    p.drawPath(smile)
    # hard hat
    hat = QPainterPath()
    hx, hy, hw = bx - bs * 0.06, by + bs * 0.08, bs * 1.12
    hat.moveTo(hx + hw * 0.12, hy)
    hat.cubicTo(hx + hw * 0.14, hy - bs * 0.55, hx + hw * 0.86, hy - bs * 0.55, hx + hw * 0.88, hy)
    hat.closeSubpath()
    hg = QLinearGradient(0, hy - bs * 0.5, 0, hy)
    hg.setColorAt(0, QColor("#FDE047"))
    hg.setColorAt(1, QColor("#EAB308"))
    p.setPen(QPen(QColor("#854D0E"), bs * 0.035))
    p.setBrush(hg)
    p.drawPath(hat)
    p.drawRoundedRect(QRectF(hx, hy - bs * 0.02, hw, bs * 0.11), bs * 0.05, bs * 0.05)  # brim
    p.setPen(QPen(QColor("#CA8A04"), bs * 0.04))
    p.drawLine(QPointF(hx + hw / 2, hy - bs * 0.4), QPointF(hx + hw / 2, hy - bs * 0.03))  # ridge
    p.end()
    return img


if __name__ == "__main__":
    app = QGuiApplication(sys.argv)
    draw(512).save(str(OUT / "icon.png"))
    # .ico with the usual sizes; Qt writes one image per call, so let Pillow-free Qt write the 256 one
    # and the small sizes are scaled by Windows from it
    draw(256).save(str(OUT / "icon.ico"))
    print("wrote", OUT / "icon.png", OUT / "icon.ico")
