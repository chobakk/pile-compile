from alembic import context
from sqlalchemy import engine_from_config, pool

from app.models import Base

target_metadata = Base.metadata
cfg = context.config


def run():
    conn = cfg.attributes.get("connection")
    if conn is not None:  # called from the app: reuse its transaction
        context.configure(connection=conn, target_metadata=target_metadata, render_as_batch=True)
        with context.begin_transaction():
            context.run_migrations()
        return
    eng = engine_from_config(cfg.get_section(cfg.config_ini_section) or {"sqlalchemy.url": cfg.get_main_option("sqlalchemy.url")},
                             prefix="sqlalchemy.", poolclass=pool.NullPool)
    with eng.connect() as c:
        context.configure(connection=c, target_metadata=target_metadata, render_as_batch=True)
        with context.begin_transaction():
            context.run_migrations()


run()
