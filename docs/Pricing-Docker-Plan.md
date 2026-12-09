# Pricing docker plan (2026-12-09)

This is a plan for your approval. Nothing is built yet. No code was changed and no DeepCarve call was made to write it.
Revised the same day after a review against the code (section C lists what changed).

Your request: "We need a way to map the finishing in the design tool to the finishing in DeepCarve ... a new pricing
docker ... a weekly sync of the pricing and download a local copy of all of the pricing so we can send a complete
package to DeepCarve ... In the docker we only need to map colors and finishes and services; all of the formulas and
other fields we will need to store locally but do not need to configure."

Why: tonight's quote Q-2189-26-0003 went out with **0 finishing**. Four things had no DeepCarve match:

- Tablet: "French Curve (3/4 Serp) shape has no DeepCarve top group"
- Tablet: "A tapered, convex or concave end has no DeepCarve finishing"
- Base: "Straight Side has no DeepCarve rate for this item type"
- Sub-base: "2\" Margins has no DeepCarve rate for this item type"

Today the matches on our side are written into the program. Nobody in the shop can fix one without a new build. The
Pricing docker turns them into a table you can change. (The Base and sub-base misses are different: see A4.)

---

# Part A: in plain words

## A1. What the Pricing docker shows

A new docker, **Window > Dockers > DeepCarve Pricing** (also on the DeepCarve menu). It has **three tabs and nothing
else to set up**:

| Tab | Left side (our design tools) | Right side (DeepCarve) |
|---|---|---|
| **Colours** | every granite in the Shape Builder (the 58 Gemstone colours, colours your shop renamed, shop library granites) | a DeepCarve granite, and which supplier if there is more than one |
| **Finishes** | every face, edge, top shape, side, end and addition, **for each item type** (Tablet, Base, Bevel, Flush, Slant, Bench Top, and later others), plus each finish (Polished, Steeled, Sawn, Rock Pitch, your shop's own finishes) | a DeepCarve finishing group (Face, Serp Top, Straight Side, 2" Margins ...) and a DeepCarve finish (Polish, Rock Pitch, Sawn, Steeled) |
| **Services** | Starburst, sandblast, laser etching, each paint colour, gold/silver leaf, anything else that is a service | a DeepCarve service |

The item types themselves (our Tablet -> DeepCarve Tablet and so on) are **not** a tab: you asked for colours,
finishes and services only. They stay the built-in table they are today (shown read-only as headings in the Finishes
tab so you can see which DeepCarve type a row belongs to). Making them editable would be your decision (question 8).

How each tab works:

- **Unmatched first.** Rows with no match are at the top in red. Below them are rows using a built-in guess
  (yellow: "suggested"), then rows you have confirmed (green).
- **Suggestions.** For an unmatched row the docker offers the closest DeepCarve names (for example "French Curve"
  suggests "Serp Top" and "Half Serp Top"). You pick one, or "Not sent: add it on the quote in DeepCarve".
- **DeepCarve's list only.** The right-hand side is a drop-down of what DeepCarve actually has for that item type.
  You cannot type a name DeepCarve does not have, so a match can never be misspelled.
- **A warning when DeepCarve has the group but no rate for this item type** (tonight's Base "Straight Side" and
  sub-base "2\" Margins"). The docker says plainly "DeepCarve has no Base rate for Straight Side": that is missing in
  DeepCarve's own price list and no match on our side can fix it (see A4). It also lists any groups that do have a
  Base rate, in case one of them is the right one.
- **Status line at the top:** "Prices from DeepCarve, synced Tue 9 Dec 21:40, next sync Tue 16 Dec. 3 unmatched."
  Plus a **Sync now** button.

What the docker does **not** show: prices, formulas, brackets, minimum charges, markups, freight. These are kept on
this PC (A2) but are not something you set. DeepCarve stays the place where prices are changed, and DeepCarve's price
on the quote is always the final price.

The matches are shop-wide: they are saved in your shop folder with the other shop settings, so every PC in the shop
uses the same table.

## A2. Weekly sync: a local copy of DeepCarve's pricing

- **Once a week, by itself.** After you sign in, and on the hourly connection check, if the last sync is 7 days old
  or more, the add-on reads DeepCarve's price lists in the background. **Sync now** does it at once.
- **From production.** The add-on talks to one DeepCarve only, production (`api.deepcarve.online`); it has no beta
  setting. Reading production is allowed; the sync never writes.
- **Read only.** The sync only reads. It never writes, changes or saves anything in DeepCarve. No quote is made.
- **What is saved:** item types with their price and weight formulas, the Price Matrix (every colour, size and
  supplier price), the granites, every finishing group with its finishes, rates, minimums and allowed sides, every
  service, the markup chain and freight, and the adjustment types. Each with the time it was read.
- **Where:** on this PC, under the add-on's own folder (`%LOCALAPPDATA%\DeepCarveForCorel\pricing\`). You do not
  edit these files; the add-on treats them as read only.
- **Last good copy is kept.** If you are offline or the sync fails part way, nothing is replaced: the add-on keeps
  using the last complete copy and the status line says "Last sync failed (no connection), using copy from 2 Dec".
  The previous copy is also kept for one more week so a bad sync can be undone.
- **Signed out:** the docker still shows the matches and the last copy, but marks it "not signed in". Quotes still
  need you signed in.
- **Used for matching and showing only.** Quotes keep reading DeepCarve's lists fresh after every sign-in, exactly as
  today (your rule of 7 Dec). The weekly copy never stands in for that, and DeepCarve re-prices every quote when it is
  sent, so an old copy cannot change a price.

## A3. The complete package sent to DeepCarve

When you press **Request Quote**, the add-on builds one package for the whole job. For each piece:

- item type, sizes (length, width, height, and the slant size where it applies)
- granite: our name **and** the matched DeepCarve granite and supplier
- every **non-standard** finish (your rule from 2026-12-08: "send everything that is not standard"): our name for
  the face/edge/addition and finish, **and** the matched DeepCarve group and finish, which sides, and the quantity
  (square feet, linear feet or each)
- services (Starburst, sandblast, etching ...), with our name and the DeepCarve service
- the **paint packet**: one field per paint colour with the total square inches it covers on that piece (your
  answer of 2026-12-08); leaf the same way once leaf is decided
- anything with no match is still listed, marked "not matched", so DeepCarve sees it instead of it disappearing

DeepCarve processes the package and quotes back. **DeepCarve's price is always the final price.** (If by "complete
package" you meant lines the add-on prices itself with the stored formulas, see question 5.)

Honest note: DeepCarve has **no address today that accepts a whole package** like this. Until it does, the add-on
sends the matched parts the way it does now (the quote lines with their finishing and services) and writes the rest
(our names, quantities, unmatched items, paint packet) as a note on the quote. DeepCarve already has a quote-notes
address for this. Writing a note is a write to DeepCarve, so it will not be tried on a real quote until you say yes
(question 9). See also question 1.

## A4. How it fixes tonight's misses

Two kinds of miss happened tonight, and they need different fixes:

- **Tablet (French Curve top; tapered, convex or concave ends):** our side had no match. The docker fixes these: you
  pick the DeepCarve group once and every later quote uses it.
- **Base "Straight Side" and sub-base "2\" Margins":** the match was found, but **DeepCarve's own price list has no
  Base rate** for those groups. No match on our side can fix that. DeepCarve has to add the Base rate (or tell us the
  Base group to use instead). The docker shows "DeepCarve has no Base rate" so you see it at once. Question 4.

The rows in the Finishes tab:

| Row (item type, our side) | Today | Fix |
|---|---|---|
| Tablet, top shape **French Curve (3/4 Serp)** | no group | you pick: DeepCarve **Serp Top** or **Half Serp Top** |
| Tablet, top shape **Gothic** | no group | your choice from the Tablet top groups, or "Not sent" |
| Tablet, end **Tapered in / Tapered out** | refused | your choice from the Tablet groups (for example **Straight Side** if DeepCarve prices it the same), or "Not sent" |
| Tablet, end **Convex / Concave** | refused | same as above |
| Base, **sides** | "Straight Side": **DeepCarve has no Base rate** | DeepCarve adds the Base rate; or another Base group if DeepCarve names one; or "Not sent" |
| Base used as sub-base, **2" margins** | "2\" Margins": **DeepCarve has no Base rate** | same as above |

## A5. Questions for you (only the real ones)

1. **Package address.** Will DeepCarve add an address that takes the whole package (with our names and the paint
   packet) and quotes back? Until then: quote lines plus a quote note, as in A3. Who at DeepCarve should we ask?
2. **French Curve and Gothic tops:** which DeepCarve top group should they be priced as?
3. **Tapered, convex and concave ends:** priced as Straight Side, as something else, or added by hand in DeepCarve?
4. **Base sides and sub-base margins:** will DeepCarve add Base rates for "Straight Side" and "2\" Margins", or is
   there a Base group with another name we should use?
5. **Package or prices?** By "complete package" do you mean (a) everything DeepCarve needs **to price** the job
   itself, or (b) lines the add-on has **already priced** with the stored formulas, for DeepCarve to check? This plan
   does (a). Either way DeepCarve's price is the final price.
6. **Pricing calculations document.** The add-on already uses `Calculation_Formulas.pdf` (found in your Downloads,
   used on 7 Dec for the stone formulas). If you have a newer version, or one that covers **finishing and service**
   sums (minimums, sides, per-sq-ft rounding), please send it. Nothing else is needed for this plan.
7. **Who may change the matches:** anyone in the shop, or only on the owner's PC / with the shop-settings lock?
8. **Item types:** keep the item-type table built in (as now, not editable), or add it to the docker as a fourth
   thing to map? The plan keeps it built in unless you say otherwise.
9. **Notes on a real quote:** may the add-on test writing the package note on one real DeepCarve quote (production
   is the only DeepCarve it can reach)? Until you say yes, notes are tested only with recorded answers.

---

# Part B: developer detail

Root: `C:\Users\Ethan\Desktop\DC Desktop\DeepCarveForCorel`. All line numbers are as read on 2026-12-09 and may move
(another job is editing `src` and `ui`).

## B1. What is hard-coded today (the tables the docker replaces)

| Mapping | Where | Notes |
|---|---|---|
| Granite -> stone | `SbSiteBook.Stone` (SbSiteBook.cs:210-245) via `p.granite.name` (SbSiteBook.cs:402; page sends `granite:{id,name,key}` at sb-app.js:3211) | exact name via `SameName` (SbSiteBook.cs:41-42); shop renames and `lib-*` granites break it; supplier = Price Matrix preferred, else `isOwn`, else first |
| Item type | `DC_ITEM` (sb-corel.js:25) and `CertainItemTypes` (SbPricing.cs:157-165) | two copies of one map; others refused (SbQuote.cs:544-548). **Not one of the docker's editable tables** (owner asked for colours, finishes, services only); stays built in |
| Finish -> finishType | `SbSiteBook.FinishType` (SbSiteBook.cs:261-272), `SbFinishing.FinishName` (SbFinishing.cs:41-47) | polished->Polish etc.; shop finish by display name |
| Top shape -> group | `SbFinishing.TopGroups` (SbFinishing.cs:52-70) | french/gothic -> empty (:64-65), fails at :143 |
| Face/end/side -> group | `SbFinishing.MapFace` (SbFinishing.cs:130-180) | tapered/convex/concave refused (:147-148); Bench Top falls to default (:179) |
| Edge -> group | `SbFinishing.MapEdge` (SbFinishing.cs:183-221) | `TwoInch` (:86-92) -> `2" Margins` (:196) |
| Addition -> group | `SbFinishing.MapAddition` (SbFinishing.cs:224-242) | most `DEF_ADDS` refused |
| Rate lookup | `SbFinishing.Build` (SbFinishing.cs:270-318) | group -> finishType -> rate for itemType.id (:290-291 "no rate for this item type") -> allowedSides -> cell. The :290-291 refusal means DeepCarve's own `rates[]` has no entry for that item type: **not a mapping problem** (tonight's Base and sub-base) |
| Services | `SbServices.Table` (SbServices.cs:33-37), `SbArt.Config` (SbArt.cs:70-90, defaults :73-77; $0 groups :478-495) | Starburst by exact name; art names from Settings |

## B2. New files (proposed)

- `src\DeepCarveForCorel\Pricing\PricingDocker.cs`: `public sealed class PricingDocker : UserControl`, own
  `DockerGuid`; copy `Proof3D\Proof3DDocker.cs` (two constructors, `DockerUI.UseAddonFolder()`, `ToolKit.Use(app)`,
  `Workspace.DeepCarveMenu.Register(app)`; `WebHost.EnsureLoader/UserData/CreateAsync`; `deepcarve.local` -> `ui`;
  navigation lock to `https://deepcarve.local/`; `WebMessageReceived` from own URL only; `Post(object)`).
  Attach a session browser only when `!session.HasBrowser`, detach on unload (as `ShapeBuilderDocker.cs:262-290`).
- `src\DeepCarveForCorel\Pricing\PricingHost.cs`: static `CallAsync(action, args)`; actions `hello`, `status`,
  `syncNow`, `list` (tab), `suggest`, `setMatch`, `clearMatch`, `exportPackage` (test/preview only).
  Every action but `hello` passes `SubscriptionLock.Open(out why)`; `ToolStop` -> plain message.
- `src\DeepCarveForCorel\Pricing\PricingSync.cs`: the weekly download (B3).
- `src\DeepCarveForCorel\Pricing\PricingCopy.cs`: loads the newest complete local copy, read-only model
  (item types, matrix, stones, finish groups, services, config, adjustment types); `ById`/`ByName` lookups.
- `src\DeepCarveForCorel\Pricing\PricingMap.cs`: the shop's mapping table, load/save, `Resolve(...)` (B4).
- `src\DeepCarveForCorel\Pricing\PricingMapDefaults.cs`: today's built-in rules from B1 moved here as the
  **default suggestions** (so nothing gets worse on day one).
- `src\DeepCarveForCorel\Pricing\PricingSelfTest.cs`, `PricingMapSelfTest.cs`.
- `ui\pricing.html`, `ui\pricing\pr-app.js`, `pr-tabs.js`, `pr-suggest.js` (name similarity), using
  `ui\common\call-bridge.js`. Shipped by the csproj wildcard (`DeepCarveForCorel.csproj:59`), no csproj edit.

Registration (all required): `Addon\AppUI.xslt` (wpfhost itemData, Window > Dockers checkButton, `dockerData`,
DeepCarve menu entry), `Addon\UserUI.xslt:25-50`, `Workspace\DeepCarveMenu.cs` (`Pricing()` and a `case "pricing"` in
the switch at :135 onward, beside `shapebuilder` / `proof3d`), `tools\make-workspace.ps1` (the entry near :197 **and**
the new GUID in the `$dockerItems` list at :218-219), `tools\check-build.ps1` (add the `DockerGuid` to the GUID list
at :136-139).

## B3. Weekly sync

**Host.** `DeepCarveSession.ApiBase` is a constant, `https://api.deepcarve.online/v1` (DeepCarveSession.cs:90), so the
sync always reads **production**. There is no beta switch and adding one is out of scope. Production reads are
allowed; every test that would write uses recorded fixtures.

**Not through `SbPricing.GetAsync`.** That path knows only the four list addresses, keeps every answer in its memory
cache, and marks a 404 "not asked again for 10 minutes" (SbPricing.cs:35, :188-198). The sync calls
`session.SendApiAsync(() => new HttpRequestMessage(HttpMethod.Get, url))` directly (as `SessionBridgeClient.cs:100`
does) from a **fixed list of GET addresses** that includes config and adjustment-types. It catches
`NotSignedInException` (a second 401 signs out, DeepCarveSession.cs:631-640) and stops, keeping the old copy.

**Endpoints (GET only, bearer session).** Rows 1-5 are already called by the add-on. Rows 6-7 appear only in the docs
(QuoteIntegration:60, :65); no code calls them yet, so their shape is checked on the first real read, and a 404 there
leaves those two files out (copy still complete, manifest notes the gap).

| # | Endpoint | Stored as |
|---|---|---|
| 1 | `/api/item-types` | `item-types.json`: all fields incl. `item_price_formula[]`, `weight_formula[]`, `finishing_pricing_pattern`, `finishing_sides`, `input_fields[]` |
| 2 | `/api/pricing/price-matrix?limit=100&page=N` (all pages while `hasMore`, cap 20; never `limit=500`, it answers 422) | `price-matrix.json`: `itemTypes`, `columns`, joined `entries`, pagination of last page |
| 3 | `/api/pricing/stones/for-line-item` | `stones.json` |
| 4 | `/api/pricing/finish-rates/for-line-item?stoneId=&itemTypeId=` | `finish-rates.json` keyed as below |
| 5 | `/api/pricing/services/for-line-item?stoneId=&itemTypeId=` | `services.json` keyed the same |
| 6 | `/api/pricing/config` | `config.json` (markup chain, freight, itemTypes) |
| 7 | `/api/pricing/adjustment-types?limit=200` | `adjustment-types.json` |

**Cost control for 4 and 5** (about 65 colours x 6 types = ~390 pairs each): for each item type read **one stone per
`supplierId`** (two stones could share a supplier and hide supplier-specific rates). If all answers agree (group,
finish and service ids, `rates[].cells`, `rates[].itemType.allowedSides`, `minimumCharge`, prices), store one answer
per supplier and item type (`"sup<supplierId>:<itemTypeId>"`) and mark `variesByStone:false`; otherwise read every
stone for that item type (`"<stoneId>:<itemTypeId>"`). One call at a time with a short pause; stop and keep the old
copy on any 401/429/5xx. Re-check the "varies" test every sync.

**Storage:** `%LOCALAPPDATA%\DeepCarveForCorel\pricing\<yyyyMMdd-HHmmss>\*.json` plus `manifest.json`
`{ apiBase, startedUtc, finishedUtc, complete:true, files:{name:{readUtc, sha256, count}}, gaps:[], addonVersion }`.
Written to a `.partial` folder, renamed on success (atomic). `current.json` points to the newest complete folder;
keep the newest two, delete older. Files are opened read-only by the add-on; the docker never edits them. A copy whose
`apiBase` differs from the running `ApiBase` is ignored (guards a future host change; no host folders needed now).

**When:** after sign-in (`ShapeBuilderDocker.SignInMaybeChanged` path / `ConnectionManager.ConnectionChanged`) and on
the hourly heartbeat (`ConnectionManager.cs:64-85`), if `lastGoodSyncUtc` (in `manifest.json`) is >= 7 days. No new
timer. `Sync now` forces it. One sync at a time (static lock).

**The copy does not feed `SbPricing`.** `SbPricing`'s memory cache and the owner's rule of 2026-12-07 (lists read again
after every sign-in: `ListsDue` SbPricing.cs:52, `NoteSignIn` :64) stay exactly as they are. The local copy is used
only by the docker (matching, suggestions, "no Base rate" warnings) and for the package's information fields. The
quote path keeps reading live lists, and the `409 PRICING_CHANGED` answer stays the price.

**Never writes:** the sync code takes only GET paths from its fixed list; a self-test asserts no other method/path.

**Shop folder:** the price copy is per PC (DeepCarve's data, not shop setup). It lives under `%LOCALAPPDATA%`, which
shop-setup copies never include, so nothing is added to `ShopSetupFile.NotSetup` (that list holds setting keys, not
file paths).

**Conflict with an earlier rule:** `SbStore.cs:45` refuses a local "books" collection ("Prices come from DeepCarve
only"). This copy still comes only from DeepCarve, is read-only and never used to price, so the rule holds; the
comment there should be updated when this is built, not the rule removed.

## B4. The mapping table

Shop-wide file via `ToolSettings.ShopFile("Pricing\\pricing-map.json", <local path>, forEdit)` (ToolSettings.cs:536;
falls back to this PC, refuses edits while the share is offline). Optimistic `since` check like `SbStore`.

```json
{ "version": 1, "updatedUtc": "...", "by": "<pc name>",
  "colours":  [ { "builderId": "impala-black", "builderName": "Impala Black (South African)",
                  "dcName": "Impala Black", "dcSupplierId": 12, "state": "confirmed" } ],
  "finishes": [ { "builder": "polished", "dcFinishTypeName": "Polish", "dcFinishTypeId": 1 } ],
  "faces":    [ { "itemType": "tablet", "kind": "top", "key": "top:french",
                  "dcGroupName": "Serp Top", "dcGroupId": 41, "state": "confirmed" },
                { "itemType": "base", "kind": "edge", "key": "edge:margin:2", "notSent": true } ],
  "services": [ { "builder": "starburst", "dcServiceName": "Starburst", "dcServiceId": 7 },
                { "builder": "paint:<colour>", "dcServiceName": null, "packet": true } ] }
```

There is **no `itemTypes` table** in the map: item types stay built in (`CertainItemTypes` / `DC_ITEM`) unless the
owner answers question 8 otherwise. `itemType` in `faces` rows is the built-in key, used only to group rows.

Keys are stored by **id and name**; on load, if the id is gone from the newest copy but the name exists, re-bind
by name and flag the row yellow ("DeepCarve renamed or re-made this"). States: `default` (from
`PricingMapDefaults`), `suggested`, `confirmed`, `notSent`.

`PricingMap.Resolve(itemType, kind, key, finish)` returns `{ groupId, groupName, finishTypeId, sides, unit }` or a
reason. Resolution order: confirmed row -> today's built-in rule (`PricingMapDefaults`) -> none. So a shop that never
opens the docker gets exactly today's behaviour.

**Suggestions** (`pr-suggest.js` and a C# twin for tests): normalise (lower case, drop punctuation and words like
"top", "side", "finish"), then token overlap + edit distance; only offer DeepCarve names that have a **rate for that
item type** in the local copy; never auto-confirm. A row whose only candidates lack a rate for the item type shows
"DeepCarve has no <type> rate" instead of suggestions.

## B5. How the mapping is used everywhere

- `SbFinishing.Map/MapFace/MapEdge/MapAddition`: become a thin call to `PricingMap.Resolve`; their current bodies move
  to `PricingMapDefaults` unchanged (same results, same self-tests).
- `SbFinishing.Build`: looks up by **id** first (from the map), then by name (`SameName`) as today. The "no rate for
  this item type" message (:290-291) says it is missing in DeepCarve ("ask DeepCarve to add a <type> rate"), not "set
  it in the Pricing docker", because no mapping can supply a rate.
- `SbSiteBook.FinishType`, `SbFinishing.FinishName`: through the `finishes` rows.
- `SbSiteBook.Stone`: through the `colours` rows (builder id first, so shop renames and `lib-*` granites work), then
  today's name match.
- `CertainItemTypes` / `DC_ITEM`: **unchanged** (built in, not editable, not in the map). The docker only reads
  `CertainItemTypes` to label rows. The owner rule stays: an unknown item type is refused, never matched by name.
- `SbServices.Table`, `SbArt.Config`: through `services` rows; the Settings values become the defaults.
- The Shape Builder price lines and the quote log show "matched by: shop table / built-in / none".

## B6. The quote package (and how today's calls change)

Today (unchanged until DeepCarve agrees to more): `POST /api/quoting` with totals -1 -> `409 PRICING_CHANGED`
`currentLines` -> re-post -> 201; `GET`/`PUT /api/quoting/{q}/versions/{n}`. Lines built by `SbSiteBook.Line`
(SbSiteBook.cs:330-355). DeepCarve's 409 answer remains the final price (QuoteIntegration:144-148).

Changes now (no DeepCarve agreement needed):
- `fk_ps_stone_id`, finishing groups, finish types and service ids come from the mapping (`fk_item_type_id` stays
  from the built-in item-type table).
- A **package object** is built per job, kept with the quote in `shapebuilder.quotes`, and written as a quote note
  with the existing address `POST /api/quoting/{quote_no}/notes`, body `{ text, version }` (QuoteIntegration:52;
  `PUT .../notes/{id}` replaces it on a re-send). This is a **write to production** (the only host the add-on has):
  built and tested against a fixture client only; no real call until the owner says yes (question 9).

```json
{ "package": 1, "source": "DeepCarve for CorelDRAW", "priceCopy": "<manifest finishedUtc>",
  "pieces": [ { "ref": "P1", "builderItemType": "tablet", "dcItemTypeId": 3,
      "size": { "l": 36, "w": 6, "h": 24 },
      "granite": { "builder": "Impala Black (South African)", "dcStoneId": 812, "dcSupplierId": 12 },
      "finishes": [ { "builder": "top:french", "builderFinish": "polished", "dcGroupId": 41,
                      "dcFinishTypeId": 1, "sides": ["top"], "qty": 2.1, "unit": "sqft", "matched": true } ],
      "services": [ { "builder": "starburst", "dcServiceId": 7, "qty": 1, "unit": "each" } ],
      "paint": [ { "colour": "Black", "sqin": 84.5 }, { "colour": "White", "sqin": 12.0 } ],
      "unmatched": [ { "builder": "end:taperIn", "why": "no row in the Pricing docker" },
                     { "builder": "base:side:straight", "why": "DeepCarve has no Base rate for Straight Side" } ] } ] }
```

Note: `FinishingMatch-2026-12-07.md` says the add-on sends sides, not feet, and DeepCarve measures. The package
keeps that: `qty` is information for DeepCarve, the quote lines still send sides only. The package carries no prices
(question 5 asks whether the owner wants pre-priced lines instead).

Needs DeepCarve's agreement (open question 1): an endpoint (or a quote field) that accepts this package and quotes
back, including the paint packet and unmatched items. No such endpoint exists in the recorded API
(DeepCarve_API_Map.md, QuoteIntegration-2026-12-07.md).

## B7. Build rounds

1. **Sync only** (`PricingSync`, `PricingCopy`, storage, manifest, self-tests with recorded fixture JSON). Hidden; a
   log line and the Settings "About" area show the last sync. Live check = one real sync reading production (GET
   only, allowed); nothing is written to DeepCarve.
2. **Mapping core**: `PricingMap`, `PricingMapDefaults` (moved built-in rules), `Resolve`; `SbFinishing`/`SbSiteBook`/
   `SbServices`/`SbArt` call through it. Starts from the other job's **merged** `SbFinishing`/`SbQuote`. With an
   empty map the order "confirmed row, then built-in rule" gives today's results; self-tests prove identical results
   for every existing case before anything else changes, so today's quotes are safe.
3. **Docker**: `PricingDocker`, `PricingHost`, `ui\pricing*`, registration, three tabs, unmatched first, suggestions,
   "no <type> rate" warnings, status line, Sync now.
4. **Package**: build the package object, keep it with the quote, write it as a quote note (fixture client only until
   the owner's OK); paint packet from the emblem/paint work.
5. **Package endpoint**: only after DeepCarve agrees (question 1).

## B8. Self-tests (node for JS, existing self-test runner for C#)

- Sync: fixture answers for all 7 endpoints; paging stops at `hasMore:false` and at 20 pages; a failure mid-way
  leaves `current.json` unchanged; `variesByStone` detection per `supplierId` (two suppliers differing in cells,
  allowedSides or minimumCharge -> varies); only GET paths from the fixed list are used, never via
  `SbPricing.GetAsync`; a 404 on config/adjustment-types leaves the copy complete with a noted gap;
  `NotSignedInException` stops the sync and keeps the old copy.
- Copy: a copy whose manifest `apiBase` differs from `ApiBase` is never loaded; a sync leaves `SbPricing`'s cache
  untouched (the `ListsDue` / `NoteSignIn` self-tests still pass).
- Map: every current `SbFinishingSelfTest`, `SbServicesSelfTest`, `SbArtSelfTest`, `SbQuoteSelfTest` case gives the
  same answer through `Resolve` with an empty map; a confirmed row overrides the default; `notSent` gives a held line
  with the plain reason; id gone but name present re-binds and flags.
- Tonight's misses: with the fixture copy plus confirmed rows, Q-2189-26-0003's Tablet pieces produce finishing lines
  (French Curve top, tapered end). With a fixture whose groups have no Base rate, Base sides and sub-base margins give
  the plain "DeepCarve has no Base rate" reason; once the fixture has the rate, they produce lines.
- Notes: the package note is built and posted only to a fixture client; no self-test reaches DeepCarve.
- Suggest: "French Curve (3/4 Serp)" ranks Serp Top / Half Serp Top first; never offers a group with no rate for
  the item type.
- Docker: `check-build.ps1` finds the GUID in AppUI/UserUI/make-workspace (`$dockerItems`).

## B9. Risks

- **Prices change between syncs.** The local copy is for matching and showing, not billing; quotes read live lists
  and the 409 answer stays the price. Status line shows the copy's age.
- **Sync load on production** (~780 calls worst case). Mitigated by the per-supplier "varies by stone" test, one call
  at a time, and weekly only. Per memory rule: production reads are fine; no production writes in tests without your OK.
- **DeepCarve re-makes a group or service** (new id). Names are stored beside ids; re-bound by name and flagged.
- **Wrong match by the shop** (for example French Curve -> Flat Top) prices a quote too low. Only DeepCarve names with
  a rate for that type are offered, and every quote log line says which row matched.
- **Missing DeepCarve rates** (Base sides, sub-base margins) cannot be fixed by the shop; the docker says so and the
  item is listed as unmatched in the package.
- **Two copies of the item-type map** (C# and JS) drifting: left as today (not configurable by owner request); a
  self-test can compare the two copies.
- **Shop folder offline**: map edits refused with a plain message; quotes use the last loaded map.
- **Another job is editing `SbFinishing`/`SbQuote`** right now: round 2 must start from the merged code.

## B10. Housekeeping when built

- Update `docs\OwnerAnswers-2026-12-07.md:223`: it says the calculations document was not received, but
  `C:\Users\Ethan\Downloads\Calculation_Formulas.pdf` exists and `SbSiteFormulas.cs` already uses it (Later.md:687,
  QuoteIntegration:20, :207).
- Update the `SbStore.cs:45` comment (B3).

---

# C. Changes after review (2026-12-09)

All checked against the code before changing the plan.

1. **Beta cannot be reached:** `ApiBase` is a constant for production (DeepCarveSession.cs:90). The sync reads
   production (reads allowed); every write test uses fixtures. Host folders, "test against beta", "check notes on
   beta" and the beta/production copy test were removed; the old sync-source question was dropped.
2. **Notes:** uses the existing `POST /api/quoting/{q}/notes` `{text, version}` (QuoteIntegration:52). It is a
   production write, so it needs the owner's OK first (question 9).
3. **"Varies by stone"** now checks one stone per `supplierId` and also compares `allowedSides` and `minimumCharge`.
4. **The local copy no longer feeds `SbPricing`'s cache;** the after-sign-in re-read rule (`ListsDue`, `NoteSignIn`)
   is untouched.
5. **The sync calls `SendApiAsync` directly** from a fixed GET list (with config and adjustment-types, which no code
   calls yet), not `SbPricing.GetAsync`.
6. **Base and sub-base misses** are DeepCarve's own missing Base rates (SbFinishing.cs:290-291); said up front in A4,
   question 4 kept.
7. **No `itemTypes` table in the map;** `DC_ITEM` / `CertainItemTypes` kept built in; question 8 asks before any change.
8. **New question 5:** package for DeepCarve to price, or pre-priced lines? DeepCarve's price is final either way.
9. **Smaller:** `NotSetup` line dropped (it holds setting keys; `%LOCALAPPDATA%` is outside shop setup anyway);
   registration names the `$dockerItems` list in make-workspace.ps1 and the `case "pricing"` in DeepCarveMenu.cs;
   `SbStore` refusal is at :45.

## D. Owner's answers (2026-12-09) — these override anything above
1. **Package:** DeepCarve cannot take a package yet; "after we figure it out on our end we will build it into DeepCarve so it
   will accept it". **For now a quote note is fine.**
2. **"Complete package"** = **all information needed to quote the project** (not pre-priced lines).
3. **French Curve and Gothic tops** are priced **the same as a Half Serp** top.
4. **Tapered, convex and concave ends** must be **added in DeepCarve**, each set to **1.5 × the Straight Side price for
   every finishing category**. Until they exist there, the add-on maps them to Straight Side and notes "× 1.5" in the
   quote note (never prices them itself).
5. **Base "Straight Side" and "2\" Margins" are in DeepCarve** — look them up in the finishing table (the add-on's lookup
   is what missed them: check group names / item-type rows in the weekly copy and fix the match).
6. **Who may change matches:** **anyone** for now.
7. **Formulas:** the pricing calculations document is saved as `docs\DeepCarve-Calculation-Formulas-2026-02-26.pdf`
   (status "Pending Approval"). Summary for the local copy and the package:
   - Granite: Base/Bevel/Flush = (L×W/144)×UnitPrice; Tablet/Bench Top/Legs/Pedestal = (L×H/144)×UnitPrice;
     Slant = (L/12)×UnitPrice by slant size; Custom = (L×H/144)×manual price.
   - Price keys: Base and Flush by Height, Bevel and the upright types by Width (4/6/8/10/12 → "4inchprice".."12inchprice");
     Slant sizes 10×14, 10×16, 10×18, 12×16, 12×18 → 4,6,8,10,12inchprice.
   - Finishing: square foot as the granite area with FinishRate (Base/Bevel/Flush L×W; others L×H); linear foot per
     checked side (Base/Bevel/Flush/Bench Top: Front/Back = L, Left/Right = W; Tablet/Bench Legs/Pedestal/Slant/Custom:
     Top/Bottom = L, Left/Right = H); per-unit and per-instance = price × quantity.
   - Services: PricingTable[parent shape][priceKey]; price adjustments ± amount (negative when the type says Discount).

---

# E. Build spec (binding, 2026-12-09)

Binding. It wins over A-C; section D (owner) wins over everything. Comments that follow an owner answer cite
"owner, 2026-12-09".

## E0. Hard rules

- **One write to DeepCarve only:** the quote note (E4), sent only inside the owner's own **Request Quote** press,
  after the quote was made or changed. Sync, docker and self-tests never write. Production is the only host.
- **Empty map = today.** With no `pricing-map.json`, quotes send exactly what today's code sends, except the
  owner-ordered defaults (E2.4) and the lookup fix (E3.2).
- No tokens, cookies, e-mails, customer or order data on disk, in logs or in code.
- Self-tests never touch the real `%LOCALAPPDATA%\DeepCarveForCorel`: classes take their folder as a parameter; tests
  use a temp folder and delete it.

## E1. Weekly read-only copy (`src\DeepCarveForCorel\Pricing\PricingSync.cs`, `PricingCopy.cs`)

**Calls.** `PricingSync.RunAsync(Client client, string root, CancellationToken ct)`. The live client wraps
`AddonRuntime.Session.SendApiAsync(() => new HttpRequestMessage(HttpMethod.Get, url))` (as `SessionBridgeClient.cs:100`).
**Never `SbPricing.GetAsync`.** The client has only `GetAsync(path)`; `PricingSync.Paths` is the only source of paths
(a self-test asserts every request matches it):

| # | Path | File |
|---|---|---|
| 1 | `/api/item-types` | `item-types.json` |
| 2 | `/api/item-types/{id}/dimension-brackets` (each type; shape unknown, stored raw; 404 = gap) | `dimension-brackets.json` |
| 3 | `/api/pricing/price-matrix?limit=100&page=N` (until `hasMore` false, max 20 pages) | `price-matrix.json` |
| 4 | `/api/pricing/stones/for-line-item` | `stones.json` |
| 5 | `/api/pricing/finish-rates/for-line-item?stoneId=&itemTypeId=` | `finish-rates.json` |
| 6 | `/api/pricing/services/for-line-item?stoneId=&itemTypeId=` | `services.json` |
| 7 | `/api/pricing/adjustment-types?limit=200` (404 = gap) | `adjustment-types.json` |
| 8 | `/api/pricing/config` (404 = gap) | `config.json` |

Rows 5-6: per item type, one stone **per supplierId** (each supplier has its own rates), keyed
`"sup<supplierId>:<itemTypeId>"`. One call at a time, 250 ms apart. Stop on 401/403/429/5xx, `NotSignedInException`,
network error or cancel: the current copy stays.

**Scrub before writing:** drop any property whose name contains `email`, `token`, `password`, `phone`, `user`,
`created_by`, `updated_by` (any case, any depth).

**Versioned storage.** Root = `<LocalApplicationData>\DeepCarveForCorel\pricing` (passed in). A run writes
`<root>\<yyyyMMdd-HHmmss>.partial\`, renames it without `.partial`, then writes `current.json` `{ schema:1, folder }`
(temp file + `File.Replace`). Data files: `{ schema:1, path, readUtc, data }`; `manifest.json` `{ schema:1, apiBase,
startedUtc, finishedUtc, complete:true, addonVersion, files:{name:{readUtc,count}}, gaps:[path] }`. Keep the newest two
folders; delete older ones and leftover `.partial`. A copy with another `apiBase` or unknown `schema` is not loaded.

**When (owner: "Sync on sign in").** `PricingSync.Due(lastGoodUtc, nowUtc)` = no copy, or 7 days or more. On
`ConnectionManager.ConnectionChanged(true)` (subscribed once at start-up), if `Due`, sync in the background: the first
copy at the first sign-in after install, then at the first sign-in 7+ days later. No new timer. **Sync now** forces it.
One run at a time ("A sync is already running").

**Status.** `PricingSync.Status(root)` -> `{ lastGoodUtc, lastTryUtc, lastProblem, gaps, running }`; `last-try.json`
`{ tryUtc, ok, problem }` (plain words, no bodies). The docker shows "Prices copied from DeepCarve Tue 9 Dec 21:40.
Next copy after Tue 16 Dec, at sign-in.", "Last copy failed (no connection). Using the copy from 2 Dec." or "No copy
yet: sign in to DeepCarve."

**`PricingCopy`** (read-only): `ItemTypes`, `Stones`, `Matrix`, `FinishRates(supplierId, itemTypeId)`, `Services(...)`,
`AdjustmentTypes`, `FinishGroupNames(itemTypeId)` (names with a rate for that type at any supplier), `ServiceNames`,
`GraniteNames()`. For the docker and the note only: it **never feeds `SbPricing` or a price**; `ListsDue`/`NoteSignIn`
unchanged.

## E2. Pricing docker

**E2.1 Files and registration** (the Proof3D pattern):
- `Pricing\PricingDocker.cs`: `public sealed class PricingDocker : UserControl`,
  `public const string DockerGuid = "27d89efd-77ca-4894-b5a4-e027d1d65f2a"`; two constructors,
  `DockerUI.UseAddonFolder()`, `ToolKit.Use(app)`, `DeepCarveMenu.Register(app)`, `WebHost` loader/user data,
  `deepcarve.local` -> `ui`, page `https://deepcarve.local/pricing.html`, navigation locked to that origin, messages
  from that origin only, `static Show(bool load)`.
- `Pricing\PricingHost.cs`: `CallAsync(action, args)`: `hello`, `status`, `syncNow`, `list {tab}`,
  `options {tab,itemType}`, `setMatch`, `clearMatch`; all but `hello` pass `SubscriptionLock.Open`.
- `ui\pricing.html`, `ui\pricing\pr-app.js`, `pr-suggest.js`, `pr-selftest.js`, with `ui\common\call-bridge.js` and
  `page-kit.js` (shipped by the csproj `ui\**` wildcard).
- `Addon\AppUI.xslt`: wpfhost `itemData` `4bc166f1-d40b-4945-bb7f-f8c76256de20` (hostedType
  `DeepCarve.Corel.Pricing.PricingDocker`); Window > Dockers check button `f57ce61b-7e18-46ff-92e1-47b3adecbf8e`;
  `dockerData guid="27d89efd-..." userCaption="DeepCarve Pricing"`; DeepCarve menu item
  `0a2892d5-c7be-410f-828f-b251fb68fab0` bound to `DeepCarveMenuDS` `Pricing`. `Addon\UserUI.xslt`: Window > Dockers.
- `Workspace\DeepCarveMenu.cs`: `case "pricing": DeepCarve.Corel.Pricing.PricingDocker.Show(true); break;` and
  `public void Pricing() => Later(() => DeepCarveMenu.Command("pricing"));`.
- `tools\make-workspace.ps1`: an entry after 3D Proof; `f57ce61b-...` added to `$dockerItems`.
- `tools\check-build.ps1`: `@('DeepCarve.Corel.Pricing.PricingDocker', 'DockerGuid')` in the GUID list (:136-139) and
  `'PricingSelfTest'` in the self-test list. Still exactly 7 OK lines.

**E2.2 Tabs: Colours, Finishes, Services only.** Item types stay built in (read-only group headings). A row: our name,
DeepCarve match (drop-down), state.
- **Colours:** every Shape Builder granite (Gemstone, renamed, `lib-*`) -> DeepCarve granite and supplier.
- **Finishes:** per built-in item type (Tablet, Base, Bevel, Flush, Slant, Bench Top): every face, edge, top shape,
  end shape and addition the builder can send, and each builder finish -> DeepCarve group and finish type.
- **Services:** Starburst, sandblast, etching, shop art names -> a DeepCarve service.

**E2.3 Order and states.** Unmatched first (red), then built-in rule (yellow "built in"), then confirmed (green). An
unmatched row shows up to 3 suggestions (`pr-suggest.js`: lower-case, drop punctuation and the words
top/side/sides/finish, token overlap then edit distance; never auto-confirms). The drop-down holds DeepCarve's own
names only (only groups with a rate for that item type), plus "Not sent: add it on the quote in DeepCarve". When the
built-in group has no rate for the type at any supplier: "DeepCarve has no <type> rate for <group>" (Tablet 2"
Margins today). **Anyone may edit** (owner, 2026-12-09).

**E2.4 Built-in defaults** (`Pricing\PricingMapDefaults.cs`: today's `SbFinishing` rules moved unchanged, plus):
- `top:french`, `top:gothic` -> `Half Serp Top` (owner, 2026-12-09).
- Tablet ends that are not straight (tapered in/out, convex, concave) -> groups tried in order `Tapered Sides`,
  `Taper Sides`, `Straight Side`, with `Factor = 1.5` used only when `Straight Side` is the group found. The line sent is
  a plain Straight Side on that side; the note says "x 1.5". The add-on never multiplies a price (owner, 2026-12-09).

**E2.5 Map file** (`Pricing\PricingMap.cs`): `ToolSettings.ShopFile("Pricing\\pricing-map.json", <local>, forEdit)`,
shape as B4 plus `schema:1`. Rows keep DeepCarve id **and** name; an id gone from the copy re-binds by name, flagged
"DeepCarve renamed this". Optimistic `since` check on save; share offline -> plain refusal.

## E3. Mapping feeds SbFinishing; the Base lookup fix

**E3.1 Resolution.** `MapFace`/`MapEdge`/`MapAddition`/`TopGroups` bodies move to `PricingMapDefaults` (changed only
by E2.4). `SbFinishing.Map(dcType, part, PricingMap map = null)` asks `map.Resolve(itemType, kind, key, finish)` first:
a confirmed row wins; `notSent` -> `Why` "Set to Not sent in the Pricing docker: add it on the quote in DeepCarve.";
else the built-in rule. Null map = built-in only (all current self-tests). `SbSiteBook.Stone`, `FinishType`,
`SbServices` and `SbArt` names go through the colours, finishes and services rows the same way. `Want` gains
`double Factor = 1` and `string MatchedBy` ("shop table" / "built in"). `CertainItemTypes`/`DC_ITEM` unchanged.

**E3.2 Fix in `SbFinishing.Build` (:279-307).** Replace "first group with the name wins". For each name in
`w.Groups` in order, try **every** entry with that `SameName` (same `finishNameId` = same group): finish type, a rate
whose `itemType.id` matches, allowed sides, then a price cell (bracket, then no bracket, then the only one). Take the
**first entry that passes all four**. If none does, give the reason of the entry that got furthest. A cell with
`price` 0 **is a match** (DeepCarve leaves it off the customer's quote); a missing cell or null price is not. Reason
text: "DeepCarve has no <type> rate for <group> at this granite's supplier". Align `SbSiteBook.Finish` to the same
order.

**E3.3 Unchanged, reported:** Base top stays `Face` (E7.1); Tablet 2" Margins is flagged in the docker.

## E4. Quote note

**E4.1 Build** (`Pricing\QuoteNote.cs`, pure) from the `quote.send` args, `items`, `List<SbFinishing.Built>`,
`SbServices.Plan` and the copy's time. Per piece, in line order:
- piece name; our and DeepCarve item type (name, id); L x W x H inches (slant size where it applies).
- granite: our name; DeepCarve granite, supplier, stone id; price key per the formulas doc (Base, Flush by height;
  Bevel and uprights by width: `4inchprice`..`12inchprice`; Slant 10x14, 10x16, 10x18, 12x16, 12x18 -> 4..12);
  granite area (Base/Bevel/Flush L x W / 144; Tablet, Bench Top, legs L x H / 144; Slant L / 12 ft).
- every **non-standard** finish: design name, our finish, DeepCarve group and finish type, matched by, sides, and
  quantity: square foot = the granite area; linear foot per side (Base/Bevel/Flush/Bench Top: front/back = L,
  left/right = W; Tablet/Bench Legs/Pedestal/Slant: top/bottom = L, left/right = H; inches / 12, 2 decimals, per side);
  per piece = 1; per instance = count. Factor rows add "x 1.5 Straight Side (owner rule)".
- held-back finishes with their reason.
- services: our name, DeepCarve service, quantity and unit (each, or square inches as `SbArt` counts them).
- **paint**, only when `PaintCount.Source != null`: "Black: 84.5 sq in" per `PaintUse`; left out when null/empty.

Text: plain, one block per piece, headed "DeepCarve for CorelDRAW: all information needed to quote this project.
DeepCarve's price is the price.", then `--- package v1 ---` and the same as compact JSON (B6 shape plus `priceKey`,
`qty`, `unit`, `factor`, `paint`). Max 16,000 characters (drop the JSON first, then cut with "(shortened)"). No
customer details; no prices of ours.

**E4.2 PaintCount contract** (`src\DeepCarveForCorel\ShapeBuilder\PaintCount.cs`):
`internal static class PaintCount { internal static Func<string /*pieceKey*/, IList<PaintUse>> Source;
internal static string Key(string stoneId, string partId) => (stoneId ?? "").Trim() + "|" + (partId ?? "").Trim(); }`
and `internal sealed class PaintUse { public string Paint; public double SquareInches; }`. `partId` = the
`SbArt.PartIds` value (part `id`, else `main`, else `#i`). This branch only reads `Source`, in try/catch (a throw ->
no paint section, one log line).

**E4.3 Send.** Only `SbQuote.MakeAsync`/`ChangeAsync`, after a 2xx quote answer and `Keep`, call
`QuoteNote.SendAsync(quoteNo, version, text)`: POST `/api/quoting/{quoteNo}/notes` `{ "text", "version" }`, one per make
or change, through `QuoteNote.Poster ?? ((p, b) => SbQuote.CallAsync(HttpMethod.Post, p, b))`. Setting
`shapebuilder.quote.packageNote` (default true) turns it off. A failure never fails the quote; the page note adds "The
quote was made, but its details note could not be added (<status>)." Self-tests set `Poster` to a recording fake
first; `SbQuoteSelfTest` asserts no test reaches `CallAsync` with a `/notes` path.

## E5. Self-tests

- Copy the six scratchpad samples to `ui\pricing\fixtures\`, sanitized: names, made-up ids, prices and shapes only;
  `_note` = "Shape per QuoteIntegration; values illustrative; read 2026-12-09". `PricingFixtures.cs` holds the same
  JSON as C# constants; `pr-selftest.js` checks they match the files.
- `PricingSelfTest` (namespace `DeepCarve.Corel.Tools`):
  - sync, fake client, temp root: fixed GET list only; paging stops at `hasMore:false` and at 20; per-supplier keys;
    a mid-way failure leaves `current.json` alone and writes `last-try.json`; 404 on rows 2/7/8 -> gap, still
    complete; two folders kept; scrub drops `email`/`user`; `Due` at 0, 6.9, 7 days; another `apiBase` not loaded.
  - map: empty map gives today's `Map` output for every `SbFinishingSelfTest` case (except french/gothic -> Half Serp
    Top and tapered ends -> Straight Side, Factor 1.5); confirmed row wins; `notSent` holds; renamed id re-binds.
  - **Base fix** on `finish-rates-for-line-item.base.json`: Base (16) Straight Side, Polish, 4" -> entry 502 (not 501);
    2" Margins -> 503; Rock Pitch Straight Side -> the $0 cell matches; no Base rate anywhere -> the "no Base rate"
    reason.
  - note: has item type, sizes, price key, granite, finishes with group, qty and unit (one sq ft and one per-side
    lin ft against hand sums), services, "x 1.5"; paint absent when `Source` is null, present when set; length cap;
    the fake `Poster` records exactly one POST to `/api/quoting/Q-TEST/notes`.
- `pr-selftest.js`: "French Curve (3/4 Serp)" suggests Half Serp Top and Serp Top first; unmatched sort first; no group
  without a rate for the item type.
- Must pass: check-build (7 OK), `node --check` on changed .js, `node ui\shapebuilder\sb-selftest.js`,
  `node ui\proof3d\p3-selftest.js`, `node ui\pricing\pr-selftest.js`.

## E6. Help page

`ui\help\pricing.md` and an `index.json` entry ("DeepCarve Pricing", "Settings and tips"). Plain words: the three
tabs; red/yellow/green; picking a match or "Not sent"; anyone may change matches, shop-wide; the copy at sign-in every
7 days, Sync now, "last copy failed"; prices are never set here and DeepCarve's price is final; the built-in rules
(French Curve/Gothic = Half Serp; tapered/convex/concave = Straight Side x 1.5); what the quote note holds.

## E7. Open points (assumptions used until the owner answers)

1. Base top: DeepCarve has "Face" (sq ft) and "Flat Top" (lin ft) for Base. Assumed **Face** (as today). **Answered
   2026-12-09: "a base flat top is fine"**: the built-in rule is now Flat Top, Face only when DeepCarve has no Base Flat Top.
2. Same-name groups per supplier are inferred, not seen in JSON. E3.2 is safe either way; the first real sync confirms.
3. Tablet 2" Margins: no supplier lists Tablet; it stays "no Tablet rate" until DeepCarve adds one. **Answered
   2026-12-09: "you can set the price to 0, there are no 2" margins on a tablet"**: no charge, never sent, never held
   back (PricingMapDefaults.NoCharge; logged only; the docker row says "Built in: No charge (not sent)").
