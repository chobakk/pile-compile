// Jalali dates with the same leap rule as the Python app (jdatetime: year % 33 in 1,5,9,13,17,22,26,30).
// Not System.Globalization.PersianCalendar: its astronomical rule can differ from jdatetime in some years.
using System;
using System.Text.RegularExpressions;

namespace PileCompile
{
    public static class Jalali
    {
        static readonly DateTime Epoch = new DateTime(2021, 3, 21); // 1400/01/01
        public static readonly string[] Months = { "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند" };
        public static readonly string[] Weekdays = { "شنبه", "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه" };

        public static bool IsLeap(int y) { int r = ((y % 33) + 33) % 33; return r == 1 || r == 5 || r == 9 || r == 13 || r == 17 || r == 22 || r == 26 || r == 30; }
        static int YearDays(int y) { return IsLeap(y) ? 366 : 365; }
        public static int MonthDays(int y, int m) { return m <= 6 ? 31 : m <= 11 ? 30 : IsLeap(y) ? 30 : 29; }

        public static void FromDate(DateTime d, out int y, out int m, out int day)
        {
            int n = (int)(d.Date - Epoch).TotalDays;
            y = 1400;
            while (n < 0) { y--; n += YearDays(y); }
            while (n >= YearDays(y)) { n -= YearDays(y); y++; }
            m = 1;
            while (n >= MonthDays(y, m)) { n -= MonthDays(y, m); m++; }
            day = n + 1;
        }

        public static DateTime ToDate(int y, int m, int d)
        {
            if (m < 1 || m > 12 || d < 1 || d > MonthDays(y, m)) throw new ArgumentException("تاریخ «" + y + "/" + m + "/" + d + "» در تقویم شمسی وجود ندارد");
            long n = d - 1;
            for (int i = 1; i < m; i++) n += MonthDays(y, i);
            for (int i = 1400; i < y; i++) n += YearDays(i);
            for (int i = y; i < 1400; i++) n -= YearDays(i);
            return Epoch.AddDays(n);
        }

        /// <summary>'2026-04-21' or '2026-12-07 12:07:21.000000' (as stored by SQLAlchemy) -> '1405/02/01' [+ ' 12:07'].</summary>
        /// <summary>Stored summaries keep ISO dates (like Python); on screen every yyyy-mm-dd inside text is shown as Shamsi.</summary>
        public static string ShamsiText(object text)
        {
            var s = text as string;
            return s == null ? null : System.Text.RegularExpressions.Regex.Replace(s, @"\b(19|20)\d\d-\d\d-\d\d\b", m => FromIso(m.Value) ?? m.Value);
        }

        public static string FromIso(object iso, bool withTime = false)
        {
            var s = iso as string;
            if (string.IsNullOrEmpty(s) || s.Length < 10) return null;
            var d = new DateTime(int.Parse(s.Substring(0, 4)), int.Parse(s.Substring(5, 2)), int.Parse(s.Substring(8, 2)));
            int y, m, day;
            FromDate(d, out y, out m, out day);
            var r = y.ToString("0000") + "/" + m.ToString("00") + "/" + day.ToString("00");
            return withTime && s.Length >= 16 ? r + " " + s.Substring(11, 5) : r;
        }

        public static string En(string s)
        {
            if (s == null) return null;
            var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] >= '۰' && c[i] <= '۹') c[i] = (char)('0' + c[i] - '۰');
                else if (c[i] >= '٠' && c[i] <= '٩') c[i] = (char)('0' + c[i] - '٠');
            }
            return new string(c);
        }

        /// <summary>'1405/8/1', '۱۴۰۵-۰۸-۰۱', '14050801' -> '2026-10-23'. Empty -> null. Bad -> ArgumentException (Persian).</summary>
        public static string ToIso(string text)
        {
            var s = (En(text) ?? "").Trim();
            if (s == "") return null;
            var mt = Regex.Match(s, @"^(\d{4})[/\-.](\d{1,2})[/\-.](\d{1,2})$");
            if (!mt.Success) mt = Regex.Match(s, @"^(\d{4})(\d{2})(\d{2})$");
            if (!mt.Success) throw new ArgumentException("تاریخ «" + text + "» نامعتبر است (نمونه درست: ۱۴۰۵/۰۸/۰۱)");
            return ToDate(int.Parse(mt.Groups[1].Value), int.Parse(mt.Groups[2].Value), int.Parse(mt.Groups[3].Value)).ToString("yyyy-MM-dd");
        }

        public static string TodayLong()
        {
            int y, m, d;
            FromDate(DateTime.Today, out y, out m, out d);
            int wd = ((int)DateTime.Today.DayOfWeek + 1) % 7; // Saturday = 0
            return Weekdays[wd] + " " + d + " " + Months[m - 1] + " " + y;
        }
    }
}
