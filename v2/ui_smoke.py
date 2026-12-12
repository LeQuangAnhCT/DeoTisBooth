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

def layout(page, name, sizes):
    original=page.viewport_size
    for width,height in sizes:
        page.set_viewport_size({"width":width,"height":height})
        page.evaluate("document.fonts.ready")
        assert page.evaluate("document.documentElement.scrollWidth <= window.innerWidth+2"), f"Horizontal overflow: {name} {width}x{height}"
        assert page.evaluate("getComputedStyle(document.documentElement).getPropertyValue('--gold').trim()")=="#b79550", "Design tokens missing"
        page.screenshot(path=str(screenshots/f"{name}-{width}x{height}.png"),full_page=True)
    page.set_viewport_size(original)

with tempfile.TemporaryDirectory() as root:
    processes=[]
    def launch(role,port):
        exe=Path("out")/role/("DeoTisBooth-"+role.capitalize()+".exe")
        env=dict(os.environ,DEOTIS_MODE=role,DEOTIS_PORT=str(port),
                 DEOTIS_TLS_PORT="5543",DEOTIS_DATA=str(Path(root)/role),DEOTIS_NO_BROWSER="1")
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
            admin.locator("#password").fill("ui-test-passphrase")
            admin.locator("#loginForm button").click()
            expect(admin.locator("#workspace")).to_be_visible(timeout=20000)
            layout(admin,"admin-overview",[(1280,800),(1024,768),(800,600),(390,844)])
            admin.locator("aside [data-tab=designer]").click()
            layout(admin,"admin-designer",[(1280,800),(800,600)])
            admin.locator("#title").fill("Studio UI test")
            admin.wait_for_timeout(3300)
            expect(admin.locator("#title")).to_have_value("Studio UI test")
            admin.locator("#target").select_option("01")
            expect(admin.locator("#appDialog")).to_be_visible()
            admin.locator("#appDialog [data-no]").click()
            expect(admin.locator("#target")).to_have_value("all")
            expect(admin.locator("#title")).to_have_value("Studio UI test")
            admin.locator("#seconds").fill("1")
            admin.locator("#shots").fill("2")
            admin.locator("#price").fill("10000")
            admin.locator("#publish button.primary").click()
            expect(admin.locator("#msg")).to_contain_text("Đã xuất bản")
            data=admin.request.get("http://127.0.0.1:5180/api/admin/state").json()
            key=next(r["key"] for r in data["rooms"] if r["id"]=="01")
            guest.goto("http://127.0.0.1:5181/guest.html")
            expect(guest.locator("#pair")).to_be_visible()
            guest.locator("#pairMode").select_option("legacy")
            expect(guest.locator("#fingerprintLabel")).to_be_hidden()
            expect(guest.locator("#key")).to_have_attribute("maxlength","64")
            guest.locator("#master").fill("http://127.0.0.1:5180")
            guest.locator("#key").fill(key)
            assert len(guest.locator("#key").input_value())==64, "Demo credential truncated"
            with guest.expect_response(lambda r: r.url.endswith("/api/client/pair") and r.request.method=="POST") as paired:
                guest.locator("#pairForm button").click()
            assert paired.value.ok, f"Pair request returned {paired.value.status}"
            expect(guest.locator("#begin")).to_be_visible(timeout=20000)
            layout(guest,"guest-welcome",[(1024,768),(600,800)])
            guest.locator("#begin").click()
            expect(guest.locator("#packages [data-package=basic]")).to_be_visible()
            layout(guest,"guest-packages",[(1024,768),(800,600),(390,844)])
            assert guest.locator("#packages [data-package=basic]").evaluate("(el)=>el.getBoundingClientRect().height>=48")
            guest.locator("#packages [data-package=basic]").click()
            guest.locator("#packages [data-package=basic]").evaluate("(el)=>el.dataset.probe='preserve'")
            guest.wait_for_timeout(2300)
            expect(guest.locator("#packages [data-package=basic]")).to_have_attribute("data-probe","preserve")
            guest.locator("#start").click()
            expect(guest.locator("#payment")).to_be_visible()
            layout(guest,"guest-payment",[(1024,768),(800,600)])
            expect(guest.locator("#capture")).not_to_be_visible()
            admin.locator("aside [data-tab=payments]").click()
            admin.locator("#orders [data-scenario=valid]").click()
            expect(guest.locator("#frameSelect")).to_be_visible(timeout=20000)
            guest.locator("#frameCards .frameChoice").first.click()
            expect(guest.locator("#capture")).to_be_visible()
            guest.locator("#capture").click()
            expect(guest.locator("#studio")).to_be_visible(timeout=30000)
            expect(guest.locator("#studioTabs")).to_be_visible()
            layout(guest,"guest-studio",[(1280,800),(1024,768),(800,600),(390,844)])
            assert guest.locator("#studioTabs button").first.evaluate("(el)=>el.getBoundingClientRect().height>=48")
            assert guest.locator(".designPaper").evaluate("(el)=>{const r=el.getBoundingClientRect();return Math.abs(r.width/r.height-2/3)<0.05}")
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
            guest.locator("#appDialog [data-yes]").click()
            expect(guest.locator("#result")).to_be_visible()
            expect(guest.locator("#deliveryItems a")).to_have_count(1)
            layout(guest,"guest-delivery",[(1024,768),(800,600)])
            guest.locator("#finish").click()
            guest.locator("#appDialog [data-yes]").click()
            expect(guest.locator("#welcome")).to_be_visible(timeout=20000)
            # At practical kiosk dimensions, no horizontal overflow.
            for page in [admin,guest]:
                assert page.evaluate("document.documentElement.scrollWidth <= window.innerWidth+2")
            assert not errors,errors
            browser.close()
            print("PASS: real Chromium Master/Guest UI journey, stable polling, unsaved guards, tabs and checkout")
    finally:
        for proc in processes:proc.terminate()
        for proc in processes:proc.wait(timeout=20)
