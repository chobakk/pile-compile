from datetime import date, datetime

from sqlalchemy import inspect
from sqlalchemy.orm import Session

from app.models import AuditLog


def snapshot(obj) -> dict:
    """Column values of a model instance, JSON-safe (dates → ISO)."""
    out = {}
    for attr in inspect(obj).mapper.column_attrs:
        v = getattr(obj, attr.key)
        out[attr.key] = v.isoformat() if isinstance(v, (date, datetime)) else v
    return out


def audit(s: Session, action: str, module: str, record=None, old: dict | None = None, new: dict | None = None,
          reason: str | None = None, summary: str | None = None) -> None:
    if old is not None and new is not None:  # keep only what changed
        keys = [k for k in new if old.get(k) != new.get(k)]
        old, new = {k: old.get(k) for k in keys}, {k: new[k] for k in keys}
    s.add(AuditLog(action=action, module=module,
                   record_type=type(record).__name__ if record is not None else None,
                   record_id=getattr(record, "id", None), old_value=old, new_value=new,
                   reason=reason, summary=summary))
