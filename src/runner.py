"""Local dashboard, .NET build and real C# runner. No hosted services required."""
import argparse
from collections import OrderedDict
from datetime import datetime, timezone
import hmac
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import ipaddress
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import signal
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from urllib.parse import parse_qs, urlsplit
import webbrowser

ROOT=Path(__file__).resolve().parent.parent
SOURCE=ROOT/'src'
PROJECT=SOURCE/'OrangePdc.csproj'
DLL=SOURCE/'bin'/'Release'/'net8.0'/'OrangePdc.dll'
UI=ROOT/'visualizer.html'
TOKEN=secrets.token_urlsafe(32)
JOBS=OrderedDict()
GUARD=threading.Lock()

def find_mpi():
    mpi=shutil.which('mpiexec.exe' if os.name=='nt' else 'mpiexec')
    if not mpi and os.name=='nt':
        p=Path(os.environ.get('ProgramFiles', r'C:\Program Files'))/'Microsoft MPI'/'Bin'/'mpiexec.exe'
        if p.is_file(): mpi=str(p)
    if not mpi: raise RuntimeError('Microsoft MPI runtime not found. Install MS-MPI for MPI mode; Sequential and TPL do not need it.')
    return mpi

def check_local_url(raw):
    u=urllib.parse.urlparse(raw)
    try: local=u.hostname=='localhost' or ipaddress.ip_address(u.hostname or '').is_loopback
    except ValueError: local=False
    if (u.scheme not in ('http','https') or not local or u.username or u.password or
        u.query or u.fragment):
        raise ValueError('Use a localhost or loopback lab base URL, with no credentials, query or fragment.')
    return raw.rstrip('/')

def fixture_health():
    class NoRedirect(urllib.request.HTTPRedirectHandler):
        def redirect_request(self,*args,**kwargs): return None
    try:
        with urllib.request.build_opener(urllib.request.ProxyHandler({}),NoRedirect()).open(
            'http://127.0.0.1:8765/health',timeout=.35) as stream:
            return stream.status==200 and stream.read(256)==b'PDC fixture ready'
    except (OSError,urllib.error.URLError):
        return False

def command(args, output=print, *, env=None, timeout=None, step="Runner"):
    expired=threading.Event()
    options={} if timeout is None or os.name=="nt" else {"start_new_session":True}
    with subprocess.Popen([str(x) for x in args],cwd=ROOT,env=env,stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT,text=True,encoding='utf-8',errors='replace',**options) as proc:
        def stop():
            if proc.poll() is not None: return
            expired.set()
            try:
                if os.name=="nt":
                    subprocess.run(["taskkill.exe","/PID",str(proc.pid),"/T","/F"],
                                   stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,timeout=5)
                else:
                    os.killpg(proc.pid,signal.SIGKILL)
            except (OSError,subprocess.SubprocessError):
                pass
            finally:
                if proc.poll() is None: proc.kill()
        timer=threading.Timer(timeout,stop) if timeout is not None else None
        if timer is not None:
            timer.daemon=True
            timer.start()
        try:
            for line in proc.stdout: output(line.rstrip())
            code=proc.wait()
        finally:
            if timer is not None: timer.cancel()
        if expired.is_set():
            hint=(" Check Internet/NuGet access, or restore the project directly for the full error."
                  if step=="NuGet package restore" else " See the last details in Live runner logs.")
            raise RuntimeError(f"{step} timed out after {timeout} seconds.{hint}")
        return code

def ready_dll(dotnet, output):
    # Reuse a complete build only if its C# sources and project still match its timestamps.
    required=[DLL,DLL.with_suffix(".deps.json"),DLL.with_suffix(".runtimeconfig.json"),
              DLL.parent/"Selenium.WebDriver.dll"]
    if os.name=="nt": required.append(DLL.parent/"MPI.dll")
    sources=[PROJECT,*SOURCE.glob("*.cs")]
    if all(f.is_file() for f in required) and DLL.stat().st_mtime >= max(f.stat().st_mtime for f in sources):
        output("Using existing Release build. No NuGet restore.")
        return DLL
    output("First setup: restoring .NET packages (up to 90 seconds). Tests have not started yet.")
    if command([dotnet,"restore",PROJECT,"--verbosity","normal","--disable-build-servers"],output,timeout=90,step="NuGet package restore"):
        raise RuntimeError("Package restore failed. See the first error in Live runner logs.")
    output("Building the C# runner (Release, no package restore)…")
    if command([dotnet,"build",PROJECT,"-c","Release","--no-restore","--disable-build-servers"],output,timeout=90,step="Release build"):
        raise RuntimeError("Release build failed. See the first error in Live runner logs.")
    if not all(f.is_file() for f in required): raise RuntimeError("Release build did not create a complete runner.")
    return DLL

def runner_command(output, windows):
    if windows:
        folder=ROOT/'runner-win-x64'
        names=['OrangePdc.exe','OrangePdc.dll','OrangePdc.deps.json','OrangePdc.runtimeconfig.json',
               'Selenium.WebDriver.dll','Selenium.Support.dll','selenium-manager.exe','MPI.dll',
               'hostfxr.dll','hostpolicy.dll','coreclr.dll','clrjit.dll','System.Private.CoreLib.dll']
        missing=[name for name in names if not (folder/name).is_file()]
        if missing:
            raise RuntimeError("Missing " + missing[0] + ". Choose Extract All on the Windows ZIP and start the launcher in the extracted folder.")
        output("Using the included Windows x64 runner. No NuGet restore needed.")
        return [str(folder/'OrangePdc.exe')]
    dotnet=shutil.which("dotnet")
    if not dotnet: raise RuntimeError("Install an x64 .NET SDK to build the source on Linux.")
    return [dotnet,ready_dll(dotnet,output)]

def launch(args, output):
    target=args.target
    modes=("seq","tpl","mpi") if args.mode=="all" else (args.mode,)
    url=check_local_url(args.url or ("http://127.0.0.1:8765" if target=="fixture" else "http://127.0.0.1:8080"))
    if target=="orangehrm" and not all(os.environ.get(k) for k in ("PDC_USERNAME","PDC_PASSWORD")):
        raise RuntimeError("Set PDC_USERNAME and PDC_PASSWORD for your local test account. See README.")
    program=runner_command(output,windows=(os.name=='nt'))
    child_env={**os.environ,"PDC_LIVE_EVENTS":"1"}
    if os.name=="nt":
        child_env["SE_MANAGER_PATH"]=str(ROOT/"runner-win-x64"/"selenium-manager.exe")
        child_env["SE_AVOID_STATS"]="true"
        child_env.setdefault("SE_TIMEOUT","60")
        if not child_env.get("PDC_CHROMEDRIVER"):
            output("Selenium Manager will look for a matching ChromeDriver. The first run may need internet access.")
    stamp=datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S-%fZ")
    results=ROOT/"results"/f"{target}-{stamp}"
    results.mkdir(parents=True,exist_ok=False)
    output(f"Selected {args.cases} cases. Output: {results}")
    fixture=None
    ok=True
    try:
        if target=="fixture" and not fixture_health():
            output("Starting local practice fixture on port 8765…")
            with (results/"fixture.log").open("w",encoding="utf-8") as log:
                fixture=subprocess.Popen([sys.executable,str(SOURCE/"fixture.py")],cwd=ROOT,stdout=log,stderr=log)
            for _ in range(40):
                if fixture_health() or fixture.poll() is not None: break
                time.sleep(.25)
            if not fixture_health(): raise RuntimeError("Practice fixture did not start. See fixture.log; it needs local port 8765.")
        for mode in modes:
            workers=1 if mode=="seq" else args.workers
            run=[*program,mode,"--target",target,"--url",url,"--count",str(args.cases),
                 "--workers",str(workers),"--out",results,"--headed",str(args.headed).lower()]
            if mode=="mpi":
                try: run=[find_mpi(),"-n",str(workers+1)]+run
                except RuntimeError as exc:
                    output(f"MPI did not start: {exc}")
                    if len(modes)==1: raise
                    ok=False
                    continue
            output(f"{mode.upper()}: {workers} browser worker(s).")
            with (results/f"{mode}.log").open("w",encoding="utf-8") as log:
                def record(line):
                    log.write(line+"\n")
                    log.flush()
                    output(line)
                code=command(run,record,env=child_env,
                             timeout=240,step=f"{mode.upper()} test run")
            result=results/f"{target}_{mode}_{args.cases:02d}_{workers}w.json"
            if code or not result.is_file():
                ok=False
                output(f"{mode.upper()}: exit {code}. See {mode}.log. Partial and failed runs are not used for comparative speedup.")
        return ok
    finally:
        if fixture is not None and fixture.poll() is None:
            fixture.terminate()
            try: fixture.wait(timeout=3)
            except subprocess.TimeoutExpired: fixture.kill();fixture.wait()

EVENT_PREFIX=re.compile(r'(?:^|\s)PDC_EVENT (\{.*\})\s*$')
EVENT_TYPES={'mode_start','case_start','case_end','dispatch','collect','mode_done'}

def event(job,value):
    with GUARD:
        if len(job['events'])<3000 or value['type'] in ('run_done','error'):
            job['events'].append(value)

def handle_output(job,line):
    m=EVENT_PREFIX.search(line)
    if m:
        try:e=json.loads(m[1])
        except json.JSONDecodeError:e={}
        if isinstance(e,dict) and e.get('type') in EVENT_TYPES and e.get('mode') in ('seq','tpl','mpi'):
            event(job,e);return
    if line:
        event(job,{'type':'log','message':line[:2400]})

def execute(job,args):
    ok=False
    try:
        ok=launch(args,lambda line:handle_output(job,line))
        message='Actual C# execution complete. CSV, JSON and logs are saved in results.' if ok else 'Run finished with failures or a mode did not complete. Measured results remain visible.'
    except Exception as exc:
        message=str(exc)[:800]
        event(job,{'type':'error','message':message})
    finally:
        event(job,{'type':'run_done','ok':ok,'message':message})
        with GUARD:job['done']=True

def options(obj):
    if not isinstance(obj,dict) or set(obj)-{'target','mode','cases','workers','headed','url'}:
        raise ValueError('Send only the controls on the live dashboard.')
    target=obj.get('target','fixture');mode=obj.get('mode','all')
    cases=obj.get('cases',10);workers=obj.get('workers',2);headed=obj.get('headed',False)
    url=obj.get('url','')
    if target not in ('fixture','orangehrm') or mode not in ('all','seq','tpl','mpi'):
        raise ValueError('Select a target and execution mode from the dashboard.')
    if type(cases) is not int or not 1<=cases<=30 or type(workers) is not int or not 1<=workers<=min(4,cases) or type(headed) is not bool:
        raise ValueError('Unsupported number of cases, workers or browser setting.')
    if not isinstance(url,str) or len(url)>260:raise ValueError('Invalid local base URL.')
    url=check_local_url(url or 'http://127.0.0.1:8080') if target=='orangehrm' else ''
    return argparse.Namespace(target=target,mode=mode,cases=cases,workers=workers,headed=headed,url=url)

class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass  # Do not write poll requests or session tokens to disk.
    def local(self):
        port=self.server.server_address[1]
        return self.headers.get('Host') in (f'127.0.0.1:{port}',f'localhost:{port}')
    def reply(self,code,value,ctype='application/json; charset=utf-8'):
        b=value if isinstance(value,bytes) else json.dumps(value,ensure_ascii=False).encode('utf-8')
        self.send_response(code)
        self.send_header('Content-Type',ctype)
        self.send_header('Content-Length',str(len(b)))
        self.send_header('Cache-Control','no-store')
        self.send_header('X-Content-Type-Options','nosniff')
        self.send_header('Referrer-Policy','no-referrer')
        self.send_header('Content-Security-Policy',"default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'")
        self.end_headers()
        try:self.wfile.write(b)
        except (BrokenPipeError,ConnectionResetError):pass
    def do_GET(self):
        if not self.local():return self.reply(403,{'message':'This is a local-only dashboard.'})
        req=urlsplit(self.path)
        if req.path in ('/','/visualizer.html'):
            try:return self.reply(200,UI.read_bytes(),'text/html; charset=utf-8')
            except OSError:return self.reply(500,{'message':'Missing visualizer.html. Extract the full ZIP first.'})
        if req.path=='/api/config':return self.reply(200,{'token':TOKEN})
        if req.path=='/api/events':
            params=parse_qs(req.query)
            id=params.get('id',[''])[0]
            try:after=int(params.get('after',['0'])[0]);assert 0<=after<=5000
            except (ValueError,AssertionError):return self.reply(400,{'message':'Invalid event cursor.'})
            with GUARD:
                job=JOBS.get(id)
                if job is None:data=None
                else:data={'events':job['events'][after:], 'next':len(job['events']), 'done':job['done']}
            if data is None:return self.reply(404,{'message':'Run not found. This server may have restarted.'})
            return self.reply(200,data)
        return self.reply(404,{'message':'Not found.'})
    def do_POST(self):
        if not self.local() or self.path!='/api/run':return self.reply(403,{'message':'Unsupported local request.'})
        origin='http://'+self.headers['Host']
        if self.headers.get('Origin')!=origin or not hmac.compare_digest(self.headers.get('X-PDC-Token',''),TOKEN):
            return self.reply(403,{'message':'Run must be started from this dashboard. Reload it and try again.'})
        if self.headers.get_content_type()!='application/json':
            return self.reply(415,{'message':'Expected a JSON dashboard request.'})
        try:
            n=int(self.headers.get('Content-Length','-1'))
            if not 1<=n<=4096:raise ValueError('Invalid control request size.')
            args=options(json.loads(self.rfile.read(n)))
        except (ValueError,TypeError) as e:return self.reply(400,{'message':str(e)})
        with GUARD:
            busy=any(not j['done'] for j in JOBS.values())
            if not busy:
                while len(JOBS)>=6:JOBS.popitem(last=False)
                run_id=secrets.token_urlsafe(16)
                job={'events':[],'done':False}
                JOBS[run_id]=job
        if busy:return self.reply(409,{'message':'A run is already in progress in another tab.'})
        threading.Thread(target=execute,args=(job,args),daemon=False).start()
        return self.reply(202,{'id':run_id})

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--port',type=int,default=8768)
    p.add_argument('--no-browser',action='store_true')
    p.add_argument('--chrome',action='store_true')
    a=p.parse_args()
    if not UI.is_file():p.exit(1,'Missing visualizer.html. Extract the full ZIP.\n')
    if os.name=="nt":
        try: runner_command(print, windows=True)
        except RuntimeError as exc: p.exit(1,str(exc)+"\n")
    try: server=ThreadingHTTPServer(('127.0.0.1',a.port),Handler)
    except OSError as e:p.exit(1,f'Cannot start local dashboard: {e}\n')
    url=f'http://127.0.0.1:{server.server_address[1]}/visualizer.html'
    print(f'Live dashboard: {url}\nKeep this window open. Close it after your test run.',flush=True)
    if not a.no_browser:
        opened=False
        if a.chrome:
            candidates=[shutil.which(x) for x in ('chrome','google-chrome','chromium')]
            if os.name=='nt':
                for k in ('PROGRAMFILES','PROGRAMFILES(X86)','LOCALAPPDATA'):
                    if os.environ.get(k):
                        c=Path(os.environ[k])/'Google'/'Chrome'/'Application'/'chrome.exe'
                        if c.is_file():candidates.insert(0,str(c))
            for c in candidates:
                if not c:continue
                try:subprocess.Popen([c,url]);opened=True;break
                except OSError:pass
            if not opened:print('Chrome was not found automatically; open the URL in Chrome manually.',flush=True)
        if not a.chrome and not opened:webbrowser.open(url)
    try:server.serve_forever()
    except KeyboardInterrupt:pass
    finally:server.server_close()
if __name__=='__main__':main()
