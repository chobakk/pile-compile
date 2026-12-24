"""CI check of 1.9.78: values that became editable, applied as phone edits to a scratch database. Usage: edit_values.py <folder with new.db>"""
import json, os, sqlite3, subprocess, sys
d = sys.argv[1]; db = os.path.join(d, 'new.db'); exe = os.path.abspath(os.path.join('dotnet', 'dist', 'PileCompile.exe'))
def run(flag, body):
    a, b = os.path.join(d, 'ev.json'), os.path.join(d, 'ev-out.json')
    if os.path.exists(b): os.remove(b)
    json.dump(body, open(a, 'w', encoding='utf-8'))
    subprocess.run([exe, '--db', db, flag, a, b], timeout=90)
    return json.load(open(b, encoding='utf-8-sig'))
n = 0  # a route's own validation comes back as status 'error' with its message
def phone(*calls):
    global n; ops = []
    for route, args in calls:
        n += 1; ops.append(dict(id='ev%03d' % n, kind='call', route=route, args=args, key={}, set={}, seen={}, title='x'))
    out = {o['id']: o for o in run('--phone-apply', dict(device='ci', who='ci', ops=ops))}
    return [(out[o['id']]['status'], out[o['id']].get('msg')) for o in ops]
def q(sql, *a):
    c = sqlite3.connect(db)
    try:
        r = c.execute(sql, a).fetchall(); c.commit(); return r
    finally: c.close()
def ok(res): assert all(s == 'ok' for s, _ in res), ascii(res)
def eq(got, want, what): assert got == want, what + ': ' + ascii(got) + ' expected ' + ascii(want)

# a report and a person's production to another day, with every number
b = q("SELECT contractor_id FROM daily_report WHERE report_date='2026-12-10'")[0][0]
rep = q("SELECT id, headcount, notes FROM daily_report WHERE report_date='2026-12-10' AND contractor_id=?", b)[0]
piece = q("SELECT work_item_id, quantity FROM piecework_entry WHERE work_date='2026-12-10' AND employee_id=1 ORDER BY 1"); assert piece
ok(phone(('report_move', dict(contractor_id=b, date='2026-12-10', to='2027-02-11')), ('piece_move', dict(date='2026-12-10', employee_id=1, to='2027-02-11', to_employee=1))))
eq(q("SELECT id, headcount, notes FROM daily_report WHERE report_date='2027-02-11' AND contractor_id=?", b), [rep], 'report moved')
eq(q("SELECT work_item_id, quantity FROM piecework_entry WHERE work_date='2027-02-11' AND employee_id=1 ORDER BY 1"), piece, 'production moved')
eq(phone(('piece_move', dict(date='2026-12-10', employee_id=1, to='2027-02-12', to_employee=1)))[0][0], 'error', 'nothing left to move')
# base pay: correct a past period, its neighbour follows; delete it, the neighbour takes its days; the last one stays
W = "SELECT id, daily_wage, effective_from, effective_to FROM wage_rate WHERE employee_id=1 AND (effective_to IS NULL OR effective_to>=effective_from) ORDER BY effective_from"
q("DELETE FROM wage_rate WHERE employee_id=1")
ok(phone(('wage_set', dict(employee_id=1, key='daily', value='100', start='2026-04-01')), ('wage_set', dict(employee_id=1, key='daily', value='200', start='2026-07-01'))))
i1, i2 = [r[0] for r in q(W)]
ok(phone(('rate_edit', dict(t='wage', id=i2, value='250', start='2026-08-01', end=None, notes='n'))))
eq(q(W), [(i1, 100, '2026-04-01', '2026-07-31'), (i2, 250, '2026-08-01', None)], 'rate edited')
eq(phone(('rate_edit', dict(t='wage', id=i2, value='1', start='2026-03-01', end=None)))[0][0], 'error', 'overlap')
ok(phone(('rate_edit', {'t': 'wage', 'id': i2, 'del': 'True'})))
eq(q(W), [(i1, 100, '2026-04-01', None)], 'rate deleted')
eq(phone(('rate_edit', {'t': 'wage', 'id': i1, 'del': 'True'}))[0][0], 'error', 'only rate')
# an imported month: only this person moves, by the difference (one day more = 10 hours); the odd 7 rials of the file stay
q("DELETE FROM payroll_record WHERE employee_id=1 AND year=1404")
q("""INSERT INTO payroll_record(employee_id, year, month, daily_wage, contract_days, attendance_days, final_hours, piecework_amount, final_pay, source, created_at, updated_at)
     VALUES(1, 1404, 5, 1000, 0, 20, 200, 500, 20507, 'import', '2026-01-01', '2026-01-01')""")
ok(phone(('set_payroll_input', dict(employee_id=1, month='1404/5', key='attendance_days', value='21')), ('set_payroll_input', dict(employee_id=1, month='1404/5', key='bonus', value='100'))))
eq(q("SELECT attendance_days, final_hours, final_pay, source FROM payroll_record WHERE employee_id=1 AND year=1404 AND month=5"), [(21, 210, 21607, 'import')], 'imported month')
# the rest: person fields kept in extra, an advance's person / receipt / settled, plan, service price (never the update address), a machine
repo = q("SELECT value FROM app_setting WHERE key='update_repo'")
run('--api-batch', [['save_advance', dict(date='1405/09/01', employee_id=1, amount='1000')]])
adv, other = q("SELECT max(id) FROM advance")[0][0], q("SELECT max(id) FROM employee")[0][0]
mc = q("SELECT min(id) FROM machine")[0][0]
ok(phone(('employee_more', dict(id=1, cert='77')), ('adv_save', dict(id=adv, key='employee_id', text=str(other))), ('adv_save', dict(id=adv, key='receipt', text='R1')), ('set_deducted', dict(ids=[adv], deducted='True')),
         ('plan_save', dict(plan_daily_target='9', plan_baseline='-12', date='2026-03-25')), ('settings_save', dict(service_price='4321', repo='evil/repo')), ('machine_save', dict(id=mc, key='name', text='M1'))))
assert '77' in json.loads(q("SELECT extra FROM employee WHERE id=1")[0][0]).values()
r = q("SELECT employee_id, receipt, deducted_on IS NOT NULL FROM advance WHERE id=?", adv)[0]; eq(r, (other, 'R1', 1), 'advance')
eq([json.loads(str(q("SELECT value FROM app_setting WHERE key=?", k)[0][0])) for k in ('plan_daily_target', 'plan_baseline', 'plan_baseline_date', 'service_price')], [9, -12, '2026-03-25', 4321], 'settings')
eq(q("SELECT value FROM app_setting WHERE key='update_repo'"), repo, 'update address')
eq(q("SELECT name FROM machine WHERE id=?", mc), [('M1',)], 'machine')
# gate pass: a wrong national id is corrected in place, but not to someone unknown; to the guest list and back
nid = [q("SELECT national_id FROM employee WHERE id=?", i)[0][0] for i in (1, other)]
q("DELETE FROM gp_pass WHERE national_id IN (?, ?)", *nid)
ok(phone(('gp_save', dict(kind='staff', national_id=nid[0]))))
g = q("SELECT max(id) FROM gp_pass")[0][0]
eq([s for s, _ in phone(('gp_save', dict(id=g, key='national_id', text='99999999')), ('gp_save', dict(id=g, key='national_id', text=nid[1])), ('gp_move', dict(id=g, to='guest')), ('gp_save', dict(id=g, key='birth_place', text='X')))],
   ['error', 'ok', 'ok', 'ok'], 'gate pass')
eq(q("SELECT kind, national_id, employee_id, birth_place FROM gp_pass WHERE id=?", g), [('guest', nid[1], other, 'X')], 'gate pass row')
print('every value editable: ok')
