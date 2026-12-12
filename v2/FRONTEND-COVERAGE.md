# Frontend business coverage — Master Plan v1.0
This is an implementation/acceptance matrix, not a claim that all features exist.
Preview 10 redesign follows the existing Luxury Light identity.

| Business requirement | UI / API status | Remaining acceptance |
|---|---|---|
| Room registry | Create, rename, archive, per-room config, connection state | Re-enable/reassign, automatic discovery, full remote control |
| Pairing | Manual IP + six-digit HTTPS code + fingerprint, localhost demo fallback | LAN discovery, identity recovery UX |
| Guest welcome / choose package | Separate welcome, package list, stable polling | Global Internet health check, preflight actual devices |
| Initial payment | QR Demo, exact cash Demo, pending/expired/cancel, countdown | payOS, voucher, promotions and real cash audit |
| Initial frame before capture | Built-in frame choice, capture gate | Admin frame library, custom PNG and compatible slot rules |
| Capture | Demo countdown/progress, existing photos, retry | Canon R50/R100 live view, device readiness |
| Design Studio | Tabs for photos/order, frames, per-photo/all filters, saved designs, retake, print | Real crop/zoom, autosave persistence, undo history, LUT, timeline |
| Multiple designs | Save, clone, delete, separate frame/filter/order, unsaved guard | Advanced history and editor |
| Retake | One free selected-photo batch, retains originals, explicit confirmation | Paid retake, per-package rules |
| Print | Per-design copy quantities, included quota validation, confirmed selection | Extra-copy surcharge/QR, physical DNP, persistent print jobs |
| Receive products | Selected-only local JPEG, explicit finish confirmation | Cloud QR, GIF/BTS, permanent storage and revocation |
| Offline | Master disconnect blocks new guest; authorized local work remains available | Internet-specific policy and durable cloud queue |
| Admin Designer | Idle screen preview and per-field inheritance | Visual editor for all guest screens; Frame Studio, Photo Lab, Audio Manager |
| Support | Room/session text chat | Telegram, consent-based remote control, timer pause |
| Reports | Existing completed/pending counts and order history | Full agreed simple finance dashboard/export |
| Backup | Manual encrypted Master database snapshot | All media, automatic schedule, selective restore, recovery GUI |
| Updates / Kiosk | Desktop preview build, manual fullscreen | Signed Update Manager, autostart, watchdog, kiosk security |

## UI acceptance
CI must run actual Chromium against published Master and Client and verify the demo path, not just API smoke. No claim of native WebView2 or physical equipment verification. The local UI draft state is kept in memory while switching tabs; it is not persisted across app restart. The frontend uses a CSS preview, with server-rendered JPEG as final output. A missing backend is not represented as an enabled fake control.

## Preview 16 Master operations audit
Existing APIs: admin auth/state/events, room registry/pairing/config, packages, demo payments/webhook, support, encrypted backup; device heartbeat/orders/events/support. Added authenticated reports and notifications APIs, detailed room stage/capture count, persistent capture/retake milestones and payment/completion timestamps, dashboard totals and notification center. Revenue is verified Demo receipts only, UTC+7, across the full ledger, not last 100 orders. No real payOS, Telegram, media gallery on Master, voucher/promotions, paid addons, real printer status, remote control, full financial reporting/export, asset editors or update manager yet. Prior frontend matrix reflects planned vs implemented, not lost working endpoints. Older completion/capture timestamps are unknown and remain blank; verified historic payment times backfill from receipts. CI pending.

## Preview 17 — Master modules, initial delivery
Voucher and promotion CRUD (create/update/disable), validity time, room/package scope, use limit and best non-stacking discount integrated into authoritative order quote and creation. Guest must confirm changed price; no live payment. Built-in frame/filter availability plus synthesized capture cues published to idle rooms and snapshotted. Room intake lock is server-enforced for new orders. Master gallery is metadata only, files remain on Client. Verified revenue CSV export. Full PNG frame editor, LUT import, voice files, cloud gallery, extra purchases, Telegram, signed update manager, hardware and remote assistance still incomplete. CI pending.

Preview 17 follow-up: completed-session JPEG sync (originals and saved designs, selected flags) to Master; room-scoped manifest and upload API, SHA-256/size checks, durable acknowledgement, independent retries, Admin-only gallery read and download. 25 MiB per file. No customer QR entitlement change. No cloud or automatic media backup yet; legacy sessions missing required metadata/files may remain unsynced.

## Preview 18 — outbound alerts and release discovery
Optional Telegram sendMessage worker with event-driven wakeup, persisted sent IDs, retry and admin settings for support, capture error, offline room and payment mismatch. Environment credentials required; not configured/tested against live Telegram. No chat content/photos/revenue digest sent. Delivery is at-least-once; uncertain remote response can duplicate a message. Update Manager queries actual public GitHub Releases on operator request and stores result; no download/install/approval/rollback until signed installer infrastructure exists. CI pending.

Preview 19: clean capture review without QR, exact configured count, stable numbered thumbnails and measured photo-flight animation; Studio/delivery QR remain. Custom catalog shot count is authoritative, no retroactive changes to paid orders. CI pending.
