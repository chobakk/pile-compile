"""ناهار per person per day for contractors who get lunch only on request (خوشرو) (user, 1405/09/14)

Revision ID: 0006
Revises: 0005
"""
import sqlalchemy as sa
from alembic import op

revision = "0006"
down_revision = "0005"
branch_labels = None
depends_on = None


def upgrade() -> None:
    with op.batch_alter_table("attendance") as b:
        b.add_column(sa.Column("lunch", sa.Boolean(), nullable=False, server_default=sa.false()))


def downgrade() -> None:
    with op.batch_alter_table("attendance") as b:
        b.drop_column("lunch")
