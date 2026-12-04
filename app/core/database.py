"""Engine, sessions, safe startup (backup → migrate → seed)."""
import logging
from contextlib import contextmanager
from pathlib import Path

from alembic import command
from alembic.config import Config
from alembic.runtime.migration import MigrationContext
from alembic.script import ScriptDirectory
from sqlalchemy import create_engine, event
from sqlalchemy.engine import Engine
from sqlalchemy.orm import Session, sessionmaker

from app.core import config

log = logging.getLogger("pile.db")
_engine: Engine | None = None
_Session: sessionmaker | None = None


def make_engine(path: Path) -> Engine:
    eng = create_engine(f"sqlite:///{path}", connect_args={"timeout": 15})

    @event.listens_for(eng, "connect")
    def _pragmas(dbapi_conn, _):
        cur = dbapi_conn.cursor()
        cur.execute("PRAGMA foreign_keys=ON")
        cur.execute("PRAGMA journal_mode=DELETE")  # single file: safe to copy the folder when the app is closed
        cur.execute("PRAGMA synchronous=FULL")
        cur.close()

    return eng


def alembic_config(engine: Engine) -> Config:
    cfg = Config()
    cfg.set_main_option("script_location", str(config.migrations_dir()).replace("%", "%%"))
    return cfg  # no URL: the app always passes its own connection (configparser chokes on % in paths)


def current_revision(engine: Engine) -> str | None:
    with engine.connect() as c:
        return MigrationContext.configure(c).get_current_revision()


def head_revision(engine: Engine) -> str:
    return ScriptDirectory.from_config(alembic_config(engine)).get_current_head()


def upgrade(engine: Engine) -> None:
    cfg = alembic_config(engine)
    with engine.begin() as conn:
        cfg.attributes["connection"] = conn
        command.upgrade(cfg, "head")


def init_database() -> Engine:
    """Open (never overwrite) the DB beside the exe; back up before any migration; seed defaults."""
    global _engine, _Session
    from app.services import backup_service, seed_service  # late import: they need this module

    config.ensure_dirs()
    path = config.db_path()
    existed = path.exists() and path.stat().st_size > 0
    engine = make_engine(path)
    if existed:
        cur, head = current_revision(engine), head_revision(engine)
        if cur != head:
            if cur is None:
                engine.dispose()
                raise RuntimeError(f"فایل {path.name} دیتابیس این برنامه نیست یا خراب است. آن را جابه‌جا کنید و دوباره اجرا کنید.")
            log.info("Migrating %s -> %s", cur, head)
            backup_service.backup_file(path, "pre_migration")
            upgrade(engine)
    else:
        log.info("Creating new database at %s", path)
        upgrade(engine)

    _engine, _Session = engine, sessionmaker(engine, expire_on_commit=False)
    with session_scope() as s:
        seed_service.seed_defaults(s)
    return engine


def dispose() -> None:
    global _engine, _Session
    if _engine is not None:
        _engine.dispose()
    _engine, _Session = None, None


def engine() -> Engine:
    assert _engine is not None, "init_database() not called"
    return _engine


@contextmanager
def session_scope():
    """One transaction: commit on success, roll back everything on any error."""
    assert _Session is not None, "init_database() not called"
    s: Session = _Session()
    try:
        yield s
        s.commit()
    except Exception:
        s.rollback()
        raise
    finally:
        s.close()
