"""Draws the app icon: a stack of square precast concrete piles seen from the end, on the app's navy and amber.
Writes app/resources/icon.png (512) and app/resources/icon.ico (16–256). Run: .venv\\Scripts\\python scripts\\make_icon.py"""
import random
import sys
from pathlib import Path

from PySide6.QtCore import QPointF, QRectF, Qt
from PySide6.QtGui import (QBrush, QColor, QGuiApplication, QImage, QLinearGradient, QPainter, QPainterPath, QPen)

OUT = Path(__file__).resolve().parents[1] / "app" / "resources"


def pile_end(p: QPainter, x: float, y: float, s: float, rnd: random.Random):
    """One pile seen from its end: chamfered concrete square, four rebar ends."""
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
    p.setBrush(QColor("#6B7280"))  # rebar ends
    for fx, fy in ((0.27, 0.27), (0.73, 0.27), (0.27, 0.73), (0.73, 0.73)):
        p.drawEllipse(QPointF(x + s * fx, y + s * fy), s * 0.045, s * 0.045)


def draw(size: int) -> QImage:
    img = QImage(size, size, QImage.Format_ARGB32)
    img.fill(Qt.transparent)
    p = QPainter(img)
    p.setRenderHint(QPainter.Antialiasing)
    k = size / 512
    bg = QLinearGradient(0, 0, 0, size)  # the app's dark navy, amber accent
    bg.setColorAt(0, QColor("#1E293B"))
    bg.setColorAt(1, QColor("#0B1220"))
    p.setPen(Qt.NoPen)
    p.setBrush(bg)
    p.drawRoundedRect(QRectF(16 * k, 16 * k, 480 * k, 480 * k), 96 * k, 96 * k)
    p.setBrush(QColor("#F5A524"))
    p.drawRoundedRect(QRectF(96 * k, 404 * k, 320 * k, 16 * k), 8 * k, 8 * k)  # ground line
    rnd = random.Random(7)
    s, gap = 100 * k, 10 * k
    for row, n in enumerate((3, 2, 1)):  # pile stack, end view
        y = 394 * k - (row + 1) * s - row * gap
        x0 = 256 * k - (n * s + (n - 1) * gap) / 2
        for i in range(n):
            pile_end(p, x0 + i * (s + gap), y, s, rnd)
    p.end()
    return img


if __name__ == "__main__":
    app = QGuiApplication(sys.argv)
    draw(512).save(str(OUT / "icon.png"))
    # .ico with the usual sizes; Qt writes one image per call, so let Pillow-free Qt write the 256 one
    # and the small sizes are scaled by Windows from it
    draw(256).save(str(OUT / "icon.ico"))
    print("wrote", OUT / "icon.png", OUT / "icon.ico")
