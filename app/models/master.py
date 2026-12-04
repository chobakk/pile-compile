"""Master data: contractors, employees, pile/basket types, material sizes, work items."""
from datetime import date

from sqlalchemy import JSON, Boolean, Date, Float, ForeignKey, Integer, String, Text, UniqueConstraint
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.models.base import Base, Timestamps


class Contractor(Base, Timestamps):
    __tablename__ = "contractor"
    id: Mapped[int] = mapped_column(primary_key=True)
    name: Mapped[str] = mapped_column(String(100), unique=True)
    # Trade label used in the employee bank's «کارگاه» column (e.g. «سبد باف»), so imports map to a contractor.
    workshop_label: Mapped[str | None] = mapped_column(String(100), unique=True)
    role: Mapped[str | None] = mapped_column(String(200))
    notes: Mapped[str | None] = mapped_column(Text)
    active: Mapped[bool] = mapped_column(Boolean, default=True)

    employees: Mapped[list["Employee"]] = relationship(back_populates="contractor")


class Employee(Base, Timestamps):
    __tablename__ = "employee"
    id: Mapped[int] = mapped_column(primary_key=True)
    # The key for everything about a person (user decision 2026-12-04). Required and unique.
    national_id: Mapped[str] = mapped_column(String(10), unique=True, index=True)
    name_key: Mapped[str] = mapped_column(String(200), index=True, default="")  # normalized full name for matching
    personnel_no: Mapped[str | None] = mapped_column(String(30))
    first_name: Mapped[str] = mapped_column(String(100))
    last_name: Mapped[str] = mapped_column(String(100))
    father_name: Mapped[str | None] = mapped_column(String(100))
    gender: Mapped[str | None] = mapped_column(String(10))
    birth_date: Mapped[date | None] = mapped_column(Date)
    birth_place: Mapped[str | None] = mapped_column(String(100))
    job_title: Mapped[str | None] = mapped_column(String(100))  # سمت
    job_code: Mapped[str | None] = mapped_column(String(20))
    job_code_title: Mapped[str | None] = mapped_column(String(100))
    contractor_id: Mapped[int | None] = mapped_column(ForeignKey("contractor.id"), index=True)
    mobile: Mapped[str | None] = mapped_column(String(20))
    education: Mapped[str | None] = mapped_column(String(50))
    field_of_study: Mapped[str | None] = mapped_column(String(100))
    marital_status: Mapped[str | None] = mapped_column(String(20))
    children: Mapped[int | None] = mapped_column(Integer)
    address: Mapped[str | None] = mapped_column(Text)
    postal_code: Mapped[str | None] = mapped_column(String(20))
    hire_date: Mapped[date | None] = mapped_column(Date)
    termination_date: Mapped[date | None] = mapped_column(Date)
    referrer: Mapped[str | None] = mapped_column(String(100))
    card_no: Mapped[str | None] = mapped_column(String(20))
    iban: Mapped[str | None] = mapped_column(String(34))
    insurance_no: Mapped[str | None] = mapped_column(String(20))
    notes: Mapped[str | None] = mapped_column(Text)
    active: Mapped[bool] = mapped_column(Boolean, default=True)
    extra: Mapped[dict | None] = mapped_column(JSON)  # every other column of the employee bank, kept verbatim

    contractor: Mapped[Contractor | None] = relationship(back_populates="employees")

    @property
    def full_name(self) -> str:
        return f"{self.first_name} {self.last_name}".strip()


class PileType(Base):
    __tablename__ = "pile_type"
    __table_args__ = (UniqueConstraint("part", "length_m"),)
    id: Mapped[int] = mapped_column(primary_key=True)
    part: Mapped[int] = mapped_column(Integer)
    length_m: Mapped[float] = mapped_column(Float)
    title: Mapped[str] = mapped_column(String(100))
    active: Mapped[bool] = mapped_column(Boolean, default=True)


class BasketType(Base):
    __tablename__ = "basket_type"
    __table_args__ = (UniqueConstraint("part", "length_m"),)
    id: Mapped[int] = mapped_column(primary_key=True)
    part: Mapped[int] = mapped_column(Integer)
    length_m: Mapped[float] = mapped_column(Float)
    title: Mapped[str] = mapped_column(String(100))
    active: Mapped[bool] = mapped_column(Boolean, default=True)


class MaterialSize(Base):
    __tablename__ = "material_size"
    __table_args__ = (UniqueConstraint("kind", "size_mm"),)
    id: Mapped[int] = mapped_column(primary_key=True)
    kind: Mapped[str] = mapped_column(String(20))  # rebar | stirrup
    size_mm: Mapped[int] = mapped_column(Integer)
    active: Mapped[bool] = mapped_column(Boolean, default=True)


class WorkItem(Base):
    """Anything counted in a report: baskets of a type, pours of a pile type, stirrups, welds, services."""
    __tablename__ = "work_item"
    id: Mapped[int] = mapped_column(primary_key=True)
    code: Mapped[str] = mapped_column(String(50), unique=True)
    title: Mapped[str] = mapped_column(String(150))
    group: Mapped[str] = mapped_column(String(30), index=True)  # basket|concrete|rebar_cut|stirrup|box_weld|box_assembly|service|consumption
    unit: Mapped[str] = mapped_column(String(20), default="عدد")
    per_person: Mapped[bool] = mapped_column(Boolean, default=False)
    pile_type_id: Mapped[int | None] = mapped_column(ForeignKey("pile_type.id"))
    basket_type_id: Mapped[int | None] = mapped_column(ForeignKey("basket_type.id"))
    sort: Mapped[int] = mapped_column(Integer, default=0)
    active: Mapped[bool] = mapped_column(Boolean, default=True)
