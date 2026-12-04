"""Look & feel: industrial dark/light themes, Vazirmatn font, Material Design icons (bundled, offline)."""
from PySide6.QtCore import QRectF, Qt
from PySide6.QtGui import QColor, QFont, QFontDatabase, QIcon, QPainter, QPixmap

from app.core import config

DARK = dict(bg="#0B1220", panel="#111A2E", card="#16213A", card2="#1C2A47", border="#24324F", text="#E5E9F2",
            muted="#8A97B1", accent="#F5A524", accent_text="#1A1203", good="#22C55E", bad="#EF4444",
            warn="#F59E0B", info="#38BDF8", sel="#2A3B60", sidebar="#0A1020", input="#0F1830")
LIGHT = dict(bg="#F3F5F9", panel="#FFFFFF", card="#FFFFFF", card2="#F7F9FC", border="#DCE2EC", text="#1B2333",
             muted="#66728A", accent="#E8920C", accent_text="#FFFFFF", good="#16A34A", bad="#DC2626",
             warn="#D97706", info="#0284C7", sel="#FFF1DA", sidebar="#111A2E", input="#FFFFFF")
CHART_COLORS = ["#F5A524", "#38BDF8", "#22C55E", "#A78BFA", "#F472B6", "#FB7185"]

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
    #Sidebar QLabel {{ background: transparent; color: #E5E9F2; }}
    #Brand {{ font-size: 20px; font-weight: 800; color: {c['accent']}; }}
    #BrandSub {{ font-size: 11px; color: #8A97B1; }}
    #NavList {{ background: transparent; border: none; outline: 0; }}
    #NavList::item {{ color: #B8C2D8; padding: 10px 14px; margin: 2px 10px; border-radius: 10px; }}
    #NavList::item:hover {{ background: rgba(255,255,255,0.06); color: #FFFFFF; }}
    #NavList::item:selected {{ background: {c['accent']}; color: #1A1203; font-weight: 700; }}
    #TopBar {{ background: {c['panel']}; border-bottom: 1px solid {c['border']}; }}
    #TopBar QLabel {{ background: transparent; }}
    #PageTitle {{ font-size: 22px; font-weight: 800; }}
    #PageSub {{ color: {c['muted']}; font-size: 12px; }}
    #Clock {{ font-size: 15px; font-weight: 700; color: {c['accent']}; }}
    #Card, QFrame#Card {{ background: {c['card']}; border: 1px solid {c['border']}; border-radius: 16px; }}
    #Card QLabel {{ background: transparent; }}
    #KpiValue {{ font-size: 28px; font-weight: 800; }}
    #KpiTitle {{ color: {c['muted']}; font-size: 12px; }}
    #KpiHint {{ color: {c['muted']}; font-size: 11px; }}
    #SectionTitle {{ font-size: 15px; font-weight: 700; background: transparent; }}
    #Muted {{ color: {c['muted']}; background: transparent; }}
    #EmptyTitle {{ font-size: 16px; font-weight: 700; background: transparent; }}
    QPushButton {{ background: {c['card2']}; color: {c['text']}; border: 1px solid {c['border']};
                   padding: 8px 16px; border-radius: 10px; font-weight: 600; }}
    QPushButton:hover {{ border-color: {c['accent']}; }}
    QPushButton:pressed {{ background: {c['sel']}; }}
    QPushButton:disabled {{ color: {c['muted']}; border-color: {c['border']}; }}
    QPushButton#Primary {{ background: {c['accent']}; color: {c['accent_text']}; border: none; }}
    QPushButton#Primary:hover {{ background: #FFB840; }}
    QPushButton#Danger {{ background: transparent; color: {c['bad']}; border: 1px solid {c['bad']}; }}
    QPushButton#Ghost {{ background: transparent; border: none; padding: 6px; }}
    QLineEdit, QComboBox, QSpinBox, QDoubleSpinBox, QTextEdit, QPlainTextEdit, QDateEdit {{
        background: {c['input']}; border: 1px solid {c['border']}; border-radius: 9px; padding: 7px 10px;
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
        border-bottom: 1px solid {c['border']}; padding: 8px 6px; font-weight: 700; }}
    QTableCornerButton::section {{ background: {c['panel']}; border: none; }}
    QScrollBar:vertical {{ background: transparent; width: 10px; margin: 2px; }}
    QScrollBar::handle:vertical {{ background: {c['border']}; border-radius: 4px; min-height: 30px; }}
    QScrollBar:horizontal {{ background: transparent; height: 10px; margin: 2px; }}
    QScrollBar::handle:horizontal {{ background: {c['border']}; border-radius: 4px; min-width: 30px; }}
    QScrollBar::add-line, QScrollBar::sub-line {{ width: 0; height: 0; }}
    QTabWidget::pane {{ border: none; }}
    QTabBar::tab {{ background: transparent; color: {c['muted']}; padding: 9px 18px; border-bottom: 2px solid transparent; }}
    QTabBar::tab:selected {{ color: {c['text']}; border-bottom: 2px solid {c['accent']}; font-weight: 700; }}
    QCheckBox {{ background: transparent; spacing: 8px; }}
    QGroupBox {{ border: 1px solid {c['border']}; border-radius: 12px; margin-top: 14px; padding: 12px; font-weight: 700; }}
    QGroupBox::title {{ subcontrol-origin: margin; subcontrol-position: top center; padding: 0 6px; }}
    QDialog {{ background: {c['panel']}; }}
    QProgressBar {{ background: {c['input']}; border: 1px solid {c['border']}; border-radius: 6px; height: 10px;
        text-align: center; }}
    QProgressBar::chunk {{ background: {c['accent']}; border-radius: 6px; }}
    QSplitter::handle {{ background: {c['border']}; }}
    #Hero {{ border: none; border-radius: 22px;
        background: qlineargradient(x1:1, y1:0, x2:0, y2:1, stop:0 #F5A524, stop:0.55 #F97316, stop:1 #E11D48); }}
    #Hero QLabel {{ background: transparent; color: #1A0E02; }}
    #HeroTitle {{ font-size: 26px; font-weight: 800; color: #1A0E02; }}
    #HeroSub {{ font-size: 14px; color: #3B1F05; }}
    #Chip {{ background: rgba(255,255,255,0.28); border-radius: 13px; padding: 6px 12px; font-weight: 700; }}
    QPushButton#HeroBtn {{ background: rgba(255,255,255,0.22); color: #1A0E02; border: 1px solid rgba(255,255,255,0.45);
        border-radius: 12px; padding: 10px 16px; font-weight: 700; }}
    QPushButton#HeroBtn:hover {{ background: rgba(255,255,255,0.4); }}
    #NavSection {{ color: #5E6B85; font-size: 11px; font-weight: 700; padding: 10px 26px 2px 0; background: transparent; }}
    #PageBadge {{ border-radius: 14px; }}
    #Card:hover {{ border-color: {c['sel']}; }}
    QProgressBar#Thin {{ height: 8px; border: none; background: {c['card2']}; border-radius: 4px; }}
    QProgressBar#Thin::chunk {{ border-radius: 4px; background: qlineargradient(x1:1, y1:0, x2:0, y2:0,
        stop:0 #F5A524, stop:1 #E11D48); }}
    #Toast {{ background: {c['card2']}; border: 1px solid {c['accent']}; border-radius: 12px; padding: 10px 18px; }}
    """


def qcolor(key: str) -> QColor:
    return QColor(_current[key])


AVATAR_COLORS = ["#F5A524", "#38BDF8", "#22C55E", "#A78BFA", "#F472B6", "#FB7185", "#2DD4BF", "#FACC15"]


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
