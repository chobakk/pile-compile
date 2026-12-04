"""کنترل پروژه: machines on site and the daily project report (problems text + machine counts)."""
from datetime import date

from sqlalchemy import Boolean, Date, Integer, String, Text
from sqlalchemy.orm import Mapped, mapped_column

from app.models.base import Base, Timestamps


class Machine(Base, Timestamps):
    """A line of «ماشین آلات». kind 'equipment': فعال of total, آماده به کار = total − فعال; 'count': just a count."""
    __tablename__ = "machine"
    id: Mapped[int] = mapped_column(primary_key=True)
    name: Mapped[str] = mapped_column(String(100))
    unit: Mapped[str] = mapped_column(String(20), default="دستگاه")
    kind: Mapped[str] = mapped_column(String(10), default="equipment")
    total: Mapped[int] = mapped_column(Integer, default=0)
    default_active: Mapped[int] = mapped_column(Integer, default=0)  # used until a day's count is saved
    sort: Mapped[int] = mapped_column(Integer, default=0)
    active: Mapped[bool] = mapped_column(Boolean, default=True)


class ProjectDay(Base, Timestamps):
    """The parts of a day's project report the database cannot work out: موانع و مشکلات and machine counts."""
    __tablename__ = "project_day"
    day: Mapped[date] = mapped_column(Date, primary_key=True)
    problems: Mapped[str | None] = mapped_column(Text)
    machines: Mapped[str | None] = mapped_column(Text)  # JSON {machine_id: فعال}; missing ids carry the last saved day
