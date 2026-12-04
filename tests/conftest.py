import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))


def make_nid(base9: str) -> str:
    """Valid Iranian national ID from 9 digits (computes the check digit)."""
    s = sum(int(base9[i]) * (10 - i) for i in range(9)) % 11
    return base9 + str(s if s < 2 else 11 - s)


@pytest.fixture()
def db(tmp_path, monkeypatch):
    """A fresh, migrated, seeded database in its own folder (like a fresh copy of the portable app)."""
    monkeypatch.setenv("PILE_COMPILE_HOME", str(tmp_path))
    from app.core import database
    database.dispose()
    database.init_database()
    yield tmp_path
    database.dispose()
