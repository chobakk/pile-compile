# Decisions (override the specification)

| # | Date | Decision | Replaces |
|---|---|---|---|
| 1 | 2026-12-03 | Python + PySide6 + SQLite + SQLAlchemy 2 + Alembic + openpyxl + jdatetime + pytest + PyInstaller | §2 (unchanged) |
| 2 | 2026-12-04 | **Portable: one `PileCompile.exe` with `pile-compile.db` beside it.** Move the folder to another PC and it keeps working. `backups/`, `logs/`, `exports/` are created next to the exe. | §3 `%APPDATA%` path; also the older "database inside the exe" idea |
| 3 | 2026-12-03 | Single user, so no login, roles or permissions. Audit log stays. | §16 |
| 4 | 2026-12-04 | Contractor/person/part names follow the real Excel files (خوشرو, دورقی; 4 part/length combinations). | §4, §5 |
| 5 | 2026-12-04 | Rates found in the Excel templates are documented, not seeded, until confirmed. | §13 |

## Portable data rules
- The DB path is `<exe folder>\pile-compile.db`. When running from source it is `<project>\data\pile-compile.db`.
- Never overwrite an existing DB at startup. Migrations run only after an automatic backup.
- If the exe folder is not writable (Program Files, read-only USB), show a clear Persian error and exit; never fall back silently to another location.
- Copy the whole folder (exe + db + backups) to move to another PC. Close the app first.

## ۱۴۰۵/۰۹/۱۳ — بانک اطلاعات پرسنلی مرجع است
کاربر: «همه اسم‌ها، کدهای ملی و اطلاعات نفرات در بانک اطلاعات درست است؛ اگر جای دیگر اشتباه بود از بانک استفاده کن».
فقط بانک نفر می‌سازد و مشخصات (سمت، پیمانکار، …) را تعیین می‌کند؛ فایل‌های دیگر فقط سابقه اضافه می‌کنند.
ورود اطلاعات: کد ملی متفاوت با نام یکسان → نفر بانک (با هشدار)؛ نام نزدیک/ناقص → نفر بانک اگر فقط یک نفر شبیه باشد.
## حقوق
«حقوق.xlsx» فایل اصلی مزد است: مزد ماهانه = ۲۰ روز کار، هر روز ۱۰ ساعت (مزد ساعتی = مزد روزانه ÷ ۱۰).
بدون تاریخ انتخابی، از اولین ماه دارای سابقه معتبر است (۱۴۰۵/۰۲/۰۱).
## سه گروه نفرات
محمودیان (سمت‌های مختلف)، خوشرو (همه سبد باف)، دورقی (همه بتن ریز). در بانک، سمت نفرات خوشرو «آرماتور بند» ثبت شده.
## سرویس ایاب‌وذهاب خوشرو
هر ۵ نفر حاضر در روز = ۱ سرویس، اضافه بر مضرب ۵ هم ۱ سرویس (⌈نفر ÷ ۵⌉؛ ۶ نفر = ۲). قیمت هر سرویس ۱۰٬۰۰۰٬۰۰۰ ریال
(فرمول فایل امار کلی پیمانکاری؛ کاربر تأیید کرد برای همه ماه‌ها)؛ در تنظیمات قابل تغییر.
## برگه «تسویه» بانک اطلاعات
سرتیتر یک ستون کم دارد (ستون جنسیت عددی بی‌نام بعد از «جنسیت»)؛ ورود اطلاعات خودش جابه‌جایی را تشخیص و اصلاح می‌کند.
«آرماتور بند» در بانک همان «سبد باف» است؛ همان آرماتور بند می‌ماند.
## ۱۴۰۵/۰۹/۱۴ — حقوق در برنامه حساب می‌شود (اکسل کنار می‌رود)
ماه‌هایی که فایل «کارکرد» وارد شده (۰۲ تا ۰۷) همان اعداد فایل می‌مانند (پرداخت شده). از ماه بعد (آبان) برنامه حساب می‌کند:
روز حضور از جدول حضور؛ روز کنتراتی = روزهای دارای تولید که نفر حاضر بوده (قابل تایپ)؛ کسورات و اضافه‌کار تایپی؛
مزد از جدول مزد؛ کنتراتی = مبلغ تولید پرسنل (برش تقسیم بین نفرات همان روز). مصطفی داودی حقوق ثابت ۷۵۰٬۰۰۰٬۰۰۰ ریال.
