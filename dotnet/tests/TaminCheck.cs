// TmCalc against rows the Tamin program itself accepted (1405/07, 30 days): run with the app's sources, exits non-zero on a mismatch.
using System;
class TaminCheck { static void Main() {
  Func<long[], string> s = v => string.Join(",", v);
  if (s(PileCompile.Api.TmCalc(30, true)) != "166255500,57000000,223255500,15627885") throw new Exception("married " + s(PileCompile.Api.TmCalc(30, true)));
  if (s(PileCompile.Api.TmCalc(30, false)) != "166255500,51999990,218255490,15277884") throw new Exception("single " + s(PileCompile.Api.TmCalc(30, false)));
  Console.WriteLine("ok"); } }
