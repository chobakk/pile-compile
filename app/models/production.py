"""Production, attendance and money records. Tables are created now; their screens arrive in phases 3-4."""
from datetime import date, datetime

from sqlalchemy import (Boolean, CheckConstraint, Date, DateTime, Float, ForeignKey, Integer, String, Text,
                        UniqueConstraint)
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.models.base import Base, Timestamps, now

PILE_STATUSES = ["pending", "in_production", "curing", "cured", "mold_opened", "numbered", "ready", "rejected"]


class DailyReport(Base, Timestamps):
    """One contractor's daily form (سبد بافی / بتن ریزی): headcount, services, problems + quantity lines."""
    __tablename__ = "daily_report"
    __table_args__ = (UniqueConstraint("report_date", "contractor_id"),
                      CheckConstraint("headcount >= 0", name="headcount_nonneg"),
                      CheckConstraint("transport_count >= 0", name="transport_nonneg"))
    id: Mapped[int] = mapped_column(primary_key=True)
    report_date: Mapped[date] = mapped_column(Date, index=True)
    contractor_id: Mapped[int] = mapped_column(ForeignKey("contractor.id"), index=True)
    headcount: Mapped[int | None] = mapped_column(Integer)
    transport_count: Mapped[int | None] = mapped_column(Integer)
    problems: Mapped[str | None] = mapped_column(Text)
    notes: Mapped[str | None] = mapped_column(Text)
    lines: Mapped[list["DailyReportLine"]] = relationship(cascade="all, delete-orphan")


class DailyReportLine(Base):
    __tablename__ = "daily_report_line"
    __table_args__ = (UniqueConstraint("report_id", "work_item_id"),
                      CheckConstraint("quantity >= 0", name="qty_nonneg"))
    id: Mapped[int] = mapped_column(primary_key=True)
    report_id: Mapped[int] = mapped_column(ForeignKey("daily_report.id", ondelete="CASCADE"))
    work_item_id: Mapped[int] = mapped_column(ForeignKey("work_item.id"))
    quantity: Mapped[float] = mapped_column(Float)


class PieceworkEntry(Base, Timestamps):
    """Per-person daily count (برش، خاموت، فول جوش، مونتاژ)."""
    __tablename__ = "piecework_entry"
    __table_args__ = (UniqueConstraint("work_date", "employee_id", "work_item_id"),
                      CheckConstraint("quantity >= 0", name="qty_nonneg"))
    id: Mapped[int] = mapped_column(primary_key=True)
    work_date: Mapped[date] = mapped_column(Date, index=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employee.id"), index=True)
    work_item_id: Mapped[int] = mapped_column(ForeignKey("work_item.id"))
    quantity: Mapped[float] = mapped_column(Float)
    notes: Mapped[str | None] = mapped_column(Text)


class Attendance(Base, Timestamps):
    __tablename__ = "attendance"
    __table_args__ = (UniqueConstraint("work_date", "employee_id"),
                      CheckConstraint("status in ('present','absent','leave','mission')", name="status_valid"))
    id: Mapped[int] = mapped_column(primary_key=True)
    work_date: Mapped[date] = mapped_column(Date, index=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employee.id"), index=True)
    status: Mapped[str] = mapped_column(String(10), default="present")
    notes: Mapped[str | None] = mapped_column(Text)
    lunch: Mapped[bool] = mapped_column(Boolean, default=False)  # ناهار asked for (only matters for LUNCH_OPT_IN contractors)


class Price(Base):
    """Effective-dated unit price of a work item. Rows are never edited in place: a correction closes the old row."""
    __tablename__ = "price"
    __table_args__ = (CheckConstraint("basis in ('per_piece','per_meter')", name="basis_valid"),)
    id: Mapped[int] = mapped_column(primary_key=True)
    work_item_id: Mapped[int] = mapped_column(ForeignKey("work_item.id"), index=True)
    unit_price: Mapped[int] = mapped_column(Integer)  # rial
    basis: Mapped[str] = mapped_column(String(10), default="per_piece")
    effective_from: Mapped[date] = mapped_column(Date)
    effective_to: Mapped[date | None] = mapped_column(Date)
    notes: Mapped[str | None] = mapped_column(Text)
    created_at: Mapped[datetime] = mapped_column(DateTime, default=now)


class WageRate(Base):
    __tablename__ = "wage_rate"
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employee.id"), index=True)
    daily_wage: Mapped[int] = mapped_column(Integer)  # rial
    effective_from: Mapped[date] = mapped_column(Date)
    effective_to: Mapped[date | None] = mapped_column(Date)
    notes: Mapped[str | None] = mapped_column(Text)
    created_at: Mapped[datetime] = mapped_column(DateTime, default=now)


class PayrollRecord(Base, Timestamps):
    """One person's monthly payroll (کارکرد ماهانه). Imported history keeps the sheet's own numbers verbatim."""
    __tablename__ = "payroll_record"
    __table_args__ = (UniqueConstraint("employee_id", "year", "month"),)
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employee.id"), index=True)
    year: Mapped[int] = mapped_column(Integer)   # Jalali
    month: Mapped[int] = mapped_column(Integer)  # Jalali 1..12
    daily_wage: Mapped[int | None] = mapped_column(Integer)
    contract_days: Mapped[float | None] = mapped_column(Float)      # کارکرد کنتراتی (روز)
    attendance_days: Mapped[float | None] = mapped_column(Float)    # کارکرد روزانه
    disciplinary_h: Mapped[float | None] = mapped_column(Float)
    hourly_deduction_h: Mapped[float | None] = mapped_column(Float)
    incentive_ot_h: Mapped[float | None] = mapped_column(Float)
    hourly_ot_h: Mapped[float | None] = mapped_column(Float)
    final_hours: Mapped[float | None] = mapped_column(Float)
    piecework_amount: Mapped[int | None] = mapped_column(Integer)   # کارکرد کنتراتی (ریال)
    advance: Mapped[int | None] = mapped_column(Integer)            # مساعده
    final_pay: Mapped[int | None] = mapped_column(Integer)
    source: Mapped[str] = mapped_column(String(20), default="import")
    notes: Mapped[str | None] = mapped_column(Text)


class Advance(Base, Timestamps):
    """مساعده: money paid to a person ahead of salary. Deducted from that month's pay (user, 1405/09/13)."""
    __tablename__ = "advance"
    __table_args__ = (CheckConstraint("amount > 0", name="amount_positive"),)
    id: Mapped[int] = mapped_column(primary_key=True)
    employee_id: Mapped[int] = mapped_column(ForeignKey("employee.id"), index=True)
    paid_on: Mapped[date] = mapped_column(Date, index=True)
    amount: Mapped[int] = mapped_column(Integer)  # rial
    account: Mapped[str | None] = mapped_column(String(100))  # کارت / حساب / شبا
    receipt: Mapped[str | None] = mapped_column(String(200))
    notes: Mapped[str | None] = mapped_column(Text)
    source: Mapped[str] = mapped_column(String(20), default="manual")
    deducted_on: Mapped[date | None] = mapped_column(Date)  # ticked «کسر شد» by hand (no imported payroll that month)


class Pile(Base, Timestamps):
    __tablename__ = "pile"
    __table_args__ = (CheckConstraint(f"status in {tuple(PILE_STATUSES)}", name="status_valid"),
                      CheckConstraint("status != 'rejected' or rejection_reason is not null", name="reject_reason"))
    id: Mapped[int] = mapped_column(primary_key=True)
    pile_number: Mapped[str | None] = mapped_column(String(50), unique=True)
    pile_type_id: Mapped[int] = mapped_column(ForeignKey("pile_type.id"))
    basket_type_id: Mapped[int | None] = mapped_column(ForeignKey("basket_type.id"))
    contractor_id: Mapped[int | None] = mapped_column(ForeignKey("contractor.id"))
    production_date: Mapped[date | None] = mapped_column(Date, index=True)
    status: Mapped[str] = mapped_column(String(20), default="pending", index=True)
    rejection_reason: Mapped[str | None] = mapped_column(Text)
    notes: Mapped[str | None] = mapped_column(Text)


class ProductionEvent(Base):
    """Append-only lifecycle history of a pile."""
    __tablename__ = "production_event"
    id: Mapped[int] = mapped_column(primary_key=True)
    pile_id: Mapped[int] = mapped_column(ForeignKey("pile.id"), index=True)
    from_status: Mapped[str | None] = mapped_column(String(20))
    to_status: Mapped[str] = mapped_column(String(20))
    started_at: Mapped[datetime | None] = mapped_column(DateTime)
    completed_at: Mapped[datetime | None] = mapped_column(DateTime)
    operator: Mapped[str | None] = mapped_column(String(100))
    is_override: Mapped[bool] = mapped_column(Boolean, default=False)
    reason: Mapped[str | None] = mapped_column(Text)
    created_at: Mapped[datetime] = mapped_column(DateTime, default=now)


class CuringRecord(Base, Timestamps):
    __tablename__ = "curing_record"
    id: Mapped[int] = mapped_column(primary_key=True)
    pile_id: Mapped[int | None] = mapped_column(ForeignKey("pile.id"), index=True)
    started_at: Mapped[datetime] = mapped_column(DateTime)
    steam_target_h: Mapped[float] = mapped_column(Float)
    total_target_h: Mapped[float] = mapped_column(Float)
    steam_ended_at: Mapped[datetime | None] = mapped_column(DateTime)
    total_ended_at: Mapped[datetime | None] = mapped_column(DateTime)
    confirmed: Mapped[bool] = mapped_column(Boolean, default=False)
    operator: Mapped[str | None] = mapped_column(String(100))
    notes: Mapped[str | None] = mapped_column(Text)
