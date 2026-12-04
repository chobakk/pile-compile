import logging
import sys
from logging.handlers import RotatingFileHandler

from app.core import config

log = logging.getLogger("pile")


def setup_logging() -> None:
    root = logging.getLogger()
    if any(isinstance(h, RotatingFileHandler) for h in root.handlers):
        return
    root.setLevel(logging.INFO)
    fh = RotatingFileHandler(config.logs_dir() / "pile-compile.log", maxBytes=2_000_000, backupCount=5, encoding="utf-8")
    fh.setFormatter(logging.Formatter("%(asctime)s %(levelname)s %(name)s: %(message)s"))
    root.addHandler(fh)

    def excepthook(t, v, tb):
        log.critical("Unhandled exception", exc_info=(t, v, tb))
        sys.__excepthook__(t, v, tb)

    sys.excepthook = excepthook
