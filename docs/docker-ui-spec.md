DEEPCARVE DOCKER: MERGED UI SPEC (Orders module built; other modules as placeholders)

Basis: read index.html, app.js, the app.css tokens, the sample-orders.json shape and roadmap section 6. Nothing was rendered or edited. Text widths are estimates for Geist and must be checked once in the real docker at 280px.

On the two questions in the request:
- More data: sample-orders.json already holds 64 orders across 4 organizations and all 6 statuses. That shows crowding but not volume. Section 9 adds a preview-only stress mode (3,000+ synthesized orders) so the list can be reviewed at scale; it is not built yet.
- Independence: the UI depends on no other add-on. It talks only to its own host via window.chrome.webview.

1. SHELL (top to bottom; only region 4 scrolls; body min-width 280px, no horizontal scroll)

1.1 Top bar: 36px (was 56).
- Padding 0 10px, existing gradient and 1px bottom border kept.
- Lockup unmodified, scaled: mark 20px high, wordmark 16px high, 6px gap.
- Right: connection indicator (8px dot + word, 11px), 8px gap, 28x28 overflow button.
- Indicator words: Connected (green dot), Connecting (gray), Offline (gray), Preview (gray). No ellipsis character.
- Overflow menu: 200px wide, 28px rows, 1px border, radius 8, no shadow. Items: Refresh, Dev notes. Add Settings and Sign out only when they exist.
- Dev notes opens as a full-panel view (covers regions 2-4) with a 36px header: back chevron + "Dev notes". Esc closes. Delete the floating .dev-btn and the 360px drawer.

1.2 Module tabs: 32px, role=tablist.
- Five equal-flex text tabs: Orders | Proofs | Plot | Library | Tools (56px each at 280).
- Geist 12px/500. Active: #173C79 text + 2px navy underline. Inactive: #6b7280. 1px #e5e7eb bottom border.
- No icons, no counts. Never more than five tabs; future tools go inside Tools.
- Proofs, Plot, Library, Tools each render one placeholder: 48px top offset, 16px side padding, 14px/600 title ("Proofs"), 12px #6b7280 line saying what it will do and which phase. No buttons.

1.3 Orders toolbar: 40px, padding 4px 12px.
- Search field: flex, 32px high, radius 8, 1px #e5e7eb, 14px icon, 13px text, placeholder "Order ID or family name", 24x24 clear button when non-empty.
- 6px gap, then two 32x32 outlined icon buttons (radius 8): Filter and View. Filter shows a 10px mono count badge when filters are active. Both have aria-label and title.
- At 280: search is about 180px wide.
- Remove the "Orders" h1 and subtitle; the active tab is the title.

1.4 Outlet: flex 1, the only scroller, scrollbar-width thin.

1.5 Reserved, not rendered now: 24px document strip at the very bottom (Phase 1).

Chrome before the first row: 108px. At 340x600 the list region is 492px: one 28px header + 10 rows. At 900 tall: about 17 rows. Today: about 7.

2. LIST ROW (44px, fixed)

- Flat: no card, no radius, no gap. Padding 0 12px. 1px #f3f4f6 bottom border. Two 16px lines, 2px between, vertically centred.
- Line 1 left: Order ID, Geist Mono 12px/500, #173C79, never truncated (about 87px).
- Line 1 right: 6px status dot + full status word, Geist 11px/500, word #374151, right-aligned, never truncated, no pill border ("Proof in Process" about 94px).
- Line 2 left: family last name, Geist 13px/500, #111827, single line, ellipsis, min-width 0. Full name in title. This is the only truncated field.
- Line 2 right: piece count, 11px #6b7280, fixed: "3 pcs". If item proofStatus values differ: "3 pcs · mixed".
- Not on the row: organization, received date, inscription.
- Hover: #f9fafb. Selected (last opened): #eef3fb + 3px navy inset left bar. Keyboard focus: 2px #0154A7 inset outline. Whole row is the click target. No transitions.
- Set the height through one CSS variable (--row-h: 44px) so it can be tuned after the real-monitor check.

Status dot colours (add data-status rules for all six):
- Draft #9ca3af
- Proof in Process #6d28d9 (new token --status-proofing)
- Pending #0154A7 (existing --status-sent; change from amber)
- Need to Revise #b45309 (--status-change)
- Rejected #b91c1c (--status-declined)
- Approved #15803d (--status-confirmed)

Group header: 28px, position sticky top 0, #f9fafb, 1px #e5e7eb bottom border, padding 0 12px. 12px chevron + 6px status dot + label 12px/600 #374151 + count right-aligned in Geist Mono 11px #6b7280. Whole header toggles collapse. Groups with zero orders are not rendered.

"Show more" row: 36px, centred 12px brand-blue link: "Show 50 more (212 left)".

3. GROUP, SORT, FILTER, SEARCH

3.1 Default: grouped by status in this order: Need to Revise, Rejected, Draft, Proof in Process, Pending, Approved. Approved starts collapsed. Inside a group: oldest receivedOn first.

3.2 View popover (anchored under the View button, right-aligned, 200px wide, 28px radio rows, 11px uppercase #6b7280 section labels at 24px):
- Group by: Status (default), Organization, None.
- Sort: Oldest received (default), Newest received, Family name A-Z, Order ID.
- One click applies; popover stays open until Esc or click outside.

3.3 Filter popover (anchored under the toolbar, docker width minus 16px, max-height 70% of the outlet, internal scroll, 1px border, radius 10, no shadow, 28px checkbox rows):
- Organization: checkbox + name (ellipsis) + mono count. A 28px find box appears above the list when there are more than 8 organizations.
- Status: six checkboxes with dot + word + mono count.
- Footer 32px: "Reset" brand-blue link. Filters apply live. No navy button here.
- With the sample data this is about 360px tall and does not scroll at 600.

3.4 Active-filter summary: a 24px line under the toolbar, only when a filter is non-default. 11px #6b7280, ellipsis: "Gemstone Memorials +1 · 2 statuses". Brand-blue "Clear" at the right. No chips.

3.5 Search:
- Runs in memory. Debounce 150ms. Minimum 2 characters.
- Digits/hyphens only = ID search: match with or without dashes and by trailing segment ("52", "0052", "260052"). A trailing item suffix ("0052-2") opens that order with piece 2 selected when Enter is pressed.
- Otherwise text search on family last name and inscription names.
- Rank: exact ID or sequence match, ID prefix, name prefix, name substring, inscription-name match.
- While a query is present: grouping off, one flat list, a 24px result line ("12 results · all statuses"). Matched text at weight 600, no background.
- Search ignores the status filter and collapsed groups; it respects the organization filter. If that hides matches, the last list line is a 24px link: "3 more in other organizations · Show".
- Enter opens the first result. Esc clears the query and restores the previous grouped view and scroll offset.

3.6 Persist in localStorage (one key, try/catch): last module, group by, sort, filters, collapsed groups. Not persisted: query, scroll.

4. ORDER DETAIL (push-in)

- Click or Enter on a row hides the list container (hidden attribute, DOM kept) and shows the detail in the same outlet. The toolbar and summary line are hidden too; top bar and tabs stay.
- Dismiss: back chevron, Esc, Alt+Left, or clicking the Orders tab. Back restores the list scrollTop and focuses the row that was open.
- Selecting a row toggles a class on two rows. Do not rebuild the list (today select() calls renderList()).

Layout at 280 (12px side padding, 256px content). Sub-header and action bar are fixed; the middle scrolls.

4.1 Sub-header, 36px, 1px bottom border: 28x28 back chevron; order ID in Geist Mono 13px/600 #173C79; 28x28 copy-ID button; flex spacer; 28x28 previous and next buttons that step through the current visible list order (disabled at the ends).

4.2 Notice slot (empty for now; reserved for revision requests in Phase 2).

4.3 Header block, padding 12px:
- Family name 16px/600, wraps to 2 lines, never truncated.
- Organization 12px #6b7280, one line, ellipsis.
- One 16px line: status dot + word (11px/500) and "Received 30 Nov 2026" 11px #6b7280 right-aligned.

4.4 Inscription:
- Section label row, 24px: "INSCRIPTION" 11px uppercase #6b7280 (not #9ca3af) and a brand-blue 11px "Copy" link at the right that copies all inscription text.
- One 20px row per person: name 13px left (ellipsis), dates Geist Mono 12px right. names[i] pairs with dates[i].
- "other" text on its own 13px line.
- Date format as an 11px mono caption (e.g. "MMM D, YYYY").
- More than 3 people: show 3 and a "Show all 5" link.

4.5 Pieces:
- Section label "PIECES (3)".
- Flat rows with 1px #f3f4f6 dividers, not bordered cards. Collapsed row 44px:
  - Line 1: item suffix "-1" Geist Mono 12px/600 navy; piece type 13px/500; proof status dot + word right. Worst case "Granite Vase" + "Proof in Process" is about 210px of 256px.
  - Line 2: "24 x 20 x 6 in · Lake Superior Green" 12px #6b7280, ellipsis (dimensions never truncate; granite does).
- Exactly one piece is selected (radio behaviour): #eef3fb background + 3px navy left bar. The selected row grows to 62px with a third line: finishing, 12px #6b7280, plus " · stage" only when productionStage is not Design.
- Default selection: the item named in the search query, otherwise item 1.

4.6 Action bar, 52px, sticky bottom, white, 1px #e5e7eb top border, padding 8px 12px:
- One navy button, full width, 36px high, radius 8, 13px/500: "Open item 1 in CorelDRAW" (label follows the selected piece).
- While running: label "Opening", disabled.
- On error or not-yet-available: an 11px line directly under the button with the reason (today: "Opening orders arrives in Phase 1."). The bar grows to fit; no toast.
- No secondary actions yet.

4.7 Data: render header and pieces immediately from the in-memory order, then call getOrder and patch if it differs. If getOrder fails and nothing is in memory, show "Could not load pieces." + "Retry" link.

Fit check: a 3-piece order needs about 36 + 96 + 110 + 24 + 150 + 52 = 468px, inside the 532px below the tabs at 600 tall, so the common case does not scroll.

5. SCALING (what to build now)

- Keep one in-memory array of orders, loaded once with searchOrders({q:""}) as today. No host contract change in this pass.
- One function, queryOrders(state) -> {groups, flatRows, counts}, does all filter, sort, group and search. Rendering never touches the raw array. This is the seam where server paging replaces local work later.
- Chunked rendering: each expanded group renders its first 50 rows, then a "Show 50 more" row. Flat lists (search, Group by None) render 100, then "Show 100 more". Collapsed groups render no rows.
- Group header counts always come from the full filtered set, not from rendered rows.
- Build rows with createElement/textContent in a DocumentFragment; one click listener on the list container (event delegation), not one per row.
- Drop stale responses: every request carries a sequence number; ignore any reply older than the latest.
- Refresh: on the overflow "Refresh" item and when the docker regains focus after more than 5 minutes. Patch rows in place; never reset scroll or selection.
- Working ceiling for this approach: about 2,000-5,000 orders in memory. Beyond that the host must page.

6. STATES (all inside the outlet; top bar and tabs never move)

- Loading, first paint: 8 skeleton rows at 44px, two #f3f4f6 bars each (88px and 140px wide, 10px high, radius 4). No spinner. Indicator reads "Connecting".
- No orders at all: 48px below the toolbar, 16px side padding: 14px/600 "No open orders" + 12px #6b7280 "Orders for your organizations appear here."
- No matches: "No orders match 'smi'." + brand-blue links "Clear search" and, when filters are active, "Clear filters".
- Load failed: a 44px row where the list would be: "Could not load orders." + "Retry" link; host error text in the title.
- Offline: indicator "Offline". A 28px banner under the toolbar, #f9fafb, 1px bottom border, 12px text: "Offline. Showing orders as of 10:42." + "Retry". The loaded list stays browsable and searchable. The navy button is disabled with an 11px reason under it.
- Preview (no host bridge): indicator "Preview", sample data, as today.
- Signed out (when auth lands): outlet shows one message and the single navy "Sign in to DeepCarve"; tabs visible but disabled (#9ca3af).

7. KEYBOARD

- Tab order: overflow button, tab strip (one stop; Left/Right move, Enter/Space select), search, Filter, View, list (one stop, roving tabindex), action bar.
- "/" (when focus is not in a text field) or Ctrl+K: focus search.
- In search: Down moves to the first row; Enter opens the first result; Esc clears, second Esc blurs.
- List: Up/Down, Home/End, PageUp/PageDown (10 rows). Enter opens. On a group header: Left collapses, Right expands, Enter toggles.
- Detail: Up/Down change the selected piece; Enter activates the navy button when it has focus; Esc or Alt+Left goes back; Alt+Up/Alt+Down previous/next order.
- Ctrl+C on a focused row copies the order ID; in detail it copies ID-n for the selected piece.
- Popovers: Esc closes and returns focus to the button. Esc priority: popover, then search query, then detail.
- Focus ring: 2px #0154A7, inset 2px, :focus-visible only.
- Do not bind Ctrl+F, F5, Alt+number or Ctrl+number until they are tested inside CorelDRAW.

8. FILES (no build step)

- index.html: top bar, tablist, five module containers, Dev notes view. Remove page-head, .list-detail side layout, .dev-btn, .dev-drawer.
- app.css: tokens (add --status-proofing, --row-h, --topbar-h 36px), shell, row, group header, popover, detail, states.
- app.js: bridge (unchanged), state + queryOrders, list render, detail render, popovers, keyboard. Split into one script per module only when the second module is built.
- Fonts: replace the Google Fonts link with local Geist and Geist Mono woff2 files under ui/fonts and @font-face rules (done; see docs/Fonts.md). Offline or firewalled shops otherwise fall back to Segoe UI, which is wider and breaks the 280px width budget.

9. TEST DATA

- Add a preview-only stress mode: opening the page with ?stress=3000 clones the sample orders to that count with synthesized IDs, 8+ organization prefixes, a few 30+ character family names and one 20-person inscription. Preview only; never active when the host bridge exists.
- Acceptance checks, each at 280x600 and 340x900 with 64 and with 3,000 orders:
  - First order row starts at y = 136 (108 chrome + 28 header).
  - "0002-26-0052" and "Proof in Process" both show in full on line 1.
  - "Schwarzenegger-Whitfield" shows untruncated on line 2 at 280.
  - Opening an order replaces the list; Back returns to the same scroll offset and row.
  - No horizontal scrollbar at any width from 280 to 420.
  - Typing in search stays responsive at 3,000 orders.

10. DEFER

- Windowed (virtual) list and server-side paging, facet counts, delta refresh.
- Work/triage tab, "assigned to me", active-document strip and context-follow (need Phase 1 metadata and host events).
- Side-by-side list + detail for wide dockers.
- Tab count badges, revision banner, proofs history, submit-proof flow.
- Received-date range, piece-type and granite filters; saved views; bulk actions.
- Density toggle, toasts, undo, hash routes and deep links, offline cache in localStorage.
- Thumbnails, pricing, PDM links, lock markers.