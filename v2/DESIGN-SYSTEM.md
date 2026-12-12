# Luxury Light design system — Preview 11

- `wwwroot/theme.css`: entry point, import order only.
- `styles/tokens.css`: color, type, spacing, radius, control heights, motion.
- `styles/base.css`: reset, semantic controls, grid/row, card, dialog, table, focus, reduced motion.
- `styles/admin.css`: Master workspace, sidebar, room cards, package editor, order/support/backup views.
- `styles/guest.css`: kiosk layout, pairing, welcome, payment, capture, feedback.
- `styles/studio.css`: frame thumbnails, live draft, tool tabs, photo pool, filters, saved designs, checkout, delivery.

Gold #B79550 is decorative/brand; use darker accent #8A672C and gold-ink #79591F for text/controls on white. Main text #171717; ivory #F5F2EB; white #FFFFFF. Touch target minimum 48px for Guest workflow controls, 40px for general Admin controls (compact Admin actions may be 36px). No external web fonts; prefer installed Be Vietnam Pro, Inter, then Segoe UI. Do not add random overrides to theme.css. Scope selectors to the role/feature, use tokens, preserve DOM IDs and script contracts, do not globally hide overflow to mask layout bugs. Use a visible focus outline and respect reduced-motion preference.

CI publishes screenshots from demo data and checks multiple viewports, token presence, touch target heights, design paper aspect ratio, and the previous real Chromium guest/admin journey. Screenshots are not proof of physical touch-screen testing. Keep payment, camera and print labels explicitly Demo until real adapters are validated.

## Preview 12 reuse contract
Shared `.surface`, `.autoGrid`, `.stack`, `.row`, `.compact`, `.pill`, `.notice`, `.formNarrow` and `.eyebrow` primitives. Use role-level control tokens for all controls including Guest dialogs. No static JS inline CSS; only actual configured background image/color. Run css_smoke.py with tinycss2 and cssselect2, and full Chromium ui_smoke.py. Preserve all UI IDs and business logic.

## Shared motion (Preview 14)
Use enterView (240ms) for page/stage enter and 180ms control color/transform transitions. Press scale .975. Keep state changes separate from polling; never apply animation to every heartbeat. Use shared surface/grid/stack/row/pill for all new layouts. QR badges attach to photo preview containers only; original JPEG remains untouched.
