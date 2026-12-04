from datetime import date, datetime

import jdatetime
from PySide6.QtCharts import (QAreaSeries, QBarCategoryAxis, QBarSet, QChart, QChartView, QLineSeries, QPieSeries,
                              QStackedBarSeries, QValueAxis)
from PySide6.QtCore import Qt
from PySide6.QtGui import QColor, QFont, QLinearGradient, QPainter, QPen
from PySide6.QtWidgets import (QComboBox, QFrame, QGridLayout, QHBoxLayout, QLabel, QListWidget, QListWidgetItem,
                               QProgressBar, QPushButton, QScrollArea, QVBoxLayout, QWidget)

from app.services import production_service as ps
from app.ui import theme
from app.ui.widgets import Card, KpiCard, button
from app.utils.formatting import num
from app.utils.jalali import MONTHS, fa, jalali_month_range, to_jalali_str, today_jalali_long

POUR_LABELS = {"pour_p1_12": "پارت ۱ – ۱۲ متری", "pour_p1_15": "پارت ۱ – ۱۵ متری",
               "pour_p2_12": "پارت ۲ – ۱۲ متری", "pour_p2_15": "پارت ۲ – ۱۵ متری"}
QUICK = [("گزارش روزانه", "clipboard-edit", "ProductionPage"), ("حضور و غیاب", "calendar-check", "AttendancePage"),
         ("مساعده", "cash-fast", "AdvancesPage"), ("ورود از اکسل", "database-import", "ImporterPage"),
         ("پشتیبان‌گیری", "backup-restore", "BackupPage")]


def _range(preset: str) -> tuple[date, date]:
    t = jdatetime.date.today()
    if preset == "today":
        return date.today(), date.today()
    if preset == "month":
        return jalali_month_range(t.year, t.month)
    if preset == "last_month":
        y, m = (t.year, t.month - 1) if t.month > 1 else (t.year - 1, 12)
        return jalali_month_range(y, m)
    if preset == "year":
        return jdatetime.date(t.year, 1, 1).togregorian(), date.today()
    return date(2000, 1, 1), date(2100, 1, 1)


def _greeting() -> str:
    h = datetime.now().hour
    return "صبح بخیر" if h < 12 else "ظهر بخیر" if h < 16 else "عصر بخیر" if h < 20 else "شب بخیر"


class Hero(QFrame):
    """Gradient banner: greeting, date, live chips and quick actions."""

    def __init__(self, page):
        super().__init__()
        self.setObjectName("Hero")
        self.setMinimumHeight(170)
        lay = QHBoxLayout(self)
        lay.setContentsMargins(28, 22, 28, 22)
        col = QVBoxLayout()
        col.setSpacing(6)
        self.title = QLabel()
        self.title.setObjectName("HeroTitle")
        sub = QLabel(today_jalali_long() + "  ·  PILE COMPILE · مدیریت تولید شمع بتنی")
        sub.setObjectName("HeroSub")
        chips = QHBoxLayout()
        chips.setSpacing(8)
        self.chips = [QLabel() for _ in range(3)]
        for c in self.chips:
            c.setObjectName("Chip")
            chips.addWidget(c)
        chips.addStretch()
        acts = QHBoxLayout()
        acts.setSpacing(8)
        for text, ic, target in QUICK:
            b = QPushButton(text)
            b.setObjectName("HeroBtn")
            b.setIcon(theme.icon(ic, "#1A0E02"))
            b.setCursor(Qt.PointingHandCursor)
            b.clicked.connect(lambda _=False, t=target: page.window().open_page(t))
            acts.addWidget(b)
        acts.addStretch()
        for w in (self.title, sub):
            col.addWidget(w)
        col.addLayout(chips)
        col.addStretch()
        col.addLayout(acts)
        lay.addLayout(col, 1)
        art = QLabel()
        art.setPixmap(theme.icon("pillar", "#1A0E02").pixmap(120, 120))
        art.setStyleSheet("background: rgba(255,255,255,0.18); border-radius: 60px;")
        art.setFixedSize(150, 150)
        art.setAlignment(Qt.AlignCenter)
        lay.addWidget(art, 0, Qt.AlignVCenter)

    def set(self, d: dict, total_pours: float):
        self.title.setText(f"{_greeting()} 👋")
        self.chips[0].setText(fa(f"👷  {d['active_employees']} پرسنل فعال"))
        self.chips[1].setText(fa(f"✅  امروز {d['today_present']} نفر حاضر"))
        self.chips[2].setText(fa(f"🏗  {num(total_pours)} شمع در بازه"))


class DashboardPage(QWidget):
    title, subtitle = "داشبورد", "نمای کلی تولید و نیروی انسانی؛ همه اعداد از دیتابیس محاسبه می‌شوند"

    def __init__(self):
        super().__init__()
        outer = QVBoxLayout(self)
        outer.setContentsMargins(0, 0, 0, 0)
        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setFrameShape(QScrollArea.NoFrame)
        outer.addWidget(scroll)
        body = QWidget()
        scroll.setWidget(body)
        lay = QVBoxLayout(body)
        lay.setContentsMargins(24, 18, 24, 24)
        lay.setSpacing(16)

        self.hero = Hero(self)
        lay.addWidget(self.hero)

        bar = QHBoxLayout()
        self.preset = QComboBox()
        for text, key in [("از ابتدای سال", "year"), ("این ماه", "month"), ("ماه قبل", "last_month"),
                          ("امروز", "today"), ("همه زمان‌ها", "all")]:
            self.preset.addItem(text, key)
        self.preset.currentIndexChanged.connect(self.refresh)
        self.range_lbl = QLabel()
        self.range_lbl.setObjectName("Muted")
        bar.addWidget(QLabel("بازه:"))
        bar.addWidget(self.preset)
        bar.addWidget(self.range_lbl)
        bar.addStretch()
        r = button("بروزرسانی", "refresh")
        r.clicked.connect(self.refresh)
        bar.addWidget(r)
        lay.addLayout(bar)

        c = theme.colors()
        grid = QGridLayout()
        grid.setSpacing(14)
        self.k_pours = KpiCard("شمع بتن‌ریزی‌شده", "pillar", c["accent"], "عدد – در بازه")
        self.k_meters = KpiCard("متراژ بتن‌ریزی", "ruler", "#38BDF8", "متر طول شمع – در بازه")
        self.k_baskets = KpiCard("سبد بافته‌شده", "basket", "#22C55E", "عدد – در بازه (جدا از شمع)")
        self.k_people = KpiCard("پرسنل فعال", "account-hard-hat", "#A78BFA", "کل – امروز")
        self.k_present = KpiCard("نفر-روز حضور", "calendar-check", "#F472B6", "از حضور و غیاب – در بازه")
        self.k_heads = KpiCard("نفر-روز پیمانکاران", "account-group", "#FB7185", "از گزارش روزانه – در بازه")
        self.k_trans = KpiCard("سرویس ایاب‌وذهاب", "bus", "#F59E0B", "خوشرو – در بازه")
        self.k_p1 = KpiCard("پارت ۱", "numeric-1-box", "#38BDF8", "شمع بتن‌ریزی – در بازه")
        self.k_p2 = KpiCard("پارت ۲", "numeric-2-box", "#22C55E", "شمع بتن‌ریزی – در بازه")
        for i, k in enumerate([self.k_pours, self.k_meters, self.k_baskets, self.k_people,
                               self.k_p1, self.k_p2, self.k_present, self.k_heads]):
            grid.addWidget(k, i // 4, i % 4)
        lay.addLayout(grid)

        row = QHBoxLayout()
        row.setSpacing(14)
        self.chart_card = Card("بتن‌ریزی ماهانه به تفکیک پارت و طول", "chart-bar")
        self.chart = self._view(340)
        self.chart_card.lay.addWidget(self.chart)
        row.addWidget(self.chart_card, 3)
        side = QVBoxLayout()
        side.setSpacing(14)
        self.pie_card = Card("نیروی فعال به تفکیک پیمانکار", "account-group")
        self.pie = self._view(250)
        self.pie_card.lay.addWidget(self.pie)
        side.addWidget(self.pie_card)
        side.addWidget(self.k_trans)
        row.addLayout(side, 2)
        lay.addLayout(row)

        row3 = QHBoxLayout()
        row3.setSpacing(14)
        self.trend_card = Card("روند حضور – ۳۰ روز آخر بازه", "chart-areaspline")
        self.trend = self._view(240)
        self.trend_card.lay.addWidget(self.trend)
        row3.addWidget(self.trend_card, 3)
        self.top_card = Card("پرکارترین‌های تولید پرسنل (روز کار)", "trophy")
        self.top_box = QVBoxLayout()
        self.top_box.setSpacing(8)
        self.top_card.lay.addLayout(self.top_box)
        self.top_card.lay.addStretch()
        row3.addWidget(self.top_card, 2)
        lay.addLayout(row3)

        row2 = QHBoxLayout()
        row2.setSpacing(14)
        self.split_card = Card("جزئیات بازه", "format-list-bulleted")
        self.split = QLabel()
        self.split.setTextFormat(Qt.RichText)
        self.split.setWordWrap(True)
        self.split_card.lay.addWidget(self.split)
        row2.addWidget(self.split_card, 1)
        self.act_card = Card("فعالیت‌های اخیر", "history")
        self.activity = QListWidget()
        self.activity.setMinimumHeight(220)
        self.activity.setStyleSheet("QListWidget{border:none;background:transparent}")
        self.act_card.lay.addWidget(self.activity)
        row2.addWidget(self.act_card, 1)
        lay.addLayout(row2)
        self.refresh()

    @staticmethod
    def _view(h):
        v = QChartView()
        v.setRenderHint(QPainter.Antialiasing)
        v.setMinimumHeight(h)
        v.setStyleSheet("background: transparent")
        return v

    def refresh(self):
        start, end = _range(self.preset.currentData())
        self.range_lbl.setText("" if self.preset.currentData() == "all" else
                               fa(f"{to_jalali_str(start)} تا {to_jalali_str(end)}"))
        d = ps.dashboard(start, end)
        pours, baskets = d["pours"], d["baskets"]
        total = sum(pours.values())
        self.hero.set(d, total)
        meters = sum(q * (15 if code.endswith("_15") else 12) for code, q in pours.items())
        self.k_pours.set(total)
        self.k_meters.set(meters)
        self.k_baskets.set(sum(baskets.values()))
        self.k_people.set(d["active_employees"])
        self.k_present.set(d["present_person_days"])
        self.k_heads.set(sum(v or 0 for v in d["headcount_days"].values()))
        self.k_trans.set(d["transport"], f"هزینه: {num(d['transport'] * ps.service_price())} ریال")
        self.k_p1.set(sum(q for c, q in pours.items() if c.startswith("pour_p1")))
        self.k_p2.set(sum(q for c, q in pours.items() if c.startswith("pour_p2")))

        c = theme.colors()
        lines = ["<b>بتن‌ریزی (دورقی):</b><br>" + "<br>".join(
            f"&nbsp;&nbsp;{POUR_LABELS[k]}: <b>{num(pours.get(k, 0))}</b>" for k in POUR_LABELS)]
        lines.append("<br><b>سبدبافی (خوشرو):</b><br>" + "<br>".join(
            f"&nbsp;&nbsp;سبد {POUR_LABELS[k]}: <b>{num(baskets.get(k.replace('pour', 'basket'), 0))}</b>"
            for k in POUR_LABELS))
        if d["headcount_days"]:
            lines.append("<br><b>نفر-روز ثبت‌شده در گزارش‌ها:</b> " + "، ".join(
                f"{k}: {num(v or 0)}" for k, v in d["headcount_days"].items()))
        self.split.setText(f"<div style='color:{c['text']};line-height:160%'>{''.join(lines)}</div>")

        self._bar(d["monthly_pours"])
        self._pie(d["workforce"])
        self._trend(d["present_per_day"])
        self._top(d["top_piecework"])
        self.activity.clear()
        for at, text in d["recent"]:
            self.activity.addItem(QListWidgetItem(theme.icon("circle-medium", c["accent"]),
                                                  f"{text}   ·   {fa(to_jalali_str(at, True))}"))
        if not d["recent"]:
            self.activity.addItem("هنوز فعالیتی ثبت نشده است")

    def _style(self, chart: QChart):
        c = theme.colors()
        chart.setBackgroundBrush(QColor(c["card"]))
        chart.setBackgroundRoundness(0)
        chart.setTitleBrush(QColor(c["text"]))
        chart.legend().setLabelColor(QColor(c["text"]))
        chart.legend().setFont(QFont("Vazirmatn", 9))
        chart.setAnimationOptions(QChart.SeriesAnimations)
        chart.setAnimationDuration(700)
        chart.layout().setContentsMargins(0, 0, 0, 0)

    def _axes(self, *axes):
        for a in axes:
            a.setLabelsColor(QColor(theme.colors()["muted"]))
            a.setGridLineColor(QColor(theme.colors()["border"]))
            a.setLabelsFont(QFont("Vazirmatn", 9))

    def _bar(self, monthly: dict):
        chart = QChart()
        self._style(chart)
        series = QStackedBarSeries()
        series.setBarWidth(0.6)
        for i, (code, label) in enumerate(POUR_LABELS.items()):
            s = QBarSet(label)
            s.setColor(QColor(theme.CHART_COLORS[i]))
            s.setBorderColor(QColor(theme.CHART_COLORS[i]))
            for k in monthly:
                s.append(monthly[k].get(code, 0))
            series.append(s)
        chart.addSeries(series)
        ax = QBarCategoryAxis()
        ax.append([f"{MONTHS[m - 1]} {fa(y % 100)}" for (y, m) in monthly] or ["—"])
        ay = QValueAxis()
        ay.setLabelFormat("%d")
        self._axes(ax, ay)
        chart.addAxis(ax, Qt.AlignBottom)
        chart.addAxis(ay, Qt.AlignLeft)
        series.attachAxis(ax)
        series.attachAxis(ay)
        chart.legend().setAlignment(Qt.AlignBottom)
        self.chart.setChart(chart)

    def _pie(self, workforce: dict):
        chart = QChart()
        self._style(chart)
        s = QPieSeries()
        s.setHoleSize(0.58)
        for i, (name, n) in enumerate(workforce.items()):
            sl = s.append(f"{name} ({fa(n)})", n)
            sl.setColor(QColor(theme.CHART_COLORS[i % len(theme.CHART_COLORS)]))
            sl.setBorderColor(QColor(theme.colors()["card"]))
            sl.setBorderWidth(3)
        chart.addSeries(s)
        chart.legend().setAlignment(Qt.AlignRight)
        self.pie.setChart(chart)

    def _trend(self, points: list):
        chart = QChart()
        self._style(chart)
        chart.legend().hide()
        upper, lower = QLineSeries(), QLineSeries()
        for i, (_, n) in enumerate(points):
            upper.append(i, n)
            lower.append(i, 0)
        area = QAreaSeries(upper, lower)
        self._keep = (upper, lower)  # QAreaSeries doesn't own its lines; without this Python frees them → crash
        g = QLinearGradient(0, 0, 0, 240)
        g.setColorAt(0, QColor(34, 197, 94, 170))
        g.setColorAt(1, QColor(34, 197, 94, 10))
        area.setBrush(g)
        area.setPen(QPen(QColor("#22C55E"), 2.5))
        chart.addSeries(area)
        ax, ay = QValueAxis(), QValueAxis()
        ax.setRange(0, max(len(points) - 1, 1))
        ax.setLabelsVisible(False)
        ax.setGridLineVisible(False)
        ay.setLabelFormat("%d")
        ay.setRange(0, max([n for _, n in points] + [5]) * 1.15)
        self._axes(ax, ay)
        chart.addAxis(ax, Qt.AlignBottom)
        chart.addAxis(ay, Qt.AlignLeft)
        area.attachAxis(ax)
        area.attachAxis(ay)
        if points:
            chart.setTitle(fa(f"{to_jalali_str(points[0][0])}  →  {to_jalali_str(points[-1][0])}   ·   "
                              f"بیشترین: {max(n for _, n in points)} نفر"))
            chart.setTitleFont(QFont("Vazirmatn", 9))
            chart.setTitleBrush(QColor(theme.colors()["muted"]))
        self.trend.setChart(chart)

    def _top(self, top: list):
        while self.top_box.count():
            it = self.top_box.takeAt(0)
            if it.widget():
                it.widget().deleteLater()
        best = max([n for *_, n in top] + [1])
        medals = ["🥇", "🥈", "🥉"]
        for i, (name, job, n) in enumerate(top):
            w = QWidget()
            h = QHBoxLayout(w)
            h.setContentsMargins(0, 0, 0, 0)
            av = QLabel()
            av.setPixmap(theme.avatar(name, 18))
            col = QVBoxLayout()
            col.setSpacing(3)
            t = QLabel(f"{medals[i] if i < 3 else '  '}  <b>{name}</b>  <span style='color:{theme.colors()['muted']}'>"
                       f"{job or ''}</span>")
            bar = QProgressBar()
            bar.setObjectName("Thin")
            bar.setTextVisible(False)
            bar.setFixedHeight(8)
            bar.setRange(0, best)
            bar.setValue(n)
            col.addWidget(t)
            col.addWidget(bar)
            val = QLabel(fa(f"{n} روز"))
            val.setObjectName("Muted")
            h.addWidget(av)
            h.addLayout(col, 1)
            h.addWidget(val)
            self.top_box.addWidget(w)
        if not top:
            e = QLabel("در این بازه تولید پرسنل ثبت نشده")
            e.setObjectName("Muted")
            self.top_box.addWidget(e)
