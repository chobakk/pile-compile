"""Look & feel: industrial dark/light themes, Vazirmatn font, Material Design icons (bundled, offline)."""
from PySide6.QtCore import QRectF, Qt
from PySide6.QtGui import QColor, QFont, QFontDatabase, QIcon, QPainter, QPixmap

from app.core import config

# Concrete-grey ramp (slightly warm) + one safety-orange accent. Colour lives in the charts, not the chrome.
DARK = dict(bg="#161615", panel="#1C1C1A", card="#20201E", card2="#262624", border="#33322F", text="#ECEAE6",
            muted="#9C988F", accent="#F0A23A", accent_text="#1A1203", good="#5DAE6B", bad="#E0605A",
            warn="#D9A040", info="#7FA6C2", sel="#2E2D2A", sidebar="#121211", input="#1A1A18")
LIGHT = dict(bg="#F4F3F1", panel="#FFFFFF", card="#FFFFFF", card2="#F8F7F5", border="#E2E0DB", text="#1F1E1C",
             muted="#6E6A63", accent="#E8920C", accent_text="#1A1203", good="#2F8A3E", bad="#C2413A",
             warn="#B7791F", info="#3F6F94", sel="#F1EEE8", sidebar="#1C1C1A", input="#FFFFFF")
# Accent shades = part 1, greys = part 2; extra entries for longer series (pie) stay neutral.
CHART_COLORS = ["#E8920C", "#F4C27A", "#6E6A63", "#B5B1A8", "#8F8B83", "#D4D1CB"]

_current = LIGHT


def colors() -> dict:
    return _current


def load_fonts() -> str:
    family = "Vazirmatn"
    for f in config.font_dir().glob("*.ttf"):
        fid = QFontDatabase.addApplicationFont(str(f))
        if fid >= 0:
            family = QFontDatabase.applicationFontFamilies(fid)[0]
    return family


def app_font(family: str) -> QFont:
    f = QFont(family, 10)
    f.setHintingPreference(QFont.PreferNoHinting)
    return f


def icon(name: str, color: str | None = None, selected: str | None = None) -> QIcon:
    import qtawesome as qta
    c = color or _current["text"]
    return qta.icon(f"mdi6.{name}", color=c, color_selected=selected or c)


def stylesheet(dark: bool = False) -> str:
    global _current
    c = _current = DARK if dark else LIGHT
    return f"""
    * {{ font-family: Vazirmatn; }}
    QWidget {{ background: {c['bg']}; color: {c['text']}; font-size: 13px; }}
    QToolTip {{ background: {c['card2']}; color: {c['text']}; border: 1px solid {c['border']}; padding: 6px; }}
    #Sidebar {{ background: {c['sidebar']}; border: none; }}
    #Sidebar QLabel {{ background: transparent; color: #ECEAE6; }}
    #Brand {{ font-size: 17px; font-weight: 700; color: #ECEAE6; }}
    #BrandSub {{ font-size: 11px; color: #9C988F; }}
    #NavList {{ background: transparent; border: none; outline: 0; }}
    #NavList::item {{ color: #B9B5AC; padding: 8px 12px; margin: 2px 12px; border-radius: 8px;
        border-right: 3px solid transparent; }}
    #NavList::item:hover {{ background: rgba(255,255,255,0.05); color: #ECEAE6; }}
    #NavList::item:selected {{ background: rgba(255,255,255,0.08); color: #FFFFFF;
        border-right: 3px solid {c['accent']}; }}  /* the paint mark on a cast pile */
    #TopBar {{ background: {c['panel']}; border-bottom: 1px solid {c['border']}; }}
    #TopBar QLabel {{ background: transparent; }}
    #PageTitle {{ font-size: 20px; font-weight: 700; }}
    #PageSub {{ color: {c['muted']}; font-size: 12px; }}
    #Clock {{ font-size: 13px; color: {c['muted']}; }}
    #Card, QFrame#Card {{ background: {c['card']}; border: 1px solid {c['border']}; border-radius: 16px; }}
    #Card QLabel {{ background: transparent; }}
    #KpiValue {{ font-size: 28px; }}
    #KpiTitle {{ color: {c['muted']}; font-size: 12px; }}
    #KpiHint {{ color: {c['muted']}; font-size: 11px; }}
    #SectionTitle {{ font-size: 14px; font-weight: 700; background: transparent; }}
    #Muted {{ color: {c['muted']}; background: transparent; }}
    #EmptyTitle {{ font-size: 16px; font-weight: 700; background: transparent; }}
    QPushButton {{ background: {c['card2']}; color: {c['text']}; border: 1px solid {c['border']};
                   padding: 8px 16px; border-radius: 8px; }}
    QPushButton:hover {{ border-color: {c['accent']}; }}
    QPushButton:pressed {{ background: {c['sel']}; }}
    QPushButton:disabled {{ color: {c['muted']}; border-color: {c['border']}; }}
    QPushButton#Primary {{ background: {c['accent']}; color: {c['accent_text']}; border: none; }}
    QPushButton#Primary:hover {{ background: #F5AE4E; }}
    QPushButton#Danger {{ background: transparent; color: {c['bad']}; border: 1px solid {c['bad']}; }}
    QPushButton#Ghost {{ background: transparent; border: none; padding: 6px; }}
    QLineEdit, QComboBox, QSpinBox, QDoubleSpinBox, QTextEdit, QPlainTextEdit, QDateEdit {{
        background: {c['input']}; border: 1px solid {c['border']}; border-radius: 8px; padding: 7px 10px;
        selection-background-color: {c['accent']}; selection-color: {c['accent_text']}; }}
    QLineEdit:focus, QComboBox:focus, QSpinBox:focus, QDoubleSpinBox:focus, QTextEdit:focus, QPlainTextEdit:focus {{
        border: 1px solid {c['accent']}; }}
    QLineEdit[invalid="true"] {{ border: 1px solid {c['bad']}; }}
    QComboBox::drop-down {{ border: none; width: 24px; }}
    QComboBox QAbstractItemView {{ background: {c['card']}; border: 1px solid {c['border']};
        selection-background-color: {c['sel']}; selection-color: {c['text']}; }}
    QTableView {{ background: {c['card']}; alternate-background-color: {c['card2']}; border: 1px solid {c['border']};
        border-radius: 12px; gridline-color: {c['border']}; selection-background-color: {c['sel']};
        selection-color: {c['text']}; }}
    QHeaderView::section {{ background: {c['panel']}; color: {c['muted']}; border: none;
        border-bottom: 1px solid {c['border']}; padding: 8px 6px; }}
    QTableCornerButton::section {{ background: {c['panel']}; border: none; }}
    QScrollBar:vertical {{ background: transparent; width: 10px; margin: 2px; }}
    QScrollBar::handle:vertical {{ background: {c['border']}; border-radius: 4px; min-height: 30px; }}
    QScrollBar:horizontal {{ background: transparent; height: 10px; margin: 2px; }}
    QScrollBar::handle:horizontal {{ background: {c['border']}; border-radius: 4px; min-width: 30px; }}
    QScrollBar::add-line, QScrollBar::sub-line {{ width: 0; height: 0; }}
    QTabWidget::pane {{ border: none; }}
    QTabBar::tab {{ background: transparent; color: {c['muted']}; padding: 9px 18px; border-bottom: 2px solid transparent; }}
    QTabBar::tab:selected {{ color: {c['text']}; border-bottom: 2px solid {c['accent']}; }}
    QCheckBox {{ background: transparent; spacing: 8px; }}
    QGroupBox {{ border: 1px solid {c['border']}; border-radius: 12px; margin-top: 14px; padding: 12px; font-weight: 700; }}
    QGroupBox::title {{ subcontrol-origin: margin; subcontrol-position: top center; padding: 0 6px; }}
    QDialog {{ background: {c['panel']}; }}
    QProgressBar {{ background: {c['input']}; border: 1px solid {c['border']}; border-radius: 6px; height: 10px;
        text-align: center; }}
    QProgressBar::chunk {{ background: {c['accent']}; border-radius: 5px; }}
    QSplitter::handle {{ background: {c['border']}; }}
    #NavSection {{ color: #75716A; font-size: 11px; font-weight: 700; padding: 10px 26px 2px 0; background: transparent; }}
    #Card:hover {{ border-color: {c['sel']}; }}
    QProgressBar#Thin {{ height: 8px; border: none; background: {c['card2']}; border-radius: 4px; }}
    QProgressBar#Thin::chunk {{ border-radius: 4px; background: {c['accent']}; }}
    #Toast {{ background: {c['card2']}; border: 1px solid {c['border']}; border-radius: 12px; padding: 10px 18px; }}
    """


def qcolor(key: str) -> QColor:
    return QColor(_current[key])


AVATAR_COLORS = ["#9C988F"]  # one neutral: a person is not a category


def avatar(name: str, size: int = 28) -> QPixmap:
    """Round badge with the person's first letter, colour fixed per name."""
    name = (name or "?").strip() or "?"
    color = QColor(AVATAR_COLORS[sum(map(ord, name)) % len(AVATAR_COLORS)])
    pm = QPixmap(size * 2, size * 2)  # 2x for crisp edges on scaled screens
    pm.fill(Qt.transparent)
    p = QPainter(pm)
    p.setRenderHint(QPainter.Antialiasing)
    p.setBrush(QColor(color.red(), color.green(), color.blue(), 60))
    p.setPen(color)
    p.drawEllipse(QRectF(2, 2, size * 2 - 4, size * 2 - 4))
    f = QFont("Vazirmatn", int(size * 0.75))
    f.setBold(True)
    p.setFont(f)
    p.setPen(color.lighter(130))
    p.drawText(pm.rect(), Qt.AlignCenter, name[0])
    p.end()
    pm.setDevicePixelRatio(2)
    return pm
