"""Integration test against published Windows executables, two independent clients."""
import os, subprocess, tempfile, time, json, urllib.request, urllib.error, http.cookiejar, sqlite3
from contextlib import closing
from pathlib import Path
def request(port,path,data=None,client=None,expected=200):
    req=urllib.request.Request(f'http://127.0.0.1:{port}'+path,data=None if data is None else json.dumps(data).encode(),headers={'Content-Type':'application/json'})
    try:
        with (client or urllib.request).open(req,timeout=10) if client else urllib.request.urlopen(req,timeout=10) as r:
            assert r.status==expected,(r.status,path)
            raw=r.read();return json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        assert e.code==expected,(path,e.code,expected,e.read());return None
def sse_event(response):
    deadline=time.monotonic()+8
    while time.monotonic()<deadline:
        line=response.readline()
        if not line:raise AssertionError('SSE closed before event')
        if line.strip()==b'data: changed':return
    raise AssertionError('SSE event not delivered')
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
        env=dict(os.environ,DEOTIS_MODE=role,DEOTIS_PORT=str(port),DEOTIS_DATA=str(Path(tmp)/name),DEOTIS_NO_BROWSER='1',DEOTIS_SHARE_HOST='127.0.0.1',DEOTIS_TELEGRAM_BOT_TOKEN='',DEOTIS_TELEGRAM_CHAT_ID='')
        p=subprocess.Popen([str(exe.resolve())],env=env)
        ps.append(p)
        return p
    def stop(p):
        p.terminate()
        p.wait(timeout=15)
        ps.remove(p)
    def db_snapshot(name):
        db=Path(tmp)/name/('master.sqlite3' if name=='master' else 'client.sqlite3')
        with closing(sqlite3.connect(str(db),timeout=10)) as con:
            assert con.execute('PRAGMA user_version').fetchone()[0]==1
            assert con.execute('PRAGMA integrity_check').fetchone()[0]=='ok'
            return json.loads(con.execute('SELECT payload FROM app_state WHERE id=1').fetchone()[0])
    try:
        legacy=Path(tmp)/'master'/'master.json'
        legacy.parent.mkdir()
        legacy.write_text(json.dumps({'rooms':[{'id':'01','name':'Imported room'},{'id':'02'}]}),encoding='utf-8')
        original=legacy.read_bytes()
        master=launch('master',5080);client1=launch('client1',5081);launch('client2',5082)
        wait(lambda:request(5080,'/api/auth/status') is not None)
        for p in [5081,5082]:wait(lambda p=p:request(p,'/api/client/state') is not None)
        request(5080,'/api/admin/state',expected=403)
        request(5080,'/api/admin/events',expected=403)
        request(5080,'/api/admin/reports',expected=403)
        for route in ['vouchers','promotions','studio','gallery','reports/export','telegram','updates']:request(5080,'/api/admin/'+route,expected=403)
        request(5080,'/api/admin/notifications',expected=403)
        request(5080,'/api/device/events',expected=403)
        admin=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        request(5080,'/api/auth/login',{'password':'test-only-passphrase'},admin)
        assert not request(5080,'/api/admin/telegram',client=admin)['configured']
        assert not request(5080,'/api/admin/updates',client=admin)['autoInstall']
        request(5080,'/api/admin/telegram/test',{},admin,expected=409)
        request(5080,'/api/admin/telegram',{'enabled':True},admin,expected=409)
        rooms=request(5080,'/api/admin/state',client=admin)['rooms']
        assert rooms[0]['name']=='Imported room'
        assert legacy.read_bytes()==original
        assert db_snapshot('master')['rooms'][0]['name']=='Imported room'
        for i,r in enumerate(rooms):request(5081+i,'/api/client/pair',{'master':'http://127.0.0.1:5080','room':r['id'],'key':r['key']})
        def publish(target,title,price):
            request(5080,'/api/admin/publish',{'target':target,'title':title,'background':'#ffffff','image':'','seconds':2,'prepareSeconds':2,'afterSeconds':3,'shareAfterCapture':True,'shots':1,'price':price},admin)
        event_url='http://127.0.0.1:5080/api/admin/events'
        device_req=urllib.request.Request('http://127.0.0.1:5080/api/device/events',headers={'X-Room':rooms[0]['id'],'X-Device-Key':rooms[0]['key']})
        with admin.open(event_url,timeout=8) as admin_stream, urllib.request.urlopen(device_req,timeout=8) as device_stream:
            assert admin_stream.headers.get_content_type()=='text/event-stream'
            sse_event(admin_stream);sse_event(device_stream)
            publish('all','Gold trial',50000)
            sse_event(admin_stream);sse_event(device_stream)
        print('PASS realtime: authenticated Admin/device streams and publish invalidation')
        wait(lambda:all(request(p,'/api/client/state')['theme']['version']==2 for p in [5081,5082]))
        request(5081,'/api/client/start',{})
        s=request(5081,'/api/client/state');oid=s['active']['id'];assert s['active']['state']=='Pending'
        request(5081,'/api/client/capture',{},expected=409)
        for scenario,code in [('wrong-amount',422),('wrong-signature',401),('wrong-order',422)]:
            request(5080,'/api/admin/demo-payment/'+oid,{'scenario':scenario},admin,expected=code)
            assert request(5081,'/api/client/state')['active']['state']=='Pending'
        with urllib.request.urlopen('http://127.0.0.1:5081/api/client/qr') as qr:
            assert qr.read(8)==b'\x89PNG\r\n\x1a\n'
        request(5080,'/api/admin/demo-payment/'+oid,{'scenario':'valid'},admin)
        request(5080,'/api/admin/demo-payment/'+oid,{'scenario':'duplicate'},admin)
        report=request(5080,'/api/admin/reports',client=admin)
        with admin.open('http://127.0.0.1:5080/api/admin/reports/export') as csv:assert b'50000' in csv.read()
        assert report['totalRevenue']==50000 and report['todayRevenue']==50000 and report['todayPayments']==1
        assert sum(n['kind']=='PaymentVerified' and n['orderId']==oid for n in request(5080,'/api/admin/notifications',client=admin))==1
        wait(lambda:request(5081,'/api/client/state')['active']['state']=='Authorized')
        # A different room cannot report capture for room 01.
        def report_capture(room,at):
            payload={'state':'Capturing','appliedVersion':2,'orderId':oid,'captured':1,'captures':[{'orderId':oid,'kind':'CaptureComplete','count':1,'at':at}]}
            req=urllib.request.Request('http://127.0.0.1:5080/api/device/heartbeat',data=json.dumps(payload).encode(),headers={'Content-Type':'application/json','X-Room':room['id'],'X-Device-Key':room['key']})
            with urllib.request.urlopen(req,timeout=10) as r:assert r.status==200
        from datetime import datetime, timezone
        report_capture(rooms[1],datetime.now(timezone.utc).isoformat())
        assert not any(n['kind']=='CaptureComplete' and n['orderId']==oid for n in request(5080,'/api/admin/notifications',client=admin))
        # Simulate hard process exits after authorization and before capture.
        stop(client1)
        stop(master)
        assert db_snapshot('client1')['active']['id']==oid
        assert db_snapshot('master')['orders'][0]['state']=='Authorized'
        master=launch('master',5080);client1=launch('client1',5081)
        wait(lambda:request(5080,'/api/auth/status') is not None)
        request(5080,'/api/auth/login',{'password':'test-only-passphrase'},admin)
        wait(lambda:request(5081,'/api/client/state')['online'])
        recovered=request(5081,'/api/client/state')
        assert recovered['active']['id']==oid and recovered['active']['state']=='Authorized'
        assert legacy.read_bytes()==original
        request(5081,'/api/client/capture',{},expected=409)
        request(5081,'/api/client/frame',{'frame':'classic'})
        request(5081,'/api/client/capture',{})
        first=request(5081,'/api/client/state');assert first['capturePhase']=='Prepare' and first['captured']==0
        wait(lambda:request(5081,'/api/client/state')['capturePhase']=='Countdown')
        wait(lambda:request(5081,'/api/client/state')['capturePhase']=='After')
        first=request(5081,'/api/client/state');assert first['captured']==1 and first['shareUrl']
        share=first['shareUrl']
        with urllib.request.urlopen(share+'/photo/1') as r:assert r.read(2)==b'\xff\xd8'
        # Emulate a phone Host on the LAN: only token-scoped gallery and CSS, not control API.
        lanhost={'Host':'192.168.56.3:5081'}
        with urllib.request.urlopen(urllib.request.Request(share,headers=lanhost)) as r:assert b'LOCAL GALLERY' in r.read()
        try:
            urllib.request.urlopen(urllib.request.Request('http://127.0.0.1:5081/api/client/state',headers=lanhost))
            raise AssertionError('LAN control endpoint exposed')
        except urllib.error.HTTPError as e:assert e.code==403
        for forbidden in ['/api/client/events','/share/'+'0'*64+'/events']:
            try:
                urllib.request.urlopen(urllib.request.Request('http://127.0.0.1:5081'+forbidden,headers=lanhost),timeout=8)
                raise AssertionError('Unauthorized stream exposed')
            except urllib.error.HTTPError as e:assert e.code==403
        with urllib.request.urlopen(urllib.request.Request(share+'/events',headers=lanhost),timeout=8) as stream:
            sse_event(stream)
        with urllib.request.urlopen('http://127.0.0.1:5081/api/client/share-qr?order='+oid) as r:assert r.read(4)==b'\x89PNG'
        publish('all','Next version',0)
        wait(lambda:request(5082,'/api/client/state')['theme']['version']==3)
        assert request(5081,'/api/client/state')['theme']['version']==2
        wait(lambda:request(5081,'/api/client/state')['stage']=='Review')
        wait(lambda:any(n['kind']=='CaptureComplete' and n['orderId']==oid for n in request(5080,'/api/admin/notifications',client=admin)))
        first_notice=next(n for n in request(5080,'/api/admin/notifications',client=admin) if n['kind']=='CaptureComplete' and n['orderId']==oid)
        report_capture(rooms[0],first_notice['at'])
        assert sum(n['kind']=='CaptureComplete' and n['orderId']==oid for n in request(5080,'/api/admin/notifications',client=admin))==1
        design=request(5081,'/api/client/state')['designs'][0]
        with urllib.request.urlopen('http://127.0.0.1:5081/api/client/design-photo/'+design['id']+'?order='+oid) as img:
            assert img.read(2)==b'\xff\xd8'
        request(5081,'/api/client/checkout',{'selections':[{'designId':design['id'],'copies':1}]})
        request(5081,'/api/client/finish',{})
        order=next(o for o in request(5080,'/api/admin/state',client=admin)['orders'] if o['id']==oid)
        assert all(order[k] for k in ['created','paidAt','capturedAt','completedAt'])
        assert request(5080,'/api/admin/reports',client=admin)['totalRevenue']==50000
        print('PASS operations: verified revenue, deduplicated capture notice and order timestamps')
        wait(lambda:any(x['id']==oid and x['storage']=='MasterSynced' for x in request(5080,'/api/admin/gallery',client=admin)))
        media=next(x['media'] for x in request(5080,'/api/admin/gallery',client=admin) if x['id']==oid)
        assert len(media['uploaded'])==2
        path='/api/admin/gallery/'+oid+'/photo-1'
        with admin.open('http://127.0.0.1:5080'+path) as image:assert image.read()[:2]==b'\xff\xd8'
        request(5080,path,expected=403)
        rule={'id':'TEST10','kind':'voucher','name':'Test voucher','mode':'percent','value':10,'enabled':True,'limit':1}
        request(5080,'/api/admin/discounts',rule,admin)
        assert request(5080,'/api/admin/vouchers',client=admin)[0]['id']=='TEST10'
        rule.update(id='PROMO20',kind='promotion',value=20,enabled=False)
        request(5080,'/api/admin/discounts',rule,admin)
        assert request(5080,'/api/admin/promotions',client=admin)[0]['id']=='PROMO20'
        assert 'classic' in request(5080,'/api/admin/studio',client=admin)['frames']
        with urllib.request.urlopen(share+'/photo/1') as r:assert r.read(2)==b'\xff\xd8'
        with urllib.request.urlopen(share+'/design/'+design['id']) as r:assert r.read(2)==b'\xff\xd8'
        try:
            urllib.request.urlopen(share+'/photo/2')
            raise AssertionError('Unentitled photo')
        except urllib.error.HTTPError as e:assert e.code==404
        print('PASS: persistent capture phases, per-session QR and archived LAN gallery')
        wait(lambda:request(5081,'/api/client/state')['theme']['version']==3)
        request(5082,'/api/client/start',{})
        assert request(5082,'/api/client/state')['active']['state']=='Authorized'
        request(5082,'/api/client/frame',{'frame':'ivory'})
        request(5082,'/api/client/capture',{})
        wait(lambda:request(5082,'/api/client/state')['stage']=='Review')
        design=request(5082,'/api/client/state')['designs'][0]
        request(5082,'/api/client/checkout',{'selections':[{'designId':design['id'],'copies':1}]})
        request(5082,'/api/client/finish',{})
        request(5082,'/api/client/start',{'packageId':'plus'})
        order=request(5082,'/api/client/state')['active']
        assert order['price']==20000 and order['snapshot']['shots']==1
        request(5080,'/api/admin/demo-payment/'+order['id'],{'scenario':'expire'},admin)
        wait(lambda:request(5082,'/api/client/state')['active']['state']=='Expired')
        request(5080,'/api/admin/demo-payment/'+order['id'],{'scenario':'valid'},admin,expected=409)
        request(5082,'/api/client/capture',{},expected=409)
        request(5082,'/api/client/cancel',{})
        events=request(5080,'/api/admin/state',client=admin)['paymentEvents']
        assert sum(e['outcome']=='Verified' for e in events)==1
        assert any(e['outcome']=='Duplicate' for e in events)
        assert request(5080,'/api/admin/state',client=admin)['total']==2
        request(5080,'/api/admin/rooms',{'id':'03','name':'Room 03'},expected=403)
        request(5080,'/api/admin/rooms',{'id':'03','name':'Room 03'},admin)
        request(5080,'/api/admin/rooms',{'id':'03','name':'Duplicate'},admin,expected=409)
        request(5080,'/api/admin/rooms',{'id':'bad','name':'Invalid'},admin,expected=400)
        rooms=request(5080,'/api/admin/state',client=admin)['rooms']
        third=next(r for r in rooms if r['id']=='03')
        assert third['theme']['title']=='Next version' and third['theme']['price']==0
        launch('client3',5083)
        wait(lambda:request(5083,'/api/client/state') is not None)
        request(5083,'/api/client/pair',{'master':'http://127.0.0.1:5080','room':'03','key':third['key']})
        request(5080,'/api/admin/rooms/03/rename',{'name':'Studio 03'},admin)
        publish('03','Third room',0)
        wait(lambda:request(5083,'/api/client/state')['theme']['title']=='Third room')
        assert request(5082,'/api/client/state')['theme']['title']=='Next version'
        publish('all','Global update',0)
        wait(lambda:request(5082,'/api/client/state')['theme']['title']=='Global update')
        assert request(5083,'/api/client/state')['theme']['title']=='Third room'
        request(5080,'/api/admin/rooms/03/overrides',{},admin)
        wait(lambda:request(5083,'/api/client/state')['theme']['title']=='Global update')
        request(5083,'/api/client/start',{})
        request(5080,'/api/admin/rooms/03/archive',{},admin,expected=409)
        request(5083,'/api/client/frame',{'frame':'ivory'})
        request(5083,'/api/client/capture',{})
        wait(lambda:request(5083,'/api/client/state')['stage']=='Review')
        design=request(5083,'/api/client/state')['designs'][0]
        request(5083,'/api/client/checkout',{'selections':[{'designId':design['id'],'copies':1}]})
        request(5083,'/api/client/finish',{})
        wait(lambda:next(r for r in request(5080,'/api/admin/state',client=admin)['rooms'] if r['id']=='03')['state']=='Idle')
        request(5080,'/api/admin/rooms/03/archive',{},admin)
        wait(lambda:not request(5083,'/api/client/state')['online'])
        request(5083,'/api/client/start',{},expected=503)
        snapshot=request(5080,'/api/admin/state',client=admin)
        assert any(r['id']=='03' and not r['enabled'] and r['name']=='Studio 03' for r in snapshot['rooms'])
        assert any(o['room']=='03' and o['state']=='Completed' for o in snapshot['orders'])
        assert db_snapshot('master')['orders'][-1]['state']=='Completed'
        # New room pairs through pinned HTTPS, not through its old long key.
        request(5080,'/api/admin/rooms',{'id':'04','name':'Secure room'},admin)
        before=next(r for r in request(5080,'/api/admin/state',client=admin)['rooms'] if r['id']=='04')
        code=request(5080,'/api/admin/rooms/04/pair-code',{},admin)
        launch('client4',5084)
        wait(lambda:request(5084,'/api/client/state') is not None)
        body={'master':'https://127.0.0.1:'+str(code['port']),'room':'04','code':code['code'],'fingerprint':code['fingerprint']}
        wrong=dict(body,fingerprint='0'*64)
        request(5084,'/api/client/pair-secure',wrong,expected=503)
        request(5084,'/api/client/pair-secure',body)
        wait(lambda:request(5084,'/api/client/state')['online'])
        assert request(5084,'/api/client/state')['secure']
        launch('client5',5085)
        wait(lambda:request(5085,'/api/client/state') is not None)
        request(5085,'/api/client/pair-secure',body,expected=403)
        request(5085,'/api/client/pair',{'master':'http://127.0.0.1:5080','room':'04','key':before['key']},expected=503)
        request(5080,'/api/admin/rooms/04/pair-code',{},admin,expected=409)
        print('PASS: HTTPS fingerprint rejection, one-use code and old credential revocation')
        catalog={'packages':[{'id':'studio','name':'Studio custom','shots':4,'price':45000,'slots':2,'includedPrints':3,'maxDesigns':5}]}
        request(5080,'/api/admin/packages',catalog,expected=403)
        request(5080,'/api/admin/packages',{'packages':[]},admin,expected=400)
        request(5080,'/api/admin/packages',catalog,admin)
        wait(lambda:request(5084,'/api/client/state')['packages']==catalog['packages'])
        request(5084,'/api/client/start',{'packageId':'studio'})
        paid=request(5084,'/api/client/state')['active']
        assert paid['price']==45000 and paid['snapshot']['shots']==4
        cash='/api/admin/demo-cash/'+paid['id']
        request(5080,cash,{'amount':44000,'confirm':True},admin,expected=422)
        request(5080,cash,{'amount':45000,'confirm':True},admin)
        duplicate=request(5080,cash,{'amount':45000,'confirm':True},admin)
        assert duplicate['outcome']=='Duplicate'
        wait(lambda:request(5084,'/api/client/state')['active']['state']=='Authorized')
        assert request(5084,'/api/client/state')['active']['paymentMethod']=='DemoCash'
        request(5084,'/api/client/frame',{'frame':'classic'})
        request(5084,'/api/client/capture',{})
        wait(lambda:request(5084,'/api/client/state')['stage']=='Review')
        s=request(5084,'/api/client/state');first=s['designs'][0];order=s['active']['id']
        assert first['slots']==[1,2]
        second=request(5084,'/api/client/designs',{'name':'Second','frame':'noir','slots':[3,4],'filters':['mono','warm']})
        third=request(5084,'/api/client/designs',{'name':'Third','frame':'ivory','slots':[2,3],'filters':['cool','original']})
        def image(path):
            with urllib.request.urlopen('http://127.0.0.1:5084'+path+'?order='+order) as r:return r.read()
        original=image('/api/client/photo/photo-1.jpg')
        request(5084,'/api/client/retake',{'photos':[1]})
        wait(lambda:request(5084,'/api/client/state')['stage']=='Review')
        s=request(5084,'/api/client/state')
        assert s['retakeUsed'] and s['captured']==5 and s['designs'][0]==first
        assert image('/api/client/photo/photo-1.jpg')==original
        request(5084,'/api/client/retake',{'photos':[2]},expected=409)
        second=request(5084,'/api/client/designs',{'id':second['id'],'name':'Second revised','frame':'ivory','slots':[5,4],'filters':['mono','warm'],'revision':1})
        assert second['revision']==2
        assert image('/api/client/design-photo/'+second['id'])[:2]==b'\xff\xd8'
        request(5084,'/api/client/checkout',{'selections':[{'designId':first['id'],'copies':4}]},expected=409)
        request(5084,'/api/client/checkout',{'selections':[{'designId':first['id'],'copies':2},{'designId':second['id'],'copies':1}]})
        assert image('/api/client/delivery/'+first['id'])[:2]==b'\xff\xd8'
        try:
            image('/api/client/delivery/'+third['id'])
            raise AssertionError('Unselected design must not be delivered')
        except urllib.error.HTTPError as e:assert e.code==404
        request(5084,'/api/client/finish',{})
        archived=db_snapshot('client4')['completedSessions'][-1]
        assert archived['orderId']==order and len(archived['designs'])==3 and len(archived['checkout'])==2
        print('PASS: initial frame gate, independent designs, selected retake, revision lock and selected-only local delivery')
        ticket=request(5084,'/api/client/support/open',{'reason':'Need help'})
        tid=ticket['id']
        assert ticket['room']=='04'
        request(5080,'/api/admin/support',expected=403)
        import uuid
        reply={'id':str(uuid.uuid4()),'text':'Support response'}
        request(5080,'/api/admin/support/'+tid+'/reply',reply,admin)
        request(5080,'/api/admin/support/'+tid+'/reply',reply,admin)
        chat=request(5084,'/api/client/support')['ticket']
        assert len(chat['messages'])==2 and chat['messages'][-1]['sender']=='Admin'
        assert request(5082,'/api/client/support')['ticket'] is None
        request(5084,'/api/client/support/close',{})
        assert request(5084,'/api/client/support')['ticket'] is None
        assert next(t for t in request(5080,'/api/admin/support',client=admin) if t['id']==tid)['state']=='Closed'
        # Encrypted online database snapshot and fresh-directory restore.
        backup=Path(tmp)/'test.dtbackup'
        req=urllib.request.Request('http://127.0.0.1:5080/api/admin/backup/export',data=json.dumps({'passphrase':'test-backup-passphrase'}).encode(),headers={'Content-Type':'application/json'})
        with admin.open(req,timeout=30) as r:backup.write_bytes(r.read())
        assert backup.read_bytes().startswith(b'DEOTISDB1M')
        restore=Path(tmp)/'restored'
        env=dict(os.environ,DEOTIS_MODE='master',DEOTIS_DATA=str(restore),DEOTIS_NO_BROWSER='1')
        exe=Path('out/master/DeoTisBooth-Master.exe').resolve()
        bad=subprocess.run([str(exe),'--restore-db',str(backup)],env=env,input='wrong-passphrase\n',text=True,timeout=30)
        assert bad.returncode!=0 and not (restore/'master.sqlite3').exists()
        good=subprocess.run([str(exe),'--restore-db',str(backup)],env=env,input='test-backup-passphrase\n',text=True,timeout=30)
        assert good.returncode==0
        with closing(sqlite3.connect(str(restore/'master.sqlite3'))) as con:
            restored=json.loads(con.execute('SELECT payload FROM app_state WHERE id=1').fetchone()[0])
            assert any(o['id']==order and o['state']=='Completed' for o in restored['orders'])
            assert any(t['id']==tid and t['state']=='Closed' for t in restored['supportTickets'])
        print('PASS: isolated room support chat, duplicate reply, encrypted snapshot and fresh-folder restore')
        events=request(5080,'/api/admin/state',client=admin)['paymentEvents']
        assert sum(e['outcome']=='DemoCashVerified' for e in events)==1
        # Exercise the actual quote/creation contract with the 45,000 VND studio package.
        request(5080,'/api/admin/discounts',{'id':'TEST10','kind':'voucher','name':'One use','mode':'percent','value':10,'enabled':True,'limit':1},admin)
        request(5080,'/api/admin/discounts',{'id':'PROMO20','kind':'promotion','name':'Promo','mode':'percent','value':20,'enabled':True},admin)
        quote=request(5084,'/api/client/quote',{'packageId':'studio','voucher':'TEST10'})
        assert quote['price']==36000 and quote['discountId']=='PROMO20'
        request(5080,'/api/admin/discounts',{'id':'PROMO20','kind':'promotion','name':'Promo','mode':'percent','value':20,'enabled':False},admin)
        request(5080,'/api/admin/discounts',{'id':'OLD','kind':'voucher','name':'Expired','mode':'fixed','value':1000,'enabled':True,'until':'2020-01-01T00:00:00Z'},admin)
        request(5084,'/api/client/quote',{'packageId':'studio','voucher':'OLD'},expected=400)
        quote=request(5084,'/api/client/quote',{'packageId':'studio','voucher':' test10 '})
        assert quote['price']==40500 and quote['voucher']=='TEST10'
        request(5084,'/api/client/start',{'packageId':'studio','voucher':'TEST10','expectedPrice':40500})
        assert request(5084,'/api/client/state')['active']['price']==40500
        request(5082,'/api/client/quote',{'packageId':'studio','voucher':'TEST10'},expected=400)
        request(5084,'/api/client/cancel',{})
        assert request(5082,'/api/client/quote',{'packageId':'studio','voucher':'TEST10'})['price']==40500
        request(5080,'/api/admin/rooms/04/intake',{'accepting':False},admin)
        wait(lambda:request(5084,'/api/client/state')['theme']['accepting']==False)
        request(5084,'/api/client/start',{'packageId':'studio'},expected=409)
        request(5080,'/api/admin/rooms/04/intake',{'accepting':True},admin)
        request(5080,'/api/admin/studio',{'frames':['noir'],'filters':['original'],'audio':False},admin)
        wait(lambda:request(5084,'/api/client/state')['theme']['accepting'] and request(5084,'/api/client/state')['frames']==['noir'])
        print('PASS modules: verified quote, best discount, reservation release, intake lock, studio publish and media sync')
        print('PASS: per-field inheritance, configurable package catalog and idempotent demo cash')
        print('PASS: legacy JSON migration, SQLite integrity and authorized session recovery after restart')
        print('PASS: dynamic third room, inherited default, isolated publish, archive guard and preserved order history')
        print('PASS: admin authorization, 2 room pairing, config publish, paid demo gate, duplicate confirmation, deferred config, free order and completion')
    finally:
        for p in ps:p.terminate()
        for p in ps:p.wait(timeout=15)
