"""کنترل پروژه: machine list and daily project report (user, 1405/09/14)

Revision ID: 0005
Revises: 0004
"""
from datetime import datetime

import sqlalchemy as sa
from alembic import op

revision = "0005"
down_revision = "0004"
branch_labels = None
depends_on = None

# from «گزارش روزانه عملکرد مهر ماه.xlsx»: name, unit, kind, total, فعال on 1405/07/30
MACHINES = [("دیگ بخار ظرفیت 2 تن", "دستگاه", "equipment", 2, 1), ("برش آرماتور", "دستگاه", "equipment", 2, 2),
            ("خم کن آرماتور", "دستگاه", "equipment", 1, 1), ("خاموت زن", "دستگاه", "equipment", 9, 5),
            ("رکتیفایر 3 فاز", "دستگاه", "equipment", 4, 4), ("موتور جوش تک فاز", "دستگاه", "equipment", 3, 3),
            ("قالب 15 متری", "عدد", "count", 0, 72), ("چادر برزنتی", "عدد", "count", 0, 18),
            ("کانکس", "عدد", "equipment", 2, 2), ("کانتینر انبار  و متریال", "عدد", "equipment", 1, 1)]


def upgrade() -> None:
    ts = [sa.Column("created_at", sa.DateTime()), sa.Column("updated_at", sa.DateTime())]
    machine = op.create_table(
        "machine", sa.Column("id", sa.Integer(), primary_key=True), sa.Column("name", sa.String(100), nullable=False),
        sa.Column("unit", sa.String(20), nullable=False), sa.Column("kind", sa.String(10), nullable=False),
        sa.Column("total", sa.Integer(), nullable=False), sa.Column("default_active", sa.Integer(), nullable=False),
        sa.Column("sort", sa.Integer(), nullable=False), sa.Column("active", sa.Boolean(), nullable=False), *ts)
    op.create_table("project_day", sa.Column("day", sa.Date(), primary_key=True), sa.Column("problems", sa.Text()),
                    sa.Column("machines", sa.Text()), *[c.copy() for c in ts])
    now = datetime.now()
    op.bulk_insert(machine, [dict(name=n, unit=u, kind=k, total=t, default_active=a, sort=i, active=True,
                                  created_at=now, updated_at=now) for i, (n, u, k, t, a) in enumerate(MACHINES)])


def downgrade() -> None:
    op.drop_table("project_day")
    op.drop_table("machine")
