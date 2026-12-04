from app.core.database import session_scope
from app.models import AppSetting
from app.services.audit_service import audit


def get(key: str, default=None):
    with session_scope() as s:
        row = s.get(AppSetting, key)
        return row.value if row else default


def set_value(key: str, value) -> None:
    with session_scope() as s:
        row = s.get(AppSetting, key)
        old = row.value if row else None
        if old == value:
            return
        if row:
            row.value = value
        else:
            s.add(AppSetting(key=key, value=value))
        audit(s, "update", "settings", old={key: old}, new={key: value}, summary=f"تنظیم {key}")
