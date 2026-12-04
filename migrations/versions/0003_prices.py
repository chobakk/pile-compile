"""rebar cutting is counted per bundle (user, 1405/09/13); the rates themselves are seeded (seed_service)

Revision ID: 0003
Revises: 0002
"""
import sqlalchemy as sa
from alembic import op

revision = "0003"
down_revision = "0002"
branch_labels = None
depends_on = None

def upgrade() -> None:
    conn = op.get_bind()
    conn.execute(sa.text("UPDATE work_item SET unit = 'بندل' WHERE \"group\" = 'rebar_cut'"))


def downgrade() -> None:
    op.get_bind().execute(sa.text("UPDATE work_item SET unit = 'عدد' WHERE \"group\" = 'rebar_cut'"))
