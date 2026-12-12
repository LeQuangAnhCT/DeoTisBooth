"""Windows browser UI regression against the actual published ASP.NET apps.
Not a WebView2 desktop/hardware test. Run after smoke.py.
"""
import os, subprocess, tempfile, time, urllib.request
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

def wait_http(url):
    end=time.monotonic()+45
    while time.monotonic()<end:
        try:
            with urllib.request.urlopen(url,timeout=2) as r:
                if r.status==200:return
        except OSError:pass
        time.sleep(.25)
    raise AssertionError("Backend not ready: "+url)

screenshots=Path("out/ui-screenshots")
screenshots.mkdir(parents=True,exist_ok=True)
coverage=set()
layout_count=0
ADMIN_TABS=["overview","rooms","designer","packages","payments","support","backup","devices","system","notifications","benefits","library","gallery"]
SIZES=[(1280,800),(800,600),(390,844)]
GUEST_SIZES=[(1024,768),(800,600),(390,844)]

def layout(page, name, sizes):
    global layout_count
    coverage.add(name)
    original=page.viewport_size
    for width,height in sizes:
        page.set_viewport_size({"width":width,"height":height})
        page.evaluate("document.fonts.ready")
        assert page.evaluate("""() => {const e=[...document.styleSheets].find(s=>s.href?.endsWith('/theme.css'));const imports=e?[...e.cssRules].filter(r=>r.type===CSSRule.IMPORT_RULE):[];return imports.length===5&&imports.every(r=>r.styleSheet&&r.styleSheet.cssRules.length>0)}"""), "Missing CSS import"
        assert page.evaluate("document.documentElement.scrollWidth <= window.innerWidth+2"), f"Horizontal overflow: {name} {width}x{height}"
        assert page.evaluate("getComputedStyle(document.documentElement).getPropertyValue('--gold').trim()")=="#b79550", "Design tokens missing"
        page.screenshot(path=str(screenshots/f"{name}-{width}x{height}.png"),full_page=True,animations="disabled")
        layout_count+=1
    page.set_viewport_size(original)

with tempfile.TemporaryDirectory() as root:
    processes=[]
    def launch(role,port):
        exe=Path("out")/role/("DeoTisBooth-"+role.capitalize()+".exe")
        env=dict(os.environ,DEOTIS_MODE=role,DEOTIS_PORT=str(port),
                 DEOTIS_TLS_PORT="5543",DEOTIS_DATA=str(Path(root)/role),DEOTIS_NO_BROWSER="1",DEOTIS_SHARE_HOST="127.0.0.1",DEOTIS_TELEGRAM_BOT_TOKEN="",DEOTIS_TELEGRAM_CHAT_ID="")
        processes.append(subprocess.Popen([str(exe.resolve())],env=env))
    try:
        launch("master",5180);launch("client",5181)
        wait_http("http://127.0.0.1:5180/api/auth/status")
        wait_http("http://127.0.0.1:5181/api/client/state")
        with sync_playwright() as p:
            browser=p.chromium.launch()
            admin=browser.new_page(viewport={"width":1280,"height":800})
            guest=browser.new_page(viewport={"width":1024,"height":768})
            errors=[]
            for page in [admin,guest]:
                page.on("pageerror",lambda e:errors.append(str(e)))
                page.set_default_timeout(15000)
            admin.goto("http://127.0.0.1:5180/admin.html")
            layout(admin,"admin-login",SIZES)
            admin.locator("#password").fill("ui-test-passphrase")
            admin.locator("#loginForm button").click()
            expect(admin.locator("#workspace")).to_be_visible(timeout=20000)
            expect(admin.locator("body")).to_have_attribute("data-realtime","connected")
            for tab in ADMIN_TABS:
                admin.locator(f"aside [data-tab={tab}]").click()
                expect(admin.locator(f"#{tab}")).to_be_visible()
                expect(admin.locator(f"aside [data-tab={tab}]")).to_have_attribute("aria-current","page")
                assert admin.locator(f"#{tab}").evaluate("(el)=>getComputedStyle(el).animationName")== "enterView"
                assert admin.locator("aside [aria-current=page]").count()==1
                layout(admin,"admin-"+tab,SIZES)
            admin.locator("aside [data-tab=designer]").click()
            admin.locator("#title").fill("Studio UI test")
            admin.wait_for_timeout(3300)
            expect(admin.locator("#title")).to_have_value("Studio UI test")
            admin.locator("#target").select_option("01")
            expect(admin.locator("#appDialog")).to_be_visible()
            layout(admin,"admin-dialog",[(1280,800),(390,844)])
            admin.locator("#appDialog [data-no]").click()
            expect(admin.locator("#target")).to_have_value("all")
            expect(admin.locator("#title")).to_have_value("Studio UI test")
            expect(admin.locator("#prepareSeconds")).to_have_value("5")
            expect(admin.locator("#afterSeconds")).to_have_value("5")
            admin.locator("#prepareSeconds").fill("2")
            admin.locator("#seconds").fill("3")
            admin.locator("#afterSeconds").fill("4")
            admin.locator("#shots").fill("3")
            admin.locator("#price").fill("10000")
            admin.locator("#publish button.primary").click()
            expect(admin.locator("#msg")).to_contain_text("Đã xuất bản")
            data=admin.request.get("http://127.0.0.1:5180/api/admin/state").json()
            key=next(r["key"] for r in data["rooms"] if r["id"]=="01")
            guest.goto("http://127.0.0.1:5181/guest.html")
            expect(guest.locator("#pair")).to_be_visible()
            layout(guest,"guest-pair-secure",GUEST_SIZES)
            guest.locator("#pairMode").select_option("legacy")
            expect(guest.locator("#fingerprintLabel")).to_be_hidden()
            expect(guest.locator("#key")).to_have_attribute("maxlength","64")
            layout(guest,"guest-pair-legacy",GUEST_SIZES)
            guest.locator("#master").fill("http://127.0.0.1:5180")
            guest.locator("#key").fill(key)
            assert len(guest.locator("#key").input_value())==64, "Demo credential truncated"
            with guest.expect_response(lambda r: r.url.endswith("/api/client/pair") and r.request.method=="POST") as paired:
                guest.locator("#pairForm button").click()
            assert paired.value.ok, f"Pair request returned {paired.value.status}"
            expect(guest.locator("#begin")).to_be_visible(timeout=20000)
            expect(guest.locator("body")).to_have_attribute("data-realtime","connected")
            # No fixed-interval HTTP state polling while both streams are open.
            idle_gets=[]
            def count_idle(r):
                if r.method=="GET" and r.url.endswith(("/api/client/state","/api/admin/state","/api/admin/support")):idle_gets.append(r.url)
            admin.on("request",count_idle);guest.on("request",count_idle)
            guest.wait_for_timeout(1500);idle_gets.clear()
            guest.wait_for_timeout(3500)
            assert not idle_gets, f"Unexpected idle polling: {idle_gets}"
            admin.remove_listener("request",count_idle);guest.remove_listener("request",count_idle)
            print("PASS realtime: browser SSE connected, no idle state polling")
            # A second authenticated Admin tab must receive config changes without
            # losing an unsaved field on the original tab.
            peer_context=browser.new_context(viewport={"width":1280,"height":800})
            try:
                peer_page=peer_context.new_page()
                peer_page.goto("http://127.0.0.1:5180/admin.html")
                peer_page.locator("#password").fill("ui-test-passphrase")
                peer_page.locator("#loginForm button").click()
                expect(peer_page.locator("body")).to_have_attribute("data-realtime","connected")
                admin.locator("aside [data-tab=designer]").click()
                peer_page.locator("aside [data-tab=designer]").click()
                peer_page.locator("#title").fill("Unsaved peer title")
                admin.locator("#title").fill("Live title from Master")
                admin.locator("#publish button.primary").click()
                expect(guest.locator("#title")).to_have_text("Live title from Master",timeout=10000)
                expect(peer_page.locator("#title")).to_have_value("Unsaved peer title")
                peer_page.locator("#reloadTheme").click()
                peer_page.locator("#appDialog [data-yes]").click()
                expect(peer_page.locator("#title")).to_have_value("Live title from Master")
                print("PASS realtime: live theme propagation and unsaved draft guard")
            finally:
                peer_context.close()
            layout(guest,"guest-welcome",GUEST_SIZES)
            guest.locator("#guestHelp").click()
            expect(guest.locator("#guestSupport")).to_be_visible()
            layout(guest,"guest-support",GUEST_SIZES)
            guest.locator("#supportReasons button").first.click()
            expect(guest.locator("#guestReply")).to_be_visible()
            admin.locator("aside [data-tab=support]").click()
            expect(admin.locator("#ticketList button").first).to_be_visible(timeout=20000)
            admin.locator("#ticketList button").first.click()
            expect(admin.locator("#replyForm")).to_be_visible(timeout=20000)
            admin.locator("#replyText").fill("CSS demo support reply")
            admin.locator("#replyForm button").first.click()
            expect(guest.locator("#guestChat")).to_contain_text("CSS demo support reply",timeout=20000)
            layout(admin,"admin-support-chat",SIZES)
            layout(guest,"guest-support-chat",GUEST_SIZES)
            guest.locator("#guestCloseSupport").click()
            expect(guest.locator("#guestSupport")).to_be_hidden()
            guest.locator("#begin").click()
            expect(guest.locator("#packages [data-package=basic]")).to_be_visible()
            layout(guest,"guest-packages",[(1024,768),(800,600),(390,844)])
            assert guest.locator("#packages [data-package=basic]").evaluate("(el)=>el.getBoundingClientRect().height>=48")
            guest.locator("#packages [data-package=plus]").click()
            expect(guest.locator("#quotePrice")).to_have_text("30.000 đ")
            guest.locator("#voucherCode").fill("invalid")
            expect(guest.locator("#voucherStatus")).to_have_text("Mã voucher không tồn tại")
            expect(guest.locator("#start")).to_be_disabled()
            resp=admin.request.post("http://127.0.0.1:5180/api/admin/discounts",data={"id":"UI25","kind":"voucher","name":"UI voucher","mode":"percent","value":25,"enabled":True,"limit":1})
            assert resp.ok
            guest.locator("#voucherCode").fill(" ui25 ")
            expect(guest.locator("#quotePrice")).to_have_text("22.500 đ")
            expect(guest.locator("#voucherStatus")).to_contain_text("Voucher hợp lệ")
            expect(guest.locator("#start")).to_be_enabled()
            layout(guest,"guest-voucher",GUEST_SIZES)
            guest.locator("#voucherCode").fill("")
            guest.locator("#packages [data-package=basic]").click()
            expect(guest.locator("#quotePrice")).to_have_text("10.000 đ")
            guest.locator("#packages [data-package=basic]").evaluate("(el)=>el.dataset.probe='preserve'")
            guest.wait_for_timeout(2300)
            expect(guest.locator("#packages [data-package=basic]")).to_have_attribute("data-probe","preserve")
            guest.locator("#start").click()
            expect(guest.locator("#payment")).to_be_visible()
            layout(guest,"guest-payment",[(1024,768),(800,600)])
            expect(guest.locator("#capture")).not_to_be_visible()
            admin.locator("aside [data-tab=payments]").click()
            expect(admin.locator("#orders [data-scenario=valid]")).to_be_visible()
            layout(admin,"admin-payments-populated",SIZES)
            admin.locator("#orders [data-scenario=valid]").click()
            expect(guest.locator("#frameSelect")).to_be_visible(timeout=10000)
            layout(guest,"guest-frame",GUEST_SIZES)
            guest.locator("#frameCards .frameChoice").first.click()
            expect(guest.locator("#capture")).to_be_visible()
            guest.locator("#capture").click()
            expect(guest.locator("#captureArea")).to_be_visible()
            layout(guest,"guest-capture",[(1024,768),(800,600),(390,844)])
            assert guest.locator(".cameraStage").evaluate("(el)=>el.getBoundingClientRect().width>=600")
            expect(guest.locator("#lastShot")).to_be_visible(timeout=20000)
            assert guest.locator("#captureArea .shareBadge").count()==0
            expect(guest.locator("#count")).to_be_hidden()
            expect(guest.locator("#photos .captureThumb")).to_have_count(3)
            expect(guest.locator("#captureArea")).to_have_attribute("data-last-flash","1")
            assert guest.locator("#lastShot").evaluate("(el)=>el.getAnimations().some(a=>{const t=a.effect.getTiming();return t.duration===200&&t.delay===150})"), "Missing shutter pop timing"
            expect(guest.locator("#photos [data-state=pending]")).to_have_count(1)
            expect(guest.locator("#captureArea")).to_have_attribute("data-last-flight","1",timeout=3000)
            expect(guest.locator("#photos [data-state=ready]")).to_have_count(1,timeout=3000)
            share_url=guest.request.get("http://127.0.0.1:5181/api/client/state").json()["shareUrl"]
            assert share_url
            layout(guest,"guest-photo-review",[(1024,768)])
            # A phone is a separate browser context, without kiosk cookies.
            # browser.new_page() creates a single-page owned context, which
            # cannot create another page via guest.context.new_page().
            phone_context=browser.new_context(viewport={"width":390,"height":844},is_mobile=True,has_touch=True)
            try:
                gallery=phone_context.new_page()
                gallery.on("pageerror",lambda e:errors.append(str(e)))
                response=gallery.goto(share_url)
                assert response is not None and response.ok, "Gallery navigation failed"
                expect(gallery.get_by_role("link",name="Lưu ảnh",exact=True).first).to_be_visible()
                photo=gallery.locator("article img").first
                expect(photo).to_be_visible()
                expect(photo).to_have_js_property("complete",True)
                assert photo.evaluate("(el)=>el.naturalWidth>0"), "Gallery image failed to load"
                layout(gallery,"guest-phone-gallery",[(390,844)])
                expect(gallery.locator("article img")).to_have_count(3,timeout=25000)
                expect(guest.locator("#captureArea")).to_have_attribute("data-last-flash","3",timeout=7000)
                expect(guest.locator("#captureArea")).to_have_attribute("data-last-flight","3",timeout=7000)
                expect(guest.locator("#photos [data-state=ready]")).to_have_count(3,timeout=7000)
                print("PASS realtime: exactly three photos, flight to thumbnail and phone gallery updates")
            finally:
                phone_context.close()
            expect(guest.locator("#studio")).to_be_visible(timeout=45000)
            expect(guest.locator("#studioTabs")).to_be_visible()
            final_capture=guest.request.get("http://127.0.0.1:5181/api/client/state").json()
            assert final_capture["captured"]==final_capture["active"]["snapshot"]["shots"]==3
            assert guest.locator(".captureFlight").count()==0
            expect(guest.locator("#photos")).to_be_hidden()
            admin.locator("aside [data-tab=notifications]").click()
            expect(admin.locator("#noticeList")).to_contain_text("Chụp xong",timeout=15000)
            assert admin.locator("#noticeList .opsItem").filter(has_text="Chụp xong").count()==1
            expect(admin.locator("#noticeList")).to_contain_text("Đã xác nhận")
            layout(admin,"admin-notifications-populated",SIZES)
            admin.locator("aside [data-tab=overview]").click()
            expect(admin.locator("#metrics")).to_contain_text("10.000 đ")
            admin.locator("aside [data-tab=payments]").click()
            expect(admin.locator("#orders")).to_contain_text("Tạo đơn:")
            expect(admin.locator("#orders")).to_contain_text("Chụp xong:")
            expect(guest.locator("#liveDesignPreview .shareBadge img")).to_be_visible()
            assert guest.locator("#studio").evaluate("(el)=>getComputedStyle(el).animationName")=="enterView"
            layout(guest,"guest-studio",[(1280,800),(1024,768),(800,600),(390,844)])
            assert guest.locator("#studioTabs button").first.evaluate("(el)=>el.getBoundingClientRect().height>=48")
            assert guest.locator(".designPaper").evaluate("(el)=>{const r=el.getBoundingClientRect();return Math.abs(r.width/r.height-2/3)<0.05}")
            for i,tab in enumerate(["Ảnh","Khung","Filter","Mẫu đã lưu","Chụp lại","In ảnh"],1):
                guest.locator("#studioTabs").get_by_role("button",name=tab,exact=True).click()
                layout(guest,"studio-"+str(i),GUEST_SIZES)
            guest.locator("#studioTabs").get_by_role("button",name="Filter",exact=True).click()
            guest.locator("#studioPanel select").first.select_option("mono")
            expect(guest.locator("#draftStatus")).to_contain_text("chưa lưu")
            guest.locator("#studioTabs").get_by_role("button",name="Khung",exact=True).click()
            guest.locator("#studioPanel .frame-noir").click()
            guest.locator("#studioTabs").get_by_role("button",name="Filter",exact=True).click()
            expect(guest.locator("#studioPanel select").first).to_have_value("mono")
            guest.locator("#studioTabs").get_by_role("button",name="In ảnh",exact=True).click()
            expect(guest.locator("#studioPanel").get_by_role("button",name="Xác nhận in Demo")).to_be_disabled()
            guest.locator("#draftActions").get_by_role("button",name="Lưu mẫu",exact=True).click()
            expect(guest.locator("#draftStatus")).to_contain_text("Đã lưu")
            guest.locator("#studioPanel").get_by_role("button",name="Xác nhận in Demo").click()
            expect(guest.locator("#appDialog")).to_be_visible()
            layout(guest,"guest-dialog",GUEST_SIZES)
            assert guest.locator("#appDialog [data-yes]").evaluate("(el)=>el.getBoundingClientRect().height>=48"),"Guest dialog touch target"
            guest.locator("#appDialog [data-yes]").click()
            expect(guest.locator("#result")).to_be_visible()
            expect(guest.locator("#deliveryItems a.downloadLink")).to_have_count(1)
            expect(guest.locator("#deliveryItems .shareBadge img")).to_be_visible()
            layout(guest,"guest-delivery",[(1024,768),(800,600)])
            guest.locator("#finish").click()
            guest.locator("#appDialog [data-yes]").click()
            expect(guest.locator("#welcome")).to_be_visible(timeout=20000)
            # At practical kiosk dimensions, no horizontal overflow.
            for page in [admin,guest]:
                assert page.evaluate("document.documentElement.scrollWidth <= window.innerWidth+2")
            processes[0].terminate();processes[0].wait(timeout=20);processes.pop(0)
            expect(guest.locator("#maintenance")).to_be_visible(timeout=25000)
            layout(guest,"guest-maintenance",GUEST_SIZES)
            guest.emulate_media(reduced_motion="reduce")
            assert guest.locator("#guestHelp").evaluate("(el)=>parseFloat(getComputedStyle(el).transitionDuration)<=0.001")
            required={"admin-login","admin-dialog","admin-support-chat","admin-payments-populated",*("admin-"+x for x in ADMIN_TABS),"guest-pair-secure","guest-pair-legacy","guest-welcome","guest-support","guest-support-chat","guest-packages","guest-payment","guest-frame","guest-capture","guest-photo-review","guest-phone-gallery","guest-studio","guest-dialog","guest-delivery","guest-maintenance",*("studio-"+str(x) for x in range(1,7))}
            assert required<=coverage,required-coverage
            (screenshots/"coverage.txt").write_text(f"PASS: {len(coverage)} states, {layout_count} viewport checks\n"+"\n".join(sorted(coverage)),encoding="utf-8")
            print(f"PASS CSS browser: {len(coverage)} states / {layout_count} layouts")
            assert not errors,errors
            browser.close()
            print("PASS: real Chromium Master/Guest UI journey, stable realtime, unsaved guards, tabs and checkout")
    finally:
        for proc in processes:proc.terminate()
        for proc in processes:proc.wait(timeout=20)
