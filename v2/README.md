# DeoTisBooth 2.0 Preview 2 — LAN trial

This is a separate .NET 10 / ASP.NET Core local-first prototype. The old Python photo engine remains intact at the root.

## Windows
Download the two Desktop Preview2 CI artifacts, extract each completely. Start the top-level EXEs (not server subfolder). They launch an embedded WebView2 window and a hidden local server. Close the old preview before launching. Same-PC test: use http://127.0.0.1:5080 on Client. Master: run DeoTisBooth-Master.exe on PC01; open http://127.0.0.1:5080, create an Admin password. Allow TCP 5080 on the **private LAN only** if prompted; do not forward this port. In Rooms, reveal the pairing key for the desired room. On PC02 and PC03 run DeoTisBooth-Client.exe, enter the Master LAN IP (e.g. http://192.168.10.100:5080), room 01 or 02 and corresponding key. The client uses localhost port 5081. Guest does not log in. Use the Guest fullscreen button; this is NOT a locked kiosk. Keep the EXE process open.

Admin can publish title, background color or JPG/PNG, countdown, shot count and demo price to one or both rooms. Clients poll every 2 seconds and defer configuration changes until idle. Orders are keyed by UUID; device tokens bind requests to rooms. Nonzero price requires a local Admin demo confirmation; no real payment or photo/print occurs. Zero price authorizes a demo immediately. Pending orders can be cancelled. Active sessions are persisted, and completion can be retried after network loss.

## Developer
dotnet run --project v2 (Master default); set DEOTIS_MODE=client for a client. DEOTIS_PORT, DEOTIS_DATA and DEOTIS_NO_BROWSER=1 override defaults. Static web assets are copied to output by the project. Data is stored in %LOCALAPPDATA%/DeoTisBooth/Master or Client. Do not delete Client data with an active order. For a fresh test use a separate data path.

## Limitations
Trial only, trusted isolated LAN. HTTP device credentials are not encrypted on the wire, JSON snapshot storage not SQLite, no SignalR yet (polling), WebView2 desktop shell provided, no Windows service/installer/autostart/kiosk lock, no native camera/printer integration, real bank webhook, cloud or QR delivery. Do not run with real customer data or live payments. Initial Admin setup requires local physical control of Master. Only local users can access Admin routes. Local OS account and firewall are part of the trust boundary; device keys are stored in local JSON. No production security claim. Browser captures are mock countdowns only. If creating an order conflicts with a new theme or a previous outstanding order, the operator must reconcile manually; do not erase an authorized order. Integration tests are supplied in CI.
