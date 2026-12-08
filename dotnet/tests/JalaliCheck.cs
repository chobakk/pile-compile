// Prints Gregorian -> Jalali for every day 1990..2060 plus round trips; tests/jalali_check.py compares with jdatetime.
using System; using System.IO; using System.Text;
class JalaliCheck { static void Main(string[] a) {
  var sb = new StringBuilder();
  for (var d = new DateTime(1990,1,1); d < new DateTime(2060,1,1); d = d.AddDays(1)) {
    var j = PileCompile.Jalali.FromIso(d.ToString("yyyy-MM-dd"));
    if (PileCompile.Jalali.ToIso(j) != d.ToString("yyyy-MM-dd")) throw new Exception("round trip " + d);
    sb.Append(d.ToString("yyyy-MM-dd")).Append(' ').Append(j).Append('\n'); }
  File.WriteAllText(a[0], sb.ToString()); } }
