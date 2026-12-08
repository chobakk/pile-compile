import sys, datetime, jdatetime
d, bad, n = datetime.date(1990, 1, 1), 0, 0
for line in open(sys.argv[1]):
    g, j = line.split()
    exp = jdatetime.date.fromgregorian(date=datetime.date.fromisoformat(g)).strftime("%Y/%m/%d")
    n += 1
    if exp != j:
        bad += 1
        if bad < 5: print("DIFF", g, j, exp)
print("days", n, "diffs", bad)
