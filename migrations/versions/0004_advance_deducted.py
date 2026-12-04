"""مساعده can be ticked «کسر شد» (deducted from pay outside an imported payroll) (user, 1405/09/14)

Revision ID: 0004
Revises: 0003
"""
import sqlalchemy as sa
from alembic import op

revision = "0004"
down_revision = "0003"
branch_labels = None
depends_on = None


def upgrade() -> None:
    with op.batch_alter_table("advance") as b:
        b.add_column(sa.Column("deducted_on", sa.Date(), nullable=True))


def downgrade() -> None:
    with op.batch_alter_table("advance") as b:
        b.drop_column("deducted_on")
