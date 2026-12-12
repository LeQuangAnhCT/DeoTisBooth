# Master Plan v1.0 — Implementation checkpoints

## G0 baseline review
Baseline: 4c47b3f4d7557cdf07bb3889b3120ab89107a7d7 (Preview 3). Windows and LAN CI runs 48621978235 and 48621978108 succeeded. The root Python prototype remains untouched. Current v2 has local ASP.NET Core/WebView2, PBKDF2 local admin, room-key HTTP polling, atomic JSON snapshots, demo signed webhook and sample JPEG render. It does not have production payment, camera, printer, SQLite, SignalR, short-code pairing, real kiosk/watchdog or cloud.
 
## G1a — dynamic room registry
This commit adds authorized create/rename/archive, variable room IDs, global theme for new rooms, dynamic Admin/Client UI and regression coverage. Existing JSON files and orders are retained. Existing installs have no reliable global theme history: new rooms use default until next publish-all; existing room themes stay intact. Archiving is not deletion. Room ID length bounds are validation, not a room count limit. A disabled room cannot authorize new orders. No new production readiness claim.

## Remaining G1 gates
SQLite migration and process-safe storage; secure one-use pairing, TLS and identity pinning, discovery and credential revocation; prevent duplicate room ownership; SignalR; per-field config inheritance; recovery and kiosk/autostart/watchdog tests. Do not proceed to live payment or physical-device release until these gates pass. G2–G6 remain planned.

## Baseline and new tests
Existing Windows CI publishes both server/desktop packages and runs smoke.py. G1a adds unauthorized creation, duplicate ID, third client, per-room publishing, active-session archive guard and historical order preservation. New CI result is pending until the workflow completes. No local Windows hardware verification.

## G1b — SQLite storage and recovery (Preview 5)
Adds Microsoft.Data.Sqlite WAL with synchronous FULL, transactional snapshot writes, legacy JSON import without overwriting the old file, data-folder process lease, schema check, and retry of in-flight order creation using its durable UUID. Regression checks include legacy import and restart of both Master and Client after a verified demo payment. This is a transitional snapshot schema, NOT the final normalized domain/ledger schema. A JSON-only downgrade is unsafe after any SQLite writes. The long-key HTTP LAN transport remains demo-only. CI not yet confirmed. G1 security/discovery, SignalR, per-field overrides, kiosk and normalized data still outstanding; G2–G6 not accepted.

## G1c — secure pairing (Preview 6)
Windows Master starts HTTPS device endpoint; local HTTP UI remains. Remote plaintext LAN disabled by default, explicit demo compatibility flag only. Persistent DPAPI-protected certificate, out-of-band SHA-256 pin, expiring one-use six-digit pairing code with rate limits, credential rotation, secure-only room flag and idle migration UI. New smoke checks cover incorrect fingerprint, reuse, old key rejection and online room guard. Still outstanding: automatic LAN discovery, device identity ownership beyond bearer credential, secure storage for room tokens, SignalR, per-field inheritance, relational ledger, kiosk/watchdog and physical LAN validation. Do not enable live payment. CI must pass before advancing.

## G1d / G2a — configuration inheritance and package/cash foundation (Preview 7)
Adds global theme plus nullable per-field overrides, migration by diff preserving existing values, reset UI and server validation; adds configurable package catalog and Admin-only simulated cash verification with exact amount and idempotent authorization. Existing demo package fallback retained until first catalog publish. Package IDs, name, price and 1–4 shots only; not full entitlement/price/print rules. G2 voucher/promotion/real payOS/entitlement ledger and all G3–G6 acceptance gates remain open. CI pending.

## G3a / G4a — Demo studio and local print checkout (Preview 8)
Adds post-payment initial frame gate, demo capture 1–8, package slots/copies/design limits, immutable JPEG design revisions, per-photo filters, clone/edit/delete, one free selected-photo retake retaining originals, selection of multiple designs within included print entitlement, and selected-only local JPEG delivery. Archive metadata remains on Client. Built-in frames and filters only. Print checkout is explicitly simulation; no hardware, extra-copy payment, QR cloud or durable master photo sync. G3/G4 are partial and CI must pass. Timer, crop/zoom, production SDKs, full frame/asset editor, GIF/BTS, paid addons and actual delivery grant all remain open.

## G5a / G6a — Support chat and encrypted database backup (Preview 9)
Adds room/session-scoped Master/Guest chat with bounded messages and idempotent IDs, local guest context reset and Admin support counter. Adds manual portable encrypted SQLite online snapshot of Master database and offline fresh-folder restore CLI, with integrity and schema checks. This is not full image backup, automatic schedule, partial restore, portable device identity, Telegram, remote control, update manager or production installer. G5/G6 remain partial; CI pending. All stages now have demo work but acceptance gates remain open.

## UI stabilization — Preview 10
Real Guest journey and six-tab Design Studio, draft and checkout guards, maintenance on Master loss, Admin polling/modal corrections, responsive Luxury Light UI. Added FRONTEND-COVERAGE.md and browser regression in CI. Backend gaps remain; no live commercial claim. Browser CI result pending.

### Preview 10 pairing UI hotfix
CI 48640518393 compiled both backends and passed API smoke, but Chromium failed before pairing submission: Demo credential was truncated to six characters and fingerprint stayed visible. Keep 64-character capacity, explicitly validate mode-specific format on submit, synchronize mode on input/change/render, and assert visible mode state and successful pair POST in UI regression. New CI pending.

## UI design-system refactor — Preview 11
Replaced layered legacy CSS with a single entry point and five owned modules: tokens, shared primitives, Admin, Guest, Studio. Standardized Luxury Light palette, contrast, spacing, control sizes, focus states, reduced-motion support, responsive layouts and preview ratio. Local font stack only; no bundled font files. Existing HTML IDs, JS event contracts, server logic and data schema remain unchanged (version labels only). Chromium regression now checks horizontal overflow, shared token load, touch targets and design aspect ratio; uploads screenshots of sample screens. CI pending; no physical kiosk test.

## Preview 12 — full CSS reuse and coverage
Reviewed both HTML entry points, nine Admin tabs and six Studio tools. Consolidated surface, layout, status, notice and control primitives. Guest dialog inherits 48px control target. Added CSS parser/selector/token/import validation and expanded browser journey to every existing Admin tab and major Guest state including all Studio tabs, support chat, modal and disconnected maintenance. No schema or business logic changes. CI pending; no physical screen validation.

## Preview 13 — UI navigation and shared motion
Admin nav regrouped, consistent page introductions, line icons, current-page state, stable toast notification, two-pane support, device cards and empty states. Guest and Admin use shared 240ms enter animation and 180ms button transitions; no animation restart on polling, reduced-motion respected. Chromium tests verify page/current nav and animation. No business logic changes. CI and visual acceptance pending.

## Preview 14 — capture phases and LAN photo QR
Prepare 5s per batch, countdown 5s per photo, show captured photo and next-shot message 5s including after final. Each duration and immediate QR configurable globally/per room, 1–30s. Existing default 3s migrates to 5s; other values retained and existing orders do not gain original-photo access. Active phase persisted; restart begins safe prep. QR overlay in lower right of captured preview, Studio preview and delivery. Immediate QR grants captured originals only when setting enabled; final QR grants selected designs, not unselected. Token archived on Client for later access. LAN HTTP demo only: same private network, firewall reachability, no public Internet, no embedded print QR, no stable cloud URL. Other Client APIs remain localhost-only. DEOTIS_SHARE_HOST optional IPv4 override. CI pending.

### Preview 14 visual review follow-up
Reviewed Preview 12 Chromium screenshot contact sheet. Prioritized room status above setup, compacted package grid, added representative Guest Designer preview, better empty states and chat roles, reduced persistent notice clutter. Fixed duplicate `.admin .tab > h1` rule detected by static CI. Actual updated screenshots require review after CI. QR corner and mobile gallery checks added.

Follow-up: fixed Playwright gallery context page creation, added non-loopback-Host route isolation check, stage-specific Guest headings and compact Studio title. CI pending.

## Preview 15 — realtime SSE
Implemented authenticated post-commit invalidation streams for Admin and device, local Client event stream, room-scoped device projection, event-triggered order/config reconciliation, connection recovery and phone gallery live update. Browser uses shared EventSource with 5s disconnected fallback, no fixed state polling when connected. Device heartbeat remains for liveness, capture timer independent. SQLite skips unchanged state writes. SSE chosen over SignalR for dependency-free offline WebView2. CI pending; actual camera/printer, payOS live, cloud and physical LAN testing still outstanding.

Preview 15 follow-up: Admin reloads changed server configuration only when its corresponding form is clean; unsaved theme/catalog edits are preserved. Added authenticated SSE and unauthorized LAN stream checks, plus independent Admin browser draft protection regression. CI pending.

## Preview 16 — Master operations realtime
Room stage and progress over existing event-triggered heartbeat; capture/retake completion queued durably on Client and idempotently recorded by Master. Verified receipt totals, per-room daily revenue (Asia/Ho_Chi_Minh), order timestamps and authenticated reports/notifications endpoints. Notification center and separate realtime toast; read marker local to browser; history persisted in order/support data. Older missing capture/completion timestamps remain unknown. No actual money, Telegram or physical printer notification. Existing API response fields retained. Integration/browser test additions; CI pending.

Preview 16 follow-up: capture event is queued immediately after the last photo is saved, before the final review countdown. Added cross-room report rejection and duplicate report tests. Consolidated metrics overflow CSS into its existing selector. CI pending.

## Preview 17 — discount engine and Master modules
Added authenticated voucher/promotion, studio settings, gallery metadata, revenue CSV, intake lock routes, and device/client quote. Room-scoped use limits and best discount, quote confirmation, order snapshot. Frame/filter availability enforced by server renderer contract. Optional synthesized capture cues, no music. Master views use existing CSS and SSE state. Existing active order unaffected; no external production adapters or file upload to Master. CI pending.

Preview 17 follow-up: Master Gallery now receives actual JPEG files, not only metadata. Transfer after completed order, private room credentials, per-file hash, atomic writes, independent retry loop, per-session upload progress via SSE. Added integration checks for gallery privacy, best-discount non-stacking, one-use reservation release, intake lock and library sync. CI pending.

## Preview 18 — optional Telegram integration and release discovery
Adds authenticated status/settings/test endpoints, outbound alert worker (disabled by default), and manual live GitHub release discovery. Existing SSE carries status. No credentials shipped, no live Telegram test; no automatic executable download or install. Remaining frame editor/LUT/voice/audio asset editor, full remote control, media backup, signed update orchestration and real payment/hardware adapters not complete. CI pending.

## Preview 19 — capture presentation
Removed QR overlay during captured-photo review, preserved Studio/delivery QR and gallery entitlement. Both default packages follow configured shot count (default 3); new package editor defaults to 3; saved custom catalog and authorized snapshots retained. Numbered stable thumbnail slots, no double countdown over review, actual saved JPEG animates to corresponding thumbnail in final ~720ms of review, reduced-motion fallback, no capture API triggered by animation. Chromium exercises three-shot count, first/final flight, no capture QR, phone gallery and final QR. CI pending.

## Preview 20 — Larger capture, voucher quote and shutter motion
Larger responsive capture viewport, wider package cards, centered voucher/price summary and quote feedback as code or package changes. Master revalidates price at order creation. Server distinguishes invalid, disabled, early, expired, wrong-scope and exhausted vouchers. Stale responses ignored. Capture effect uses one 150ms flash, 200ms pop, 500ms hold and ~650ms thumbnail flight after saved JPEG is loaded; server timing unchanged. Reduced-motion and short-phase fallback, no capture calls or QR overlay from animation. Browser and API regression additions; CI pending.

Preview 20 follow-up: shutter flash leads the photo pop by 150ms, then holds for 500ms; reduced-motion users see the static photo without a flash. Corrected Premium quote fixture to 30,000 VND and its 25% discount to 22,500 VND. CI pending.
