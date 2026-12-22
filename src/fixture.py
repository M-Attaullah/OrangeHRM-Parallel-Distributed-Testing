#!/usr/bin/env python3
"""Small local test double for the PDC runner. Not OrangeHRM; no real employee data."""
from functools import partial
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlsplit, parse_qs
import argparse

BASE = '/web/index.php'
LOGIN = '/auth/login'
RESET = '/auth/requestPasswordResetCode'
DASH = '/dashboard/index'
ADMIN = '/admin/viewSystemUsers'
PIM = '/pim/viewEmployeeList'
ADD = '/pim/addEmployee'
LEAVE = '/leave/viewLeaveList'
APPLY = '/leave/applyLeave'
MYLEAVE = '/leave/viewMyLeaveList'
TIME = '/time/viewEmployeeTimesheet'
REC = '/recruitment/viewCandidates'
VAC = '/recruitment/viewJobVacancy'
INFO = '/pim/viewPersonalDetails/empNumber/1'
COOKIE = 'pdc_fixture=active'

def link(name, path, span=False):
    return f'<a href="{BASE}{path}">{"<span>"+name+"</span>" if span else name}</a>'

def field(label, name):
    return f'<div class="oxd-input-group"><label for="{name}">{label}</label><input id="{name}" name="{name}"></div>'

def dropdown(label, *items):
    return (f'<div class="oxd-input-group"><label>{label}</label>'
            '<div class="oxd-select-text" tabindex="0" onclick="this.nextElementSibling.hidden=!this.nextElementSibling.hidden">-- Select --</div>'
            '<div role="listbox" hidden>' + ''.join(f'<div role="option">{i}</div>' for i in items) + '</div></div>')

def filters(body, rows='Example fixture record'):
    return (f'<form class="filters" onsubmit="event.preventDefault(); document.getElementById(\'results\').textContent = '
            f'[...this.querySelectorAll(\'input\')].some(x=>x.value) ? \'No Records Found\' : \'Fixture records\';">{body}'
            '<button type="reset" onclick="document.getElementById(\'results\').textContent=\'Fixture records\'">Reset</button>'
            f'<button type="submit">Search</button></form><div id="results" aria-live="polite">{rows}</div>')

STYLE = '''*{box-sizing:border-box}body{font:16px system-ui,sans-serif;background:#f2f5f9;margin:0;color:#10223b}header{background:#10223b;color:white;padding:15px 24px}header small{display:block;color:#d2e9ff;margin-top:4px}aside{padding:10px 24px;background:#e4eaf2}nav a,aside a{margin-right:12px}main{max-width:1020px;margin:28px auto;padding:26px;background:white;border-radius:10px}form{max-width:580px}.oxd-input-group{margin:12px 0}.oxd-input-group label{display:block;margin-bottom:4px}input,.oxd-select-text{width:260px;padding:7px;border:1px solid #8292a4;border-radius:4px;background:white}button{background:#124f79;color:white;padding:7px 13px;border:0;border-radius:4px;margin:6px 9px 8px 0;cursor:pointer}a{color:#114b7a}a:focus,button:focus,input:focus{outline:2px solid #df6a21}.clickable,.oxd-select-text,summary{cursor:pointer}nav{margin-bottom:22px}nav>button{margin-left:4px}th,td{padding:6px 14px;border:1px solid #d2dae5}.msg{color:#a32626}'''

def html(title, body, authenticated):
    nav = ''
    if authenticated:
        links = [('Admin', ADMIN), ('PIM', PIM), ('Leave', LEAVE), ('Time', TIME), ('Recruitment', REC), ('My Info', INFO), ('Dashboard', DASH)]
        nav = '<aside>' + ''.join(link(n, p, True) for n,p in links) + '</aside>'
        nav += '<aside><details><summary class="oxd-userdropdown-tab">Fixture User</summary>' + link('Logout','/auth/logout') + '</details></aside>'
    return (f'<!doctype html><html lang="en"><meta charset="utf-8"><title>{title} | PDC fixture</title><style>{STYLE}</style>'
            f'<body><header><strong>PDC local test fixture</strong><small>Simulated screens. Not OrangeHRM.</small></header>{nav}<main><h1>{title}</h1>{body}</main></body></html>')

def login_page(error=''):
    return ('<form method="post" novalidate>' + field('Username','username') +
        '<div class="oxd-input-group"><label for="password">Password</label><input id="password" name="password" type="password"></div>'
        f'<p class="msg">{error}</p><button type="submit">Login</button></form>'
        f'<p class="clickable" role="link" tabindex="0" onclick="location.href=\'{BASE}{RESET}\'">Forgot your password?</p>')

class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        path = urlsplit(self.path).path
        if path == '/health':
            self.send_response(200); self.end_headers(); self.wfile.write(b'PDC fixture ready'); return
        if not path.startswith(BASE): return self.redirect(LOGIN)
        path = path[len(BASE):]
        if path == '/auth/logout': return self.redirect(LOGIN, 'pdc_fixture=; Path=/; Max-Age=0; HttpOnly; SameSite=Lax')
        if path == LOGIN: return self.page('Login', login_page())
        if path == RESET: return self.page('Reset Password', '<p>Enter your username to request a reset.</p>' + field('Username','username') + '<button type="button" class="orangehrm-forgot-password-button--reset">Reset Password</button>' + f'<button onclick="location.href=\'{BASE}{LOGIN}\'">Cancel</button>')
        if COOKIE not in self.headers.get('Cookie','').split('; '): return self.redirect(LOGIN)
        if path == DASH: view = 'Dashboard', '<section>Time at Work</section><section>Quick Launch</section>'
        elif path == ADMIN: view = 'System Users', filters(field('Username','username') + dropdown('User Role','Admin','ESS') + dropdown('Status','Enabled','Disabled'))
        elif path == PIM:
            view = 'Employee Information', '<nav>' + link('Add Employee',ADD) + '</nav>' + filters(field('Employee Id','employee-id') + dropdown('Employment Status','Full-Time'),'<table><thead><tr><th>Id</th><th>First Name</th></tr></thead><tbody><tr><td>1</td><td>Example</td></tr></tbody></table>')
        elif path == ADD: view = 'Add Employee', field('First Name','firstName') + field('Last Name','lastName') + f'<button onclick="location.href=\'{BASE}{PIM}\'">Cancel</button>'
        elif path in (LEAVE, APPLY, MYLEAVE):
            menu = ('<nav>' + link('Apply',APPLY) + link('My Leave',MYLEAVE) +
                '<button onclick="document.getElementById(\'ent\').hidden = !document.getElementById(\'ent\').hidden"><span>Entitlements</span></button>'
                '<p id="ent" hidden>Employee Entitlements</p></nav>')
            view = {LEAVE:'Leave List', APPLY:'Apply Leave', MYLEAVE:'My Leave'}[path], menu + filters(field('From Date','from') + field('To Date','to') + field('Employee Name','employee-name') + dropdown('Show Leave with Status','Pending Approval') + dropdown('Sub Unit','Lab') + '<label><input type="checkbox" class="oxd-switch-input"> Include Past Employees</label>')
        elif path == TIME: view = 'Employee Timesheets', field('Employee Name','employee-name')
        elif path in (REC, VAC): view = ('Candidates' if path == REC else 'Vacancies'), '<nav>' + link('Vacancies',VAC) + '</nav>' + dropdown('Job Title','Example Job')
        elif path == INFO: view = 'Personal Details', field('First Name','firstName') + field('Last Name','lastName')
        else: return self.send_error(404)
        return self.page(*view, authenticated=True)

    def do_POST(self):
        if self.path != BASE+LOGIN: return self.send_error(404)
        length = int(self.headers.get('Content-Length', '0'))
        if not 0 <= length <= 4096: return self.send_error(413)
        data = parse_qs(self.rfile.read(length).decode(), keep_blank_values=True)
        username = data.get('username',[''])[0]
        password = data.get('password',[''])[0]
        if not username or not password: return self.page('Login', login_page('Required'))
        if username == 'fixture_user' and password == 'FixtureOnly123': return self.redirect(DASH, COOKIE + '; Path=/; HttpOnly; SameSite=Lax')
        return self.page('Login', login_page('Invalid credentials'))

    def redirect(self, path, cookie=None):
        self.send_response(303); self.send_header('Location',BASE+path)
        if cookie: self.send_header('Set-Cookie',cookie)
        self.send_header('Content-Length','0'); self.end_headers()

    def page(self, title, body, authenticated=False):
        data = html(title,body,authenticated).encode()
        self.send_response(200); self.send_header('Content-Type','text/html; charset=utf-8')
        self.send_header('Content-Length',str(len(data))); self.end_headers(); self.wfile.write(data)

    def log_message(self, *_): pass

if __name__ == '__main__':
    parser=argparse.ArgumentParser(); parser.add_argument('--port',type=int,default=8765); cfg=parser.parse_args()
    print(f'PDC local fixture listening at http://127.0.0.1:{cfg.port}',flush=True)
    ThreadingHTTPServer(('127.0.0.1',cfg.port), Handler).serve_forever()
