"""Integration test against published Windows executables, two independent clients."""
import os, subprocess, tempfile, time, json, urllib.request, urllib.error, http.cookiejar
from pathlib import Path
def request(port,path,data=None,client=None,expected=200):
    req=urllib.request.Request(f'http://127.0.0.1:{port}'+path,data=None if data is None else json.dumps(data).encode(),headers={'Content-Type':'application/json'})
    try:
        with (client or urllib.request).open(req,timeout=10) if client else urllib.request.urlopen(req,timeout=10) as r:
            assert r.status==expected,(r.status,path)
            raw=r.read();return json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        assert e.code==expected,(path,e.code,expected,e.read());return None
def wait(fn):
    end=time.monotonic()+35
    while time.monotonic()<end:
        try:
            if fn():return
        except (OSError,urllib.error.URLError):pass
        time.sleep(.4)
    raise AssertionError('Timed out')
with tempfile.TemporaryDirectory() as tmp:
    ps=[]
    def launch(name,port):
        role='master' if name=='master' else 'client'
        exe=Path('out')/role/('DeoTisBooth-'+role.capitalize()+'.exe')
        env=dict(os.environ,DEOTIS_MODE=role,DEOTIS_PORT=str(port),DEOTIS_DATA=str(Path(tmp)/name),DEOTIS_NO_BROWSER='1')
        ps.append(subprocess.Popen([str(exe.resolve())],env=env))
    try:
        launch('master',5080);launch('client1',5081);launch('client2',5082)
        wait(lambda:request(5080,'/api/auth/status') is not None)
        for p in [5081,5082]:wait(lambda p=p:request(p,'/api/client/state') is not None)
        request(5080,'/api/admin/state',expected=403)
        admin=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        request(5080,'/api/auth/login',{'password':'test-only-passphrase'},admin)
        rooms=request(5080,'/api/admin/state',client=admin)['rooms']
        for i,r in enumerate(rooms):request(5081+i,'/api/client/pair',{'master':'http://127.0.0.1:5080','room':r['id'],'key':r['key']})
        def publish(target,title,price):
            request(5080,'/api/admin/publish',{'target':target,'title':title,'background':'#ffffff','image':'','seconds':1,'shots':1,'price':price},admin)
        publish('all','Gold trial',50000)
        wait(lambda:all(request(p,'/api/client/state')['theme']['version']==2 for p in [5081,5082]))
        request(5081,'/api/client/start',{})
        s=request(5081,'/api/client/state');oid=s['active']['id'];assert s['active']['state']=='Pending'
        request(5081,'/api/client/capture',{},expected=409)
        request(5080,'/api/admin/demo-confirm/'+oid,{},admin)
        request(5080,'/api/admin/demo-confirm/'+oid,{},admin)
        wait(lambda:request(5081,'/api/client/state')['active']['state']=='Authorized')
        request(5081,'/api/client/capture',{})
        publish('all','Next version',0)
        wait(lambda:request(5082,'/api/client/state')['theme']['version']==3)
        assert request(5081,'/api/client/state')['theme']['version']==2
        request(5081,'/api/client/finish',{})
        wait(lambda:request(5081,'/api/client/state')['theme']['version']==3)
        request(5082,'/api/client/start',{})
        assert request(5082,'/api/client/state')['active']['state']=='Authorized'
        request(5082,'/api/client/capture',{});request(5082,'/api/client/finish',{})
        assert request(5080,'/api/admin/state',client=admin)['total']==2
        print('PASS: admin authorization, 2 room pairing, config publish, paid demo gate, duplicate confirmation, deferred config, free order and completion')
    finally:
        for p in ps:p.terminate()
        for p in ps:p.wait(timeout=15)
