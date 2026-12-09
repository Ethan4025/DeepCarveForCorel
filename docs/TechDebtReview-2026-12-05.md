# Tech debt review, 2026-12-05

Five Fable reviewers read the code (read-only); a second agent checked every finding against the code. 88 findings, all confirmed. Nothing has been changed.

Each finding: severity, effort, risk of the fix, and whether the shop would see a difference.

## A. Bugs and safety (fix first) (16)

### 2. Granite pieces read the drawing inside CorelDRAW's selection and activate callbacks (a known crash pattern)
High · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/Tools/Pieces/Pieces.cs:474](../src/DeepCarveForCorel/Tools/Pieces/Pieces.cs:474)

**Problem:** PanelsLineWidth.cs (line ~46) records a real crash: "Never inside CorelDRAW's own notification: reading the drawing (and switching its units) from the selection/activate callback crashed CorelDRAW when a drawing was closed and a new one made right after (found 2026-12-04). The note is taken once CorelDRAW is idle". Pieces.cs still does exactly that: Start() hooks `DocumentEvents.SelectionChanged += OnSelection;` and `DocumentEvents.Activated += d => Safe("activate", () => Note(d));`, and OnSelection -> Note(Active) runs `_snap = InInches(d, () => {...})`, which sets `d.Unit = cdrUnit.cdrInch`, reads SelectionRange, bounding boxes, tags and (when a piece is selected) scans the whole page, all synchronously in the callback. Snap/ride/joint settings default to on, so this runs on every selection change.

**Fix:** Defer Note with Dispatcher.BeginInvoke(Background) or a short timer, and drop it if the doc closed in the meantime (check Closing the way PanelsLineWidth does). Note must still finish before the move timer's Process uses _snap: OnShape/Process depend on the snapshot taken before the move. So if a move is pending, either take the note first or skip the deferred note. Keep the existing 'a pending move keeps its selection' check.

### 15. SbPath.Read loops forever when a number follows Z (CorelDRAW freezes)
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/ShapeBuilder/SbPath.cs:75](../src/DeepCarveForCorel/ShapeBuilder/SbPath.cs:75)

**Problem:** In Read(), a non-letter keeps the previous command. For Z the branch is `case 'Z': case 'z': Close(); _last = 'Z'; continue;` and it consumes nothing. Path data such as "M0 0L1 1Z 5" (any digit, sign or dot after Z) therefore spins: SkipSpace, c='5', not a letter, cmd still 'Z', Close(), continue, with `i` never moving. SbDraw.ReadPart runs this on CorelDRAW's UI thread for every part of `insert`, so one malformed path (hand-edited saved design/custom shape JSON in the shared folder, a DXF/SVG upload that yields odd data) hangs CorelDRAW with unsaved work. The page normally generates clean paths, so likelihood is low, but the result is a hard freeze instead of the intended FormatException with plain words.

**Fix:** In the Z case set `cmd = '\0'` after Close(). Better still, throw a dedicated FormatException("a number follows a close (Z)") when a non-letter arrives while the last command was Z, because the existing "does not start with a move (M)" message would be misleading. Also add a progress guard: remember `i` at the top of each loop pass and throw FormatException if a pass consumed nothing.

### 38. A host request that never answers leaves buttons stuck (no timeout in send)
Medium · Small · fix risk High · visible change · [ui/app.js:54](../ui/app.js:54)

**Problem:** send() stores `pending[id] = resolve` and waits forever; there is no timeout and no reject path. Busy flags are only cleared in the reply: accBusy (Sign in button stays 'Signing in' and disabled), placing, localBusy, onTopBusy, upBusy[...] ('Uploading'), P.busy ('Saving', which also blocks mainAction/startProof/hostCommand), shopBusy in settings.js. If the host throws before replying, drops a message, or the WebView is reloaded mid-call, the control stays disabled until the docker is reopened, and `pending` keeps the closure. settings.js send() has the same shape.

**Fix:** Do not add a blanket timeout that resolves with an error. If the host later finishes (proof saved, file uploaded to production DeepCarve), the UI would show a failure, the late reply would be dropped, and a retry could create a duplicate proof record or a duplicate upload. If anything is done, exempt signIn, uploadProof/uploadPlot, submitProof, placeFile and getArtwork. For other actions, after a long delay show a 'still waiting on CorelDRAW' note and re-enable the control, but keep the pending entry so a late reply still applies.

### 24. Fill changes fail silently, so tools report success for shapes that were not changed
Medium · Medium · fix risk Medium · visible change · [src/DeepCarveForCorel/Tools/Lettering/LetteringPresets.cs:340](../src/DeepCarveForCorel/Tools/Lettering/LetteringPresets.cs:340)

**Problem:** The area has about 290 empty `catch { }` blocks. Most guard harmless reads, but several wrap the actual change with no log and no count: LetteringPresets.Paint (line 340) `try { if (leaf.CanHaveFill) leaf.Fill.ApplyUniformFill(ToolKit.Grey(k)); } catch { }`; the same helper again in EngravingOutline.cs:207 `try { s.Fill.ApplyUniformFill(ToolKit.Grey(k)); } catch { }`; FillsPaints.cs:433 (Take the paint off) `try { leaf.Fill.ApplyUniformFill(ToolKit.Grey(k)); } catch { }` followed by `done++` regardless; LetteringPresets.cs:220 (steel the panel); ExtrasEffects.cs:107 `try { s.Delete(); removed++; } catch { }` and :300 (transparency). When CorelDRAW refuses (locked layer, linked text, effect group) the user is told N shapes were done and nothing is written to the log, unlike neighbouring code that does `Log.Write("tools: bevel kept: " + ex.Message)`.

**Fix:** Narrow the fix: have the two Paint(Shape,int) helpers return a failure count (or bool) and log the first exception per run with Log.Write. In FillsPaints.RemoveFromSelection, count leaves whose fill failed and add 'N shapes kept their color' to the note. Leave the ExtrasEffects and steel-panel counters as they are (already correct). Do not sweep through all 290 empty catches; most guard harmless COM reads.

### 73. Failed changes are swallowed without a log line while the tool reports success
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Text/TextGeometry.cs:284](../src/DeepCarveForCorel/Tools/Text/TextGeometry.cs:284)

**Problem:** TextGeometry.Frost: `try { if (leaf.CanHaveFill) leaf.Fill.ApplyUniformFill(ToolKit.Grey(10)); } catch { }` then `n++`, so an object whose fill could not be set is still counted as done (same at line 317 in Shadow). Pieces.cs:710: `if (sn != null) foreach (var n in now) { try { n.Was.S.Move(sdx, sdy); } catch { } }` while the rider moves two lines above are logged; a piece that did not snap leaves riders moved without it and nothing in the log. ShapesBand.cs:108-109: `try { ToolKit.SetTag(s, ShapesDraw.PlotTag, "omit"); } catch { }` and the PieceTag line: if tagging fails the section box would be plotted and treated as a piece, silently.

**Fix:** Add the log lines only, and keep counting the shape in Frost and Shadow since the band was made. Don't change the success count, so user messages stay the same.

### 62. Saves that fail quietly in the builder page
Low · Small · fix risk Low · visible change · [ui/shapebuilder/sb-app.js:3907](../ui/shapebuilder/sb-app.js:3907)

**Problem:** The granite pattern-size slider saves with `storeSet('defs','granite_'+id,{cat:'granite',rid:id,scale:n}).catch(()=>{})` (line 3907) and its reset with `try{await storeDel('defs','granite_'+id);}catch(err){}` (3909): when the shared folder is offline or read-only the user sees the new size, gets no note, and it is gone after the next reload. Line 3681 `try{marks=marksOf(e,parts,base);}catch(err){}` drops the marks of every exported face without a word if marksOf throws. sb-corel.js loadGranites ends in `catch (err) { /* the library could not be read ... */ }` with nothing logged. Elsewhere the page already has `sayErr(err, fallback)` for exactly this.

**Fix:** Use sayErr for the store save and reset. The save is debounced at 600 ms, but a failing shared folder could still show the error repeatedly while dragging, so show it once per failure streak. For marksOf and loadGranites, add console.error plus a note that the faces were exported without marks.

### 84. Clipboard and slot failures are swallowed with no word to the user
Low · Small · fix risk Low · visible change · [ui/app.js:853](../ui/app.js:853)

**Problem:** copy(): `try { navigator.clipboard.writeText(text).then(done, function () {}); } catch (e) { /* clipboard blocked */ }`. When the copy fails nothing is shown, yet ttAct('copy') then says `ttMsg("Copied.")` unconditionally, and the Copy inscription / Copy order ID buttons give no sign either way except a changed tooltip. fillSlot() catches a renderer error and only does console.error, so a broken time tracker card or Info bar button just disappears. loadProofs/loadPlots/loadFiles do `if (!res || res.error) return;`, so a failed read of saved proofs looks the same as 'no proofs yet'.

**Fix:** For the list-error message, show it only when the call fails and keep the cached proofsBy/plotsBy, so a temporary read error does not blank a list that was already shown.

### 78. Vase dialog: Thickness starts from the saved width and is never remembered
Low · Small · fix risk Low · visible change · [src/DeepCarveForCorel/Tools/Shapes/ShapesAccessories.cs:45](../src/DeepCarveForCorel/Tools/Shapes/ShapesAccessories.cs:45)

**Problem:** `new FormField { Key = "t", Label = "Thickness (front to back)", Kind = "length", Value = ToolSettings.Number("shapes.vase-width", 8), ... }` reads the width key (copy of the line above), and after OK only kind, width and height are saved (lines 51-53: "shapes.vase-kind", "shapes.vase-width", "shapes.vase-height"). A typed thickness is lost next time.

**Fix:** Use RememberNumber("shapes.vase-thickness"), falling back to the width. Also register the key if it should appear in Settings.

### 30. Shop data file path is looked up on CorelDRAW's thread without the 1.5 s network guard
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/ToolSettings.cs:325](../src/DeepCarveForCorel/Tools/ToolSettings.cs:325)

**Problem:** ShopSettings.Reachable() exists because "a network share that went away can take 20 s or more to answer, and this runs on CorelDRAW's own thread". ToolSettings.ShopFile() (font sets, granite color groups: called from FillsColors.cs:347 and LetteringData.cs:81) only checks `ShopSettings.KnownOffline(folder)` (the result of an earlier look), then calls `Directory.Exists(folder)`, `Directory.CreateDirectory(...)`, `File.Exists(full)` and `File.Copy(localPath, full, false)` directly. If the share dropped since the last look, CorelDRAW freezes for the full network timeout.

**Fix:** Make Reachable internal (or add a TryProbe that sets _offline on timeout) and call it before the file operations in ShopFile. Keep the existing forEdit ToolStop and fallback-to-local behavior.

### 31. Plot tab rescans every shape on the page at each selection change, even when the docker is hidden
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Plot/PlotPanel.cs:69](../src/DeepCarveForCorel/Tools/Plot/PlotPanel.cs:69)

**Problem:** ui/tools/plot.js:118 `DCT.onSelection(() => { if (DCT.current === 'plot') refresh(); });` calls 'state' with no debounce. State() walks `PlotDraw.Deep(d.ActivePage.Shapes.All())` (every shape, inside groups and PowerClips) and for each runs AlwaysOff + Omitted + GetTag: joint tag, info bar check, `s.Layer?.Name`, and up to 4 `Properties.Exists("PlotPage", id)` COM calls. ToolsDocker.cs:231 posts the selection message whenever `_newest == this`; ToolsDocker.Visible exists but is never used, so a closed or hidden docker last left on the Plot tab keeps doing this on every click. On a drawing with thousands of letters in curves this is a noticeable pause per selection.

**Fix:** Debounce in plot.js, and skip posting when !ToolsDocker.Visible. If you stop posting while hidden, refresh the tab when the docker is shown again (Flush/show), so the list is not stale. Reducing 'state' to a selected count would need a separate 'list' call after tag/untag/create.

### 50. Preview PNGs are left behind in the proofs data folder
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Proofs/ProofService.cs:134](../src/DeepCarveForCorel/Proofs/ProofService.cs:134)

**Problem:** CaptureSelection writes `preview-<guid>.png` into %LOCALAPPDATA%\DeepCarveForCorel\proofs and only deletes the previous one of the same ProofService instance (`TryDelete(old)`). The last preview of every docker instance / CorelDRAW run is never removed. On this PC the folder already holds 8 `preview-*.png` files after three days, next to the real proofs.json. Each can be several MB (up to 1600 px).

**Fix:** At docker start, delete preview-*.png older than one day in ProofRoot. Never delete a recent one, because another CorelDRAW window or DeepCarve Files may still need its current preview for Save. Optionally move new previews into a previews subfolder. Never touch proofs.json, its .bak or the temp file of the store.

### 48. addon.log grows without limit
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Docker/DockerUI.cs:222](../src/DeepCarveForCorel/Docker/DockerUI.cs:222)

**Problem:** Log.Write is `File.AppendAllText(FilePath, DateTime.Now.ToString("s") + "  " + message ...)` with no size check or rotation; the add-on, the time tracker ("time: timing <order>", "autosaved: <path>"), every menu click ("toolbar: <name>", "DeepCarve menu: <group>") and DeepCarve Files all write to it. It is 234 KB on this PC after three days. The log holds order numbers and full file paths (no tokens, cookies or e-mail addresses were found in any Log.Write in this area), so an ever-growing copy is also a small privacy cost.

**Fix:** At start-up in AddonRuntime.EnsureStarted, which runs once per process, wrap in try/catch: if addon.log is over about 2 MB, File.Delete addon.log.old, then File.Move addon.log to addon.log.old. Two processes share the file, so a move that fails because the other process holds it must be ignored. AppendAllText opens and closes the file each time, so this is safe.

### 55. Silent catches hide missing sample orders and dropped order rows
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Connection/SessionBridgeClient.cs:227](../src/DeepCarveForCorel/Connection/SessionBridgeClient.cs:227)

**Problem:** `catch { _sample = new List<OrderSummary>(); }` in Sample(): if ui\sample-orders.json is missing or damaged the signed-out Orders tab is just empty, nothing is logged, and the empty list is cached for the whole session. DeepCarveMapper.MapOrders (DeepCarveMapper.cs:184) has `catch (Exception) { continue; } // one odd row never hides the rest` with no count logged, so real orders can vanish from the list with no trace. HandleMessageAsync in WebBridge/FilesBridge/SettingsDocker returns silently on unparsable JSON (`catch { return; }`). (The many `catch { }` around single CorelDRAW property calls in ProofInfoBar/ProofService are best-effort COM guards and were not counted.)

**Fix:** Log once per place without order data or personal details: "sample orders not read: " + ex.Message; "orders: N rows skipped (first: " + type and message + ")"; "bridge: message not JSON". In Sample(), return an empty list without caching it after a failed read, so the next call tries again.

### 6. Main DeepCarve docker page has no navigation guard (the other four WebViews do)
Medium · Small · fix risk Low · visible change · [src/DeepCarveForCorel/Docker/DockerUI.cs:138](../src/DeepCarveForCorel/Docker/DockerUI.cs:138)

**Problem:** SettingsDocker, ToolsDocker, ShapeBuilderDocker and DeepCarve Files all add `core.NavigationStarting += ... if (!e.Uri.StartsWith("https://deepcarve.local/")) e.Cancel = true;` and `NewWindowRequested += e.Handled = true`. DockerUI.StartAsync adds neither, and does not turn off dev tools or the default context menu. This is the WebView whose browser data holds the DeepCarve session cookie and whose `WebMessageReceived` goes straight to `_bridge.HandleMessageAsync(text)` (revealFile, placeFile, timer.sendToDeepCarve, uploadProof...). ui\index.html has 3 `href="http...` links; any page the docker navigates to could post bridge messages.

**Fix:** Copy the SettingsDocker guard: cancel NavigationStarting unless the Uri starts with https://deepcarve.local/, and set Handled=true on NewWindowRequested. Add both before the Navigate call. Font subresource loads do not raise NavigationStarting, so Geist still loads. Sign-in is not affected: it uses its own window (DeepCarveSession.ShowSignInWindow), and cookies are read through CookieManager, which navigation does not touch. Turn AreDevToolsEnabled and AreDefaultContextMenusEnabled off only in Release builds (#if !DEBUG), so the docker page can still be debugged.

### 40. Every docker page loads its fonts from Google on each open
Medium · Small · fix risk Low · no visible change · [ui/index.html:7](../ui/index.html:7)

**Problem:** index.html, settings.html and tools.html all have `<link rel="preconnect" href="https://fonts.googleapis.com" />` and `<link href="https://fonts.googleapis.com/css2?family=Geist..." rel="stylesheet" />`. Each docker open inside CorelDRAW (and DeepCarve Files) makes a request to Google with the PC's IP, and a shop PC without internet or behind a filter falls back to Segoe UI, which changes text widths that fitNames()/fitCats() measure. The Dev notes already list it as an open question: "Geist is loaded from Google Fonts; bundle locally for offline shops."

**Fix:** Bundle the woff2 files (Geist is under the OFL license; include the license file). The page is served through SetVirtualHostNameToFolderMapping (https://deepcarve.local), so relative url() paths in app.css work. Make sure the build/dist step and installer copy ui\assets\fonts. Check shapebuilder.html too, so no page is left on the Google link.

**Done (2026-12-06):** Geist and Geist Mono are bundled in uionts with @font-face rules; no page links to Google any more. See docsFonts.md.

### 77. Tools docker page loads its font from Google on every open
Low · Small · fix risk Low · no visible change · [ui/tools.html:7](../ui/tools.html:7)

**Problem:** `<link rel="preconnect" href="https://fonts.googleapis.com" />` and `<link href="https://fonts.googleapis.com/css2?family=Geist..." rel="stylesheet" />` (same in ui/index.html and ui/settings.html, other areas). ToolsDocker blocks navigation away from deepcarve.local but not sub-resources, so each docker open calls Google from inside CorelDRAW; with no internet the docker falls back to another font. ToolDialogs.cs uses `new FontFamily("Geist, Segoe UI")`, which is Segoe UI unless Geist is installed, so dialogs and docker can show different fonts.

**Fix:** Bundle the Geist and Geist Mono woff2 files (OFL licence; include the licence file) and use local @font-face. index.html is also used by the DeepCarve Files app, so check it there. Add the font files to the setup payload.

**Done (2026-12-06):** fonts bundled in uionts (screens) and installed by setup from FontsGeist (proofs and dialogs). See docsFonts.md.

## B. Needs your decision (changes what the shop sees) (11)

### 1. Piece-kind rule copied 4 times, and the Lettering copy has drifted (misses JSON piece tags)
High · Small · fix risk Medium · visible change · [src/DeepCarveForCorel/Tools/Lettering/LetteringPlace.cs:280](../src/DeepCarveForCorel/Tools/Lettering/LetteringPlace.cs:280)

**Problem:** The 'what is this top-level shape' rule (KindOf + the granite test) exists in Pieces/Pieces.cs:116, Fills/FillsPerPiece.cs:134 (its comment admits it: "a copy of Pieces.KindOf, which is private: keep the two in step"), Extras/PieceSurvey.cs:200 and Lettering/LetteringPlace.cs:280. Three copies treat a JSON piece tag as a marked piece: `if (mark == "1" || (mark != null && mark.TrimStart().StartsWith("{"))) return PieceKind.Marked;`. The LetteringPlace copy (StonePage, used by Check lettering, letter count, lot number, cut presets) only has `if (mark == "1") return PieceKind.Marked;`, so a shape carrying a JSON DeepCarvePiece tag is a piece for snapping, the survey and Granite per piece but falls through to Builder/Granite/Other for all the lettering tools. The helper `Granite(s, md)` / `HasGranite` / `IsGranite` is likewise copied 4 times. Cross-area: Pieces (P) owns the original.

**Fix:** Move KindOf and the granite test into one internal PieceKinds class (Pieces.PieceTag, ShapesBuilder.Read, FillsGranite.TagName/MdField) and point all four callers at it. The copies differ only in how they measure the box; keep Pieces' 'group whose granite child covers >= 50% of the area' rule. This is a real behavior change for the lettering tools: Check lettering, the letter count, lot number and cut presets will start treating JSON-tagged shapes as pieces. Test those tools on a drawing with a JSON DeepCarvePiece tag, and on one with a stone preview (null kind), before shipping.

### 25. Finish renamed to Steeled, but cut types and finish swatches still say Frost / Frosted / Dusted
Medium · Medium · fix risk Medium · visible change · [src/DeepCarveForCorel/Tools/Engraving/EngravingTypes.cs:45](../src/DeepCarveForCorel/Tools/Engraving/EngravingTypes.cs:45)

**Problem:** FillsFinish.Words shows K10 as "Steeled" since 2026-12-05 and the cut presets were recaptioned ("Double outline (steeled letter)"). The cut-type list users pick from and see on proofs still has `"Frost inlaid"`, `"Frost edge"`, `"Frosted"`, `"Outline frosted"`, `"Dusted letter in polish"`, `"Dusted outline letter"`. Messages then mix both words for one thing: LetteringPresets.cs:155 `" on the polished face got a steeled edge (Frost edge)."`, LetteringCheck.cs `"Steeled (dusted) letters inside a steeled panel will not show."`, setting label built from "Frost edge", and finishes.js / paints-finishes.md offer "blued frost, steel-shot frost" swatches. Help article engraving-types.md lists the Frost names too.

**Fix:** Change nothing without the owner's decision. If the names do change: keep the old names as aliases in EngravingTypes.Canonical (DeepCarveEngrave tags in existing drawings and proofs.json records hold 'Frost edge'), keep the setting keys (lettering.min-frost-edge, lettering.min-dusted...), and update presets, advisor text, CutMins labels and the help articles together.

### 29. Per-job dialog values overwrite the shop-wide setting for everyone
Medium · Medium · fix risk Medium · visible change · [src/DeepCarveForCorel/Tools/Shapes/ShapesIso.cs:163](../src/DeepCarveForCorel/Tools/Shapes/ShapesIso.cs:163)

**Problem:** ToolSettings.cs states the rule: "A tool's dialog that remembers what was typed last time uses these [RememberNumber...], not SetNumber/SetText/SetFlag ... so one person's choice for one job does not change the shop-wide setting for everyone ... Only the Settings page saves shop values." PanelsTools.cs:147 follows it ("this PC only: a one-off gap never changes the shop setting"). These registered settings are still saved with SetNumber from a job dialog, so with a shop folder set they change for every PC: ShapesIso.cs:163 `ToolSettings.SetNumber(ThicknessKey, t)`, ShapesMoldings.cs:204/210 (molding height, inset), ShapesColumns.cs:201 (column height), ShapesInlay.cs:72 (insert gap), ShapesAccessories.cs:226 (sundial latitude), ShapesBand.cs:67-68 (band box size, in a file that uses Remember* elsewhere), ShapesEffects.cs:49 (reflection strength), PlotPanel.cs:53 (plot.convert-min from the Plot tab's box), and the Ctrl 'change the preset first' helpers PlotTools.cs:113 and TextTools.cs:186. Each such save also re-reads and rewrites the whole shop file on CorelDRAW's thread.

**Fix:** Change only the plain 'remember what I typed last time' dialog values (iso thickness, molding/column heights, inlay gap, band box, vase/sundial sizes, reflection strength) to RememberNumber. Ask the owner before changing the Ctrl preset helpers (PlotTools/TextTools), PlotPanel convert-min and similar settings, because they may be meant as shop presets. Note that Remember* values are hidden whenever the shop has a value for the key.

### 41. Proof sheet and confirm screen promise an email that is not connected
Medium · Small · fix risk Medium · visible change · [ui/app.js:1550](../ui/app.js:1550)

**Problem:** The printed/previewed customer proof sheet ends with: "To approve this proof or to request changes, use the buttons in the email this proof came with, or reply to that email." But the same file says the email does not exist yet: the help bubble beside the checkbox reads "The proof email is not connected yet: nothing is sent" and the save message adds "The proof email is not connected yet: nothing was sent to the customer." The checkbox itself is labeled "Mark to send to the customer" and is ticked by default (`send: true`). A customer handed the printed sheet is told to use buttons in an email they never got.

**Fix:** First confirm with the owner whether the DeepCarve website itself emails uploaded Design Proofs with approve/change buttons. If it does, the footer is right for uploaded proofs, and only printed or not-uploaded proofs need different wording. Change only the sheet text. Do not change the send default without the owner's OK: send is stored in the proofs.json records and may be read by the host or server later.

### 8. Help lists six order statuses, but real orders always show Draft
Medium · Small · fix risk Low · visible change · [ui/help/orders.md:15](../ui/help/orders.md:15)

**Problem:** orders.md says "The status is always a word with its color" with a table Draft / Pending / Proof in process / Needs revision / Rejected / Approved. In code the design list is not read (SessionBridgeClient.cs:124 comment: "So an order with a DeepCarve design shows \"Draft\""), so `var status = !hasDesign ? Draft : MapStatus(reviewStatus)` always yields Draft for signed-in orders; only SAMPLE orders show the other statuses. README.md:208 admits it ("Their proof status shows Draft"), the help does not. plot-files.md also says "Approved orders open on Plot", which cannot happen for a real order.

**Fix:** Doc-only fix: add a line to orders.md and plot-files.md saying that, when signed in, the proof status shows Draft for now because DeepCarve's review status is not read yet, and that the other statuses appear on SAMPLE orders. Showing DeepCarveStatus as the main word would change behaviour and needs the owner's OK.

### 22. Prices and sizes rest on guessed DeepCarve addresses and field names; not-found answers are asked again every time
Medium · Medium · fix risk Medium · visible change · [src/DeepCarveForCorel/ShapeBuilder/SbPricing.cs:48](../src/DeepCarveForCorel/ShapeBuilder/SbPricing.cs:48)

**Problem:** `MatrixPaths = { "/api/pricing/price-matrix", "/api/pricing/matrix", "/api/price-matrix" }` is commented "NOT confirmed ... these addresses are tried in turn". ItemQuery sends three guessed parameter names at once (`item_type_id`, `itemTypeId`, `item_type`), and RateOf/RowName/Str try long lists of possible field names (`price_per_sqft`, `per_sqft`, `sqft_price`, `rate_per_sqft`, `pricePerSqft`, `sqftPrice` ...). docs\Round3_Questions.md:22 confirms these "are guesses". The cache only stores successes (`lock (Cache) Cache[url] = ...` after `res.Ok`), so while the matrix address is wrong each `sizes` call sends up to three 404 requests to the production server and logs each one; a wrong guess fails silently as "Request for Quote" rather than as an error anyone sees.

**Fix:** Do the low-risk part now: cache 404 (not-found) answers for the same 10-minute period, and log once which matrix path and which field name matched. Pruning the alternates needs the real calls recorded from DeepCarve, which is production: read-only GETs only, and only with the owner's OK. Until then, keep the alternates.

### 58. Setup copies over the add-on folder but never removes files from an older version
Low · Small · fix risk Medium · visible change · [src/DeepCarveSetup/Program.cs:154](../src/DeepCarveSetup/Program.cs:154)

**Problem:** Installer.Extract only does `e.ExtractToFile(dest, true)` for each payload entry into Programs64\Addons\DeepCarve. A file that was in an earlier build and is gone from the new one (a renamed ui script, an old help page, a retired DLL, icons\ of the removed toolbar) stays in the folder forever; the csproj copies ui\**\*.* so stale ui files can still be loaded by an old reference. make-setup.ps1 has the same habit on the build side: `dotnet build -o dist\DeepCarve` adds to dist\DeepCarve without clearing it, and step 2 zips everything found there (only Fonts\MLC is cleaned).

**Fix:** In make-setup.ps1, clear dist\DeepCarve before building, after the DeepCarve Files running check, and keep re-copying the fonts. In Setup, do not delete every file not in the payload. Write a manifest of installed files into Addons\DeepCarve at install, and on the next install delete only files that are in the old manifest and missing from the new payload, always inside Addons\DeepCarve. CorelDRAW or a shop may have put other files there, and the first install has no manifest to compare.

### 13. Folder-name checking is written three times with different rules
Medium · Medium · fix risk Medium · visible change · [src/DeepCarveForCorel/Docker/SettingsBridge.cs:83](../src/DeepCarveForCorel/Docker/SettingsBridge.cs:83)

**Problem:** SetShopFolder (line 83), SetFolderSetting (line 122) and LocalFiles.FullFolder + CheckWritableNow (Proofs\LocalFiles.cs:72, 109) each repeat `bool unc = full.StartsWith(@"\\"); if (!unc && !(full.Length >= 3 && char.IsLetter(full[0]) && full[1] == ':' ...` plus the MemorialDESIGNER refusal and a `.deepcarve-<guid>.tmp` write probe. They differ: SetShopFolder checks only the text "MemorialDESIGNER" and not ToolPaths.InMdLibrary; SetFolderSetting never checks that the folder can be written; only LocalFiles has the 8-second timeout for an offline network drive, so SetShopFolder can freeze CorelDRAW on a dead share. User messages differ too ("Type the whole folder name" vs "Use a whole folder name").

**Fix:** Use LocalFiles.FullFolder for validation and LocalFiles.CheckWritable (with the 8-second timeout) for the write probe in both SettingsBridge methods. Keep SetShopFolder's extra own-settings-folder refusal. Keep it saving `typed`, not `full`. Keep SetFolderSetting saving `full`, as it does now. Make the CheckWritable probe in SetFolderSetting a separate, announced behaviour change, because it can newly refuse a read-only folder someone already uses.

### 36. Three length parsers accept different things in dialogs, the Panels tab and the Plot tab
Medium · Small · fix risk Low · visible change · [ui/tools/plot.js:12](../ui/tools/plot.js:12)

**Problem:** ToolDialogs.ParseLength (C#) takes 0.08, 1/8, 1 1/2, 3'6", 12mm, 2.5cm, 1.5in. ui/tools/panels.js:23 `parse()` takes fractions, mixed numbers, mm and in, but no feet or cm. ui/tools/plot.js:12 `inches()` takes only `^(\d+)\s*\/\s*(\d+)$` or a plain number plus mm/in, so "1 1/2" is refused in the Plot tab but works in the Panels tab. The Lettering tab already does it the right way: it sends the typed text and C# parses it (LetteringPanel.SaveSizes -> ToolDialogs.ParseLength). ui/shapebuilder/sb-app.js has a fourth (parseDim, other area).

**Fix:** A shared parser must keep panels.js behavior: negative values (Offset can be negative) and the tab's current default unit (in or mm). Make it parse(text, defaultUnit, allowNegative) rather than copying ToolDialogs.ParseLength's rules as they are.

### 32. Cap height of lettering is measured three different ways
Medium · Small · fix risk Medium · visible change · [src/DeepCarveForCorel/Tools/Panels/PanelsText.cs:69](../src/DeepCarveForCorel/Tools/Panels/PanelsText.cs:69)

**Problem:** Three copies of 'duplicate the text, set it to one letter, measure, delete': PanelsText.Measure (`h.Text.Story.Text = "H"; h.ConvertToCurves(); capH = h.TopY - h.BottomY;`), PlotMarks.MeasureText (PlotMarks.cs:106, `h.Text.Story.Text = "H"; var hb = PlotBox.Of(h);` with no convert to curves), and TextGeometry.MeasureCap (TextGeometry.cs:220), the only one that un-rotates the copy, skips linked paragraph text and takes the shop's key character. Panels spacing and the plot lettering box therefore always use "H" and can disagree with Set cap height for rotated text or a shop that changed the key character.

**Fix:** Add a TextGeometry helper that measures the copy in place (not rotated) and returns both baseline and height, with the key character and the linked-text skip as options. Then use it from PanelsText and PlotMarks. Switching from 'H' to the shop key character changes results, so confirm that with the owner.

### 47. make-setup.ps1 reads fonts from a MemorialDESIGNER folder by default
Low · Small · fix risk Low · no visible change · [tools/make-setup.ps1:29](../tools/make-setup.ps1:29)

**Problem:** `$MlcFonts = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'MemorialDESIGNER\Monument Fonts\MLC57'` and then copies its .ttf/.otf and license files into dist\DeepCarve\Fonts\MLC. docs\Fonts.md documents this as read only, but it sits oddly beside make-workspace.ps1 line 69-70 ("reading the MemorialDESIGNER add-on folders, which this project never reads") and the product rule that DeepCarve stays out of MemorialDESIGNER folders (LocalFiles and SettingsBridge refuse any path containing that word). A build on a PC without that folder silently ships a setup without fonts (only a Write-Warning). The folder itself was not opened for this review.

**Fix:** Make the build fail when no fonts are found, unless a new -NoFonts switch is given. Move the default source to a DeepCarve-owned folder (for example Documents\DeepCarve\Fonts\MLC) only after the owner has copied the fonts there and agreed; until then require -MlcFonts explicitly rather than silently reading the MemorialDESIGNER path. Update docs\Fonts.md to match.

## C. Words and help text (12)

### 10. Messages say "artboard", name a removed button and point users at a developer script
Medium · Small · fix risk Low · visible change · [src/DeepCarveForCorel/Workspace/DeepCarveCommands.cs:146](../src/DeepCarveForCorel/Workspace/DeepCarveCommands.cs:146)

**Problem:** Help (ui\help\orders.md) calls it the order's "drawing" throughout, but host messages say: "Save artboard saves an order's artboard. This document is not one: use File > Save.", "The artboard was not saved: DeepCarve was busy. Press Save artboard again." (the Save artboard toolbar button was removed on 2026-12-03 per the page's own change list), "The order's artboard could not be brought to the front." (ArtboardService.cs:193) and "This drawing is not an order's artboard ... Open the order's artboard from the DeepCarve docker" (ProofInfoBar.cs:430). Line 205 tells a shop user: "Close CorelDRAW, run tools\\make-workspace.ps1, then start CorelDRAW again" (they only have DeepCarveSetup.exe). Also "e-mail" (proofs.md:52) vs "email" (proofs.md:45, orders.md:43), and "Unknown action '...'" can reach the page as an error.

**Fix:** Remove SaveNow and the "save" branches in Run, PageReady and Shown instead of rewording them; ArtboardService.SaveActive goes with them if it has no other caller. Reword the rest to "order drawing" (ArtboardService:193, ProofInfoBar:430). Change the workspace message to "Run DeepCarve Setup again with 'Also add the DeepCarve workspace' ticked". Use one spelling, "email". Leave internal log text and the bridge action name openArtboard unchanged, because ui JS calls it by string.

### 19. Mixed words and spellings in what the user reads (grey/gray, Centre, RFQ, artboard, where to sign in)
Medium · Small · fix risk Medium · visible change · [ui/shapebuilder/sb-app.js:2323](../ui/shapebuilder/sb-app.js:2323)

**Problem:** US spelling: the field label is `row('Centre X, Y', ...)` at lines 2323 and 3732, and the granite descriptions shown as tooltips use "grey" 87 times as an ordinary word ("Light to medium grey with fine, even grain", family label 'Grey') while the add-on's own messages say "shown in gray". Status words: the same state is "Request for quote" (lines 156-159, 448, 2653, 2977), "Request for Quote" (2045, help) and a pill reading `text:'RFQ'` (2486) - an abbreviation, not shop words. The drawing is "the artboard" 9 times in sb-corel.js ("The stone on the artboard matches this design") but "the drawing" / "the page in front" / "in CorelDRAW" in the buttons and tooltips beside it ("Replace ... in the drawing", "Put in CorelDRAW"). Where to sign in is told four ways: "sign in to DeepCarve on the Settings page" (sb-corel.js 603), "Sign in from the DeepCarve docker (Settings > DeepCarve account)" (SbPricing.SignedOut), "Sizes need a DeepCarve sign-in.", "Sign in to DeepCarve for slab sizes." Also askYes gives the confirm button `class:'danger'` (red) even when it says "Open", and unexpected failures show raw exception text (`"This did not work: " + inner.Message`, ShapeBuilderDocker 417).

**Fix:** Change only displayed strings. The granite family value 'Grey' (third field of the granite table) may be used as a filter or grouping key, or saved in settings, so map it to a 'Gray' label at display time instead of changing the data value. Keep quarry trade names such as Georgia Grey and Barre Grey. Keep the red button for the 'Open ... changes will be lost' confirm, and use a normal button for the non-destructive 'Open in its place' one. Before changing 'Request for quote' strings, check that no code compares them.

### 42. proofs.md and getting-started.md describe controls the pages do not have
Medium · Small · fix risk Low · no visible change · [ui/help/proofs.md:38](../ui/help/proofs.md:38)

**Problem:** proofs.md, 'The Proofs tab': "Lists every saved proof with ... **Place in drawing** and **Show in folder**. **Print** (on a saved proof, and on the confirm screen)". renderProofList() only draws order ID, version, format tag, upload state, file name and a meta line; clicking the row opens the order. Place in drawing / Show in folder exist only on the order's Saved proofs rows (fileRow), and there is no Print on a saved proof anywhere (only pPrint/sPrint on the confirm and preview screens). proofs.md 34: "A proof made for a SAMPLE order ... is marked Sample" but upText() shows "Saved, not uploaded" with the reason "Saved for a sample order: it cannot be uploaded to DeepCarve."; no Sample mark is drawn. getting-started.md 18: the Tools docker has tabs "Granite, Panels, Lettering, Shapes, Plot, and Help" but tools.html has Granite, Finishes & colors, Panels, Lettering, Plot, Help (no Shapes tab; its comment says Shapes has its own docker). Cross-area note: ui/tools/shapes.js (278 lines) is not loaded by tools.html and looks orphaned.

**Fix:** Fix the help text as proposed (getting-started.md should list 'Finishes & colors' too). Before deleting tools/shapes.js, check src/DeepCarveForCorel/Tools/Shapes/ShapeBuilderPanel.cs: its comment still names ui\tools\shapes.js as the 'shapes' panel. Confirm that panel is no longer registered or routed (ToolsDocker 'shapes'), and leave the deletion to the tools-area owner.

### 43. Screens and help name Settings sections that no longer exist
Medium · Small · fix risk Low · visible change · [ui/help/time-tracker.md:60](../ui/help/time-tracker.md:60)

**Problem:** The Settings docker's sections come from Tools\SettingSections.cs: "Shop & folders", "Files & storage", ..., "Proofs & time" (Time tracker is only a sub-heading there). Stale references: time-tracker.md "[Settings](#settings) > **Time tracker**"; app.js 278 tooltip "set on the Settings page under Time tracker"; app.js 415 "turn it on in Settings > Proofs" (and that setting is not on the docker's own Settings page at all, it is in the DeepCarve Settings docker); orders.md 28 "the Orders folder follows the DeepCarve folder setting in Settings under Plot" while settings.md puts the folders under Shop & folders. tools.html's cog title says "Settings (opens in the DeepCarve docker)" and tools/core.js notes "Settings are open in the DeepCarve docker.", but DeepCarveCommands.cs routes "settings" to the separate DeepCarve Settings docker, as settings.md says. Also the Tools tab's "Tool presets" link sends section "tools", which settings.js ALIAS maps to `tools: "lettering"`, so it always opens Lettering.

**Fix:** For the Tool presets link, send no section (or an empty one) to openSettingsDocker. Do not remove the 'tools' entry from settings.js ALIAS: older commands such as settings:tools may still rely on it. Fix the ToolsDocker.cs 102 comment too.

### 71. Same granite actions carry different names in the Granite tab and the Granite drop-down; grays shown as K-numbers in some places and % gray in others
Low · Small · fix risk Low · visible change · [ui/tools/fills.js:56](../ui/tools/fills.js:56)

**Problem:** Tab buttons vs drop-down captions for the same action: 'To grayscale' vs "Turn granite to gray"; 'Bring back' vs "Bring granite back"; 'Which granite?' (and 'Which finish?' in finishes.js, same 'which' action) vs "Which granite is this?"; 'Forget' vs "Forget granite on selection"; 'Add a granite…' vs "Add granite to library…". The drop-down section is "Gray design", the tab section is 'This drawing', the save prompt says "Save grayscale". Grays: fills.js tip 'K50 Starburst, K40 Sawn, K30 Polished, K20 Rock Pitch, K10 Steeled. Black lettering (K100)', FillsActions.cs:127 "finish grays K10 to K50; black lettering (K100)", FillsActions.cs:238 `" (K" + tag.K + ")"`, while finishes.js shows `f.k + '% gray'` and LinesTools says "Steeled (10% gray)". Keys hints also differ by group: "Hold Ctrl to type a new width first." (Lines, Arrange) vs "Ctrl: change the band width." (Lettering, Extras). Lines messages say "bitmap" ("select a bitmap, artistic media strokes") where other tools say "picture".

**Fix:** Change only text, not ids or bridge action strings: the fills.js run() actions 'grey', 'restore', 'which', 'forget' and tool ids like fills.to-grey must stay. Update the help articles (granite.md, paints-finishes.md) and the Help changelog wording that name these buttons in the same pass. Check with the owner before replacing K-numbers, since the shop may think in K values.

### 72. Tool tips hard-code setting defaults that the shop can change
Low · Small · fix risk Low · visible change · [src/DeepCarveForCorel/Tools/Lines/LinesTools.cs:29](../src/DeepCarveForCorel/Tools/Lines/LinesTools.cs:29)

**Problem:** Tips state the number as fact: "so its strokes match the saved width (0.08 in)", "Grows the selected shapes outward by the saved amount (0.015 in)", "Curves move no more than the saved amount (0.003 in)", "smaller than the saved size (0.1 in)"; ExtrasTools.cs "(0.08 in to start with)". Each value is a SettingDef (e.g. `Setting("lines.stencil", ..., 0.08, 0.005, 2)`) and Ctrl-click changes it, after which the tip shows the wrong number. Two neighbours already use safe wording ("0.01 in to start with; change it in Settings"). For Check for blastable lines the Settings page default is 0.08 but the value really used until it is saved is the stencil width (`ToolSettings.Number(MinKey, ToolSettings.Number("lines.stencil", 0.08))`), so the Settings page can show a number that is not the one in force.

**Fix:** Simplest safe change: reword the tips to the existing safe pattern ('(0.08 in to start with; change it in Settings)') instead of building them at list time. The tool list may be cached at catalog load, so a tip built then would go stale too. Leave the blast-min Settings display as is, or show the effective value only if the Settings page supports a computed default.

### 74. Tooltips state fixed folders and sizes that are settings, and leave out two key shortcuts
Low · Small · fix risk Low · visible change · [src/DeepCarveForCorel/Tools/Plot/PlotTools.cs:54](../src/DeepCarveForCorel/Tools/Plot/PlotTools.cs:54)

**Problem:** plot.ai / plot.plt / plot.picture / plot.exports-folder tips say "in Documents\\DeepCarve\\Exports\\AI" etc. although the Exports folder is a setting (only the PDF tip adds "unless changed"). Tips say "1920 pixels wide" and "scaled to fit 10 × 8 in" though both are settings. plot.page runs `MakePage(a.Ctrl)` (Ctrl adds die marks) with no Keys text. TextTools.Frosted: `if (a.Shift) { Shadow(a); return; }` is not in its Keys text ("Hold Ctrl to change the band width first."). text.cap-height tip says "its capital H is exactly the height you choose" but the measured letter is the key character setting.

**Fix:** Fix only the folder wording, the missing Keys lines and the cap-height wording. The size tips need no change.

### 75. Messages still use old names (stone shape builder, plot panel, Untag) and one UK spelling
Low · Small · fix risk Low · visible change · [src/DeepCarveForCorel/Tools/Pieces/Pieces.cs:767](../src/DeepCarveForCorel/Tools/Pieces/Pieces.cs:767)

**Problem:** Pieces.cs:767: "A piece is a part of a stone from the stone shape builder, ..." and ShapesTools.cs:83 setting help: "A new stone from the stone builder is placed this far right..."; the product name everywhere else is Shape Builder. PlotPage.cs:43: "Everything selected is tagged to leave off the plot page. Untag it on the plot panel first." but the button is 'Put back' on the Plot tab. ShapesEffects.cs:143 names the shape `"Arc centre"` (shows in Object Manager; US spelling rule). Same old name in other areas: FillsPerPiece.cs:213, Extras/MdStone.cs:49/82/125 ("open Stone shape builder with it selected": no such entry), ExtrasTools.cs:37.

**Fix:** Before renaming the 'Arc centre' shape, check whether any code finds the mark by that name (grep for 'Arc centre').

### 82. Same tool has different names on the toolbar and on the Tools docker tab
Low · Small · fix risk Low · visible change · [src/DeepCarveForCorel/Tools/Panels/PanelsTools.cs:86](../src/DeepCarveForCorel/Tools/Panels/PanelsTools.cs:86)

**Problem:** Toolbar captions vs ui/tools/panels.js buttons for the same tool id: "Space evenly between 2 clicks" vs 'Spread between two clicks'; "Split text into lines" vs 'Split text into single lines' (undo step: "Split text into single lines"); "Check panel proportions" vs 'Check proportions'; "Set panel kind…" vs 'Set panel kind'; "Swap polished and steeled: this piece only" vs 'Swap: this piece'. Plot: toolbar "Make plot page" vs tab 'Create plot page'. The Panels tab also has two unexplained buttons labelled only 'F' and 'E' (panels.js:123).

**Fix:** Make the captions match. Reading captions from the ToolDef at run time adds a call before the tab is built, so hard-coding the matching captions is simpler. F/E can keep their short labels because they have tooltips; only rename them if the owner wants.

### 86. Piece / item and size wording differ between screens
Low · Small · fix risk Low · visible change · [ui/app.js:884](../ui/app.js:884)

**Problem:** The same thing is called a piece and an item: the order shows "Pieces (3)", "Tick the one piece...", "One proof per piece", but the filter says "Item type" / "All item types", the summary says "2 item types", the checkbox aria-label is "Item 1", the proof sheet table header is "Item" next to "Piece", and saved names use "-item1". Sizes are written three ways: detail rows `join(" × ")` + " in", sizeOf() `join("×")` with no spaces or unit (confirm screen), and the sheet's "Size (in)" column with spaces. The view button is titled "Group and sort" while its popover heading is "Tabs" with "By status / By organization / No tabs". Account text is "Not signed in." in index.html but "Signed out: the orders shown are samples" once app.js fills it. The ellipsis is typed both as a literal … and as ….

**Fix:** Change only on-screen words. Keep the '-item1' suffix in saved file names (built by the host too, and existing files and proofs.json records use it), and keep the 'types' filter key in localStorage. On the proof sheet, rename the 'Item' column to '#' or 'No.' rather than 'Piece', to avoid two 'Piece' columns.

### 54. Session comment says cookies are never written to disk, but WebView2 keeps them on disk
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Connection/DeepCarveSession.cs:52](../src/DeepCarveForCorel/Connection/DeepCarveSession.cs:52)

**Problem:** Class summary: "The access token and the cookies are held in memory only: they are never written to disk or to the log". The token claim holds (`private string _token; // memory only`, no Log.Write of it). The cookie claim does not: the session cookie lives in the WebView2 user-data folder (`%LOCALAPPDATA%\DeepCarveForCorel\WebView2`, DockerUI.cs:98 "keeps the DeepCarve sign-in between runs"), and that same folder is shared by the Settings, Tools and Shape Builder dockers. Anyone with the Windows profile can reuse the sign-in. That is the design, but the comment and README ("held in memory only") overstate it. Also `ParseSession` sets `expiresUtc = DateTime.MaxValue` when DeepCarve sends no "expires", so KeepWhileValid then keeps a token for the whole CorelDRAW session after the cookie can no longer be read.

**Fix:** Change only the class comment: the token is memory only, and the sign-in cookie is kept by the WebView2 browser data until Sign out (the cookie values read here are not stored by this class). Leave the README as is. Cap a missing expiry at, for example, one hour from now in ParseSession. A 401 already triggers a re-read, so this only bounds the offline case. Splitting user-data folders would change sign-in sharing between dockers and needs the owner's OK.

### 81. Comments describe things that are gone or moved
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/ToolCatalog.cs:40](../src/DeepCarveForCorel/Tools/ToolCatalog.cs:40)

**Problem:** ToolCatalog.cs:40 SettingDef: "shown on the Settings panel of the DeepCarve Tools docker" (settings are in their own Settings docker). DocumentEvents.cs ToolFinished: "which ToolKit.Run should call when it ends" (it does). ShapesTools.cs:17: "the stone builder is the Shapes tab of the DeepCarve Tools docker" (retired). ToolsDocker.cs:25 and :287 name ToolPanels.Call as the Settings page's route (unused). PanelsTools.cs:34 says panels.swap-finish-inside is "for the docker's button" but panels.js uses 'panels.swap-finish'. plot.js/PlotOptions keep the key `Optimise` and `colours` variables next to US-spelled UI text.

**Fix:** Correct or delete these comments when the related dead code is removed.

## D. Remove dead code (no visible change) (21)

### 3. app.js still carries the whole old design-tool Settings page (unreachable since the Settings docker)
High · Medium · fix risk Medium · no visible change · [ui/app.js:1849](../ui/app.js:1849)

**Problem:** showSettings() now does `$("setShop").hidden = true` with the comment "the design tool settings, shop folder and granite library are in the DeepCarve Settings docker now" and never calls loadToolSettings(). loadToolSettings is only called from saveShopFolder, pushShop and graniteAct, which need the hidden #setShop section or rows inside #setTools that are never drawn. So roughly lines 1828-2122 are unreachable: GROUP_INTRO, GRANITE_SWITCH, keepPlotFiles, loadToolSettings, renderToolSettings, SHOP_TAG, fillShop, shopError, shopOk, saveShopFolder, pushShop, graniteRows, fmtNum, same, defaultOf, settingRow, isDefaultValue, settingDef, flashOk, rowError, showValue, saveToolSetting, resetToolSetting, graniteAct, graniteSwitch, plus setWant/SEC_ALIAS/findSection 'tools' handling, the #setBody click/change/keydown branches for data-ts / data-gact / shopClear / shopPush, and the toolSettings.*/granite.* half of mockSettings(). The same functions exist, newer, in ui/settings.js (settingRow, defaultOf, saveShopFolder, pushShop, graniteRows, GRANITE_SWITCH, SHOP_TAG are near copies), so the two copies will drift. index.html keeps the matching dead markup: `<section ... id="setShop">` (lines 288-312), `<div id="setTools"></div>` and comments that still say "drawn by app.js (renderToolSettings)" and "the ONE settings page of DeepCarve (... granite library and every design tool preset)".

**Fix:** Do the deletion, but keep what the docker's own page still uses: SEC_ALIAS entries for account/drawings/window/plotfiles (drop only the 'tools'/granite/lettering handling in findSection), openSection/foldSection/applyFolds/filterSettings/sectionEl, and the static #setRules 'Plot files per piece' section (it currently gets moved by keepPlotFiles/renderToolSettings, so check it still shows in place after #setTools is removed). Also remove the shopNote/shopError calls in showSettings and the setShop test in filterSettings. Rebuild dist\DeepCarve\ui instead of editing that copy. Then smoke-test Settings in the browser preview and in ?app=files (account, drawings, window/files, plot file rules, 'Open settings' link).

### 5. Design review-status code can never run: designs are always null
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Connection/SessionBridgeClient.cs:129](../src/DeepCarveForCorel/Connection/SessionBridgeClient.cs:129)

**Problem:** RealOrdersAsync has `List<JObject> designs = null; bool designsRead = true;` followed by `if (designsRead) {...} else _orders = null;` (dead else) and the comment "a list read without its designs is not kept". With designs always null, DeepCarveMapper.IndexDesigns always returns an empty index, so DesignIndex (ById, ByNumber, TargetById, TargetByNumber, TargetFor, StatusFor, DeepCarveMapper.cs:105-170) and every non-Draft branch of MapStatus are unreachable: every real order maps to "Draft". `DesignPageSize = 10` (line 29) is unused, and ReadPageAsync has a leftover bare `{ ... }` block (line 195) from a removed loop.

**Fix:** Remove designsRead and the dead else, DesignPageSize and the stray braces. In MapOrder, set designId = hasDesign ? designId : null directly (this matches what TargetFor does on an empty index) and Status = Draft. Then drop DesignIndex, IndexDesigns and the designs parameter. Keep MapStatus or move it beside the docs, since it records the known reviewStatus mapping that is needed if the design list comes back.

### 14. Local price-book code left in sb-app.js; one path saves to a store the add-on refuses and hides the error
Medium · Medium · fix risk Medium · no visible change · [ui/shapebuilder/sb-app.js:2361](../ui/shapebuilder/sb-app.js:2361)

**Problem:** DeepCarve is the only price book (comment at line 235: "No rates are kept here"), and `DEF_BOOK` is all empty tables. Still left: `S.books`, `BOOK_ID`, `books()`, `book()` (lines 362, 466-468), `editBook(mut)` (2361) and `grid(rows,cols,get,set)` (2368). `grid(` appears once in the file (its definition), so `editBook` is unreachable too. `editBook` does `storeSet('books',b.id,b).catch(()=>{})`, while SbStore.Coll throws for exactly that collection: `if (c == "books") throw new ToolStop("Prices come from DeepCarve only...")` - the error is swallowed. Live code still consults the empty book: line 2220-2221 `const r=(book().corners||{})[t.group]||{}; if(t.nodes&&memberRate(book(),...)==null&&r[c.finish]==null){const f=[...].find(x=>r[x]!=null||memberRate(...)!=null);if(f)c.finish=f;}` can never find a rate, so it is a no-op, and priceAll starts with `const bk=book()`.

**Fix:** Two steps. Step 1, low risk: delete editBook, grid, bookTimer, S.books, BOOK_ID and books(), and make `book = () => DEF_BOOK` so priceAll is unchanged. Step 2, separately and with price checks before and after: remove the 2220-2221 fallback and the local-rate lookups in priceAll. Dropping the 'books' special case from SbStore.Coll is optional; without it the generic "There is no store called" ToolStop still fires.

### 16. Old pricing calls in SbPricing are never called (sbPrices / sbItemTypes / sbSizes)
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/ShapeBuilder/SbPricing.cs:155](../src/DeepCarveForCorel/ShapeBuilder/SbPricing.cs:155)

**Problem:** `PricesAsync` (line 155), `ItemTypesAsync` (168) and `SizesAsync` (200) are documented as the old "sbPrices", "sbItemTypes", "sbSizes" actions. SbHost.Call only routes `sizes` -> SizesBridgeAsync, `pricing` -> PricingBridgeAsync, `sendQuote` -> SendQuoteAsync; a grep of src, ui, tools and docs finds no other caller (only docs\ShapeBuilder_Port_Plan.md mentions sbPrices). With them go the private `Unavailable(...)` helper, the hard-coded `unmapped = new[] { "benchLegs", ... }` list, and the `Paths` entries "config" and "adjustment-types" (reachable only through PricesAsync). About 100 lines that duplicate the item-type field-name lists and the Price Matrix loop of the live bridge methods, so a fix to one copy silently misses the other.

**Fix:** Delete as proposed, but keep the Paths entries item-types, stones, finish-rates and services, and keep LastSizesKey if SizesBridgeAsync uses it (check before deleting). Run tools\check-build.ps1 afterwards.

### 17. sendQuote and importGranites are still served by the host but the page never calls them
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/ShapeBuilder/SbHost.cs:39](../src/DeepCarveForCorel/ShapeBuilder/SbHost.cs:39)

**Problem:** The page's only SBHost.call actions are hello, store.list/set/del, granites, fills, insert, readSelection, sizes, pricing, facesToPages, saveDesignedFaces, linkFaces, facePages, saveFile (grep of sb-app.js and sb-corel.js). sb-corel.js line 120 says "The Quote panel ... is not part of the docker any more" and docs\ShapeBuilder_Bridge.md 10.2 says "`sendQuote` (3.8) is no longer called". Yet SbHost still has `case "sendQuote"` and `case "importGranites"`, and SbPricing.SendQuoteAsync (lines 618-653) is the one piece of Shape Builder code that writes to production DeepCarve (`Client.AddOrderNoteAsync(order, text)`) and drops `Quote yyyy-MM-dd HHmm.json` files into order folders. The SbHost class summary still claims the action list is "exactly as docs\ShapeBuilder_Bridge.md section 3 lists them". Unreachable write paths to production are a liability if anything ever posts that action by mistake.

**Fix:** Remove both cases and SendQuoteAsync; keep SbGranites.Import and ImportFromTool. Update the SbHost summary and Bridge 3.8. Mark the Round3_Questions sendQuote items as resolved (removed) so the owner question does not stay open against code that no longer exists.

### 27. ProofPreflight keeps ~80 lines of unused reflection lookup and a stale header
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Extras/ProofPreflight.cs:87](../src/DeepCarveForCorel/Tools/Extras/ProofPreflight.cs:87)

**Problem:** Check() now calls the checks directly ("both are built in now: called directly": `PanelsCheck.Messages(shapes)`, `LetteringCheck.Check(shapes, forPlot)`). The by-name machinery below it is never called: `private static IEnumerable<string> Other(string typeName, ...)`, `Sentence(object x)`, `Lookup(string typeName)` and the `Found` dictionary (grep finds only the declarations and their calls to each other). The class summary still says the panel and lettering checks are "found by name so this compiles with or without them", and `using System.Reflection; using System.Collections;` are only needed by the dead part.

**Fix:** Delete Other, Sentence, Lookup, Found and the two usings; rewrite the summary to say the checks are called directly.

### 33. Retired stone builder tab is still shipped: panel class, page script, build and preview code, CSS
Medium · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/Tools/Shapes/ShapeBuilderPanel.cs:18](../src/DeepCarveForCorel/Tools/Shapes/ShapeBuilderPanel.cs:18)

**Problem:** The Shapes tab is retired (ToolsDocker.Show: `if (panel == "shapes") { ShapeBuilder.ShapeBuilderDocker.Show("edit"); return; }`; core.js does the same; ui/tools.html has no Shapes tab and does not load tools/shapes.js). Still present: ShapeBuilderPanel (Name => "shapes", registered in ToolPanels.All) whose load/update/create/cancel actions no page calls; ui/tools/shapes.js (278 lines, never loaded); ShapesBuilder.Build and ShapesPreview.Draw (only callers are ShapeBuilderPanel lines 55 and 75); the `.shapes-banner/.shapes-field/.shapes-lock/.shapes-pair/.shapes-pic/.shapes-size/.shapes-step/.shapes-tops` rules in ui/tools/tools.css (plus unused `.tset-group`, `.fills-greys`, `.tok`). ShapesTools.cs line 17 still says "the stone builder is the Shapes tab of the DeepCarve Tools docker". Cross-area: Tools/Extras/MdStone.cs still calls ToolsDocker.Show("shapes") and writes the old builder's tag format, relying on the redirect.

**Fix:** Before deleting any ShapesStone, ShapesBuilder or ShapesPreview member, grep each one on its own (Pieces, PieceSurvey, MdStone, FillsPerPiece and SbHost read the old builder's tags and preview layer). Keep the 'shapes' redirect in ToolsDocker.Show and the core.js alias, because saved links and toolbars may still use them. Only change MdStone's call to ShapeBuilderDocker.Show("edit") if the behavior stays the same. Note that src/DeepCarveSetup/payload.zip also contains shapes.js and needs rebuilding.

### 34. Old settings-tab actions, ToolPanels.Call and ToolSettings.Describe have no callers; tool buttons run through the leftover 'settings' panel
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/ToolsDocker.cs:289](../src/DeepCarveForCorel/Tools/ToolsDocker.cs:289)

**Problem:** SettingsPanel handles "list", "set", "reset", "tools" and "run". Only "run" is used (ui/tools/lettering.js:98 and panels.js:217: `act(b, 'settings', 'run', { id })`). ToolPanels.Call (line 58) has no caller anywhere in src, although two doc comments say "the main DeepCarve docker's Settings page calls them through ToolPanels.Call" (the Settings page uses Docker/SettingsBridge.cs instead). ToolSettings.Describe() (ToolSettings.cs:218) is used only by the dead "list" action. The dead "reset" also writes the default number instead of clearing the value, unlike the real Settings page. The `tool(caption, id, title)` helper is copy-pasted in lettering.js:97 and panels.js:216.

**Fix:** Keep the 'settings'/'run' route working, or move both JS callers in the same change. Keep ToolPanels.Find, because SettingsBridge (fills) and ShapeBuilderDocker use it.

### 39. Leftover collapsible-group code reads S.collapsed, which does not exist
Medium · Small · fix risk Low · no visible change · [ui/app.js:2369](../ui/app.js:2369)

**Problem:** The change log says collapsible group headers were removed, but the code is still there: `function toggleGroup(key, open) { var isOpen = !S.collapsed[key]; ...`, the outlet click branch `closest(e.target, ".group")`, the ArrowLeft/ArrowRight `isGroup` branches, `focusables()` querying `.row, .group`, and the unused `GROUP_CHUNK = 50`. S is declared without a `collapsed` field and restore() does not load one, so toggleGroup would throw 'Cannot read properties of undefined' if any `.group` element were ever rendered. No code creates a `.group` element today, so it is dead, not live. app.css keeps the matching unused rules (`.group`, `.group .g-label`, `.group .g-count`, lines 152-160) plus `.proof-row` (349-351) and `.set-group` (462), none of which any JS or HTML uses.

**Fix:** When removing .proof-row, keep the shared selector half `.proof-item .l1 { display:flex; ... }` on line 349 (it is used by the Proofs/Plot lists). Change focusables() to query '.row' only rather than deleting it. app.css is also loaded by settings.html and tools.html; a search found no use there either.

### 46. IDeepCarveClient still carries never-called stubs and a stale STUB comment
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Connection/IDeepCarveClient.cs:49](../src/DeepCarveForCorel/Connection/IDeepCarveClient.cs:49)

**Problem:** `UploadProofAsync(ProofUpload ...)` (implemented as `return Task.CompletedTask; // Not used`), `GetPlotQueueAsync`, `AdvancePlotItemAsync`, `PollCommandsAsync`, and the classes `ProofUpload` and `DeepCarveCommand` have no caller anywhere in src (grep). `AddOrderNoteAsync` is documented as "STUB until the DeepCarve order-note endpoint is known" but SessionBridgeClient implements it for real. Related leftovers: `// TODO (later phases): plotQueue, advancePlot ...` in WebBridge.cs:339, `LineItem.PlotFilesRequired` and `OrderSummary.Inscription` are never filled by the mapper, `ProofRevisions.RevisionCount` / `RevisionAt` and `SettingsDocker.Visible` have no callers.

**Fix:** Remove the four unused interface members and their SessionBridgeClient bodies, ProofUpload, DeepCarveCommand, the TODO, ProofRevisions.RevisionCount/RevisionAt and SettingsDocker.Visible. Fix the AddOrderNoteAsync summary. Keep LineItem.PlotFilesRequired and OrderSummary.Inscription: the sample orders and ui\app.js use both.

### 49. Setup still unpacks icons for a script parameter that is no longer used
Low · Small · fix risk Low · no visible change · [src/DeepCarveSetup/Program.cs:161](../src/DeepCarveSetup/Program.cs:161)

**Problem:** Installer.MakeWorkspace does `var icons = Path.Combine(temp, "icons"); Extract(AddonFolder + "/icons/", icons);` and passes `-IconDir "<icons>"` to make-workspace.ps1, whose header says `-IconDir (no longer used)` and whose body never reads $IconDir. The script also still deletes icons of the retired toolbar and removes a menu "earlier versions of this script added" on every run, and keeps a new timestamped `DeepCarve.cdws.<date>.bak` on every -Update (setup runs -Update at every install), which pile up in the user's workspace folder.

**Fix:** Remove the icons Extract and the -IconDir argument from Setup. Keep the [string]$IconDir parameter in make-workspace.ps1 for a while, ignored, so an older caller passing it does not fail. Prune workspace backups to the newest two. Leave the retired-toolbar cleanup as is.

### 57. DeepCarve Files references a Windows PDF package nothing uses
Low · Small · fix risk Low · no visible change · [src/DeepCarveFiles/DeepCarveFiles.csproj:31](../src/DeepCarveFiles/DeepCarveFiles.csproj:31)

**Problem:** `<PackageReference Include="Microsoft.Windows.SDK.Contracts" Version="10.0.19041.2" />` with the comment "Windows' own PDF reader (Windows.Data.Pdf): page 1 of a PDF proof as the picture DeepCarve takes". No source file in src uses Windows.Data or Windows.Storage any more (grep): proofs now go up as the saved file. The only trace is `name.EndsWith(".upload.png") // the picture once uploaded for a PDF proof (older proofs)` in Program.cs:685. LocalFiles.Expected / DownloadAsync still carry the ".png under the proof's own name" path for those older proofs.

**Fix:** Remove the PackageReference and its comment. Then build DeepCarve Files (check-build.ps1 does not build it) to confirm nothing used WindowsRuntime extension methods. Keep the .upload.png filter.

### 59. Page-side leftovers: window.SBPage, ST.hello, quote lines sent and thrown away, approval status
Low · Small · fix risk Low · no visible change · [ui/shapebuilder/sb-corel.js:680](../ui/shapebuilder/sb-corel.js:680)

**Problem:** (1) `window.SBPage = { open, state() ... }` is "for the add-on (Bridge 9)", but no C# file calls ExecuteScript or mentions SBPage (grep of src): the host uses the `edit` event instead. (2) `ST.hello = true` (line 664) is set and never read. (3) `insert` sends `quote: { lines: q.lines.map(...), total, ... }` (line 516) but SbDraw.Keep stores only `total, requestForQuote, priceBook, signedIn`; every line is serialized and discarded on each Put/Update. (4) The approval step is gone ("no approval step for new shapes") yet SbStore.List/Set force `data["status"] = "approved"`, decodeType/encodeType carry `status:'approved'`, and latestCustom still filters `if(!all&&t.status!=='approved')return;` (sb-app.js 425) - a test that can never fail; the section title still says "browse, filter, upload, approve, version".

**Fix:** Remove SBPage (and Bridge section 9), ST.hello, the quote lines in insert, and the client-side approved filter. Keep SbStore.Set writing status='approved' and List's default, for compatibility: the shared folder may be read by older add-on versions on other PCs that still filter on status. Keep decodeType tolerant of the field.

### 60. Unused granite list code in SbGranites (List, Finishes)
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/ShapeBuilder/SbGranites.cs:51](../src/DeepCarveForCorel/ShapeBuilder/SbGranites.cs:51)

**Problem:** `public static List<object> List()` (line 51) and `public static List<string> Finishes(Granite g)` (76) have no callers anywhere in src (the page uses `BridgeList()`; grep for `SbGranites.List(`/`SbGranites.Finishes(` finds nothing, and inside the file only List calls Finishes). The class summary still says "<see cref=\"List\"/> offers the Gemstone one". In the same vein: SbHost.OrderNow is declared `OrderNow(bool unused)` and every caller passes `false`; OrderInfo.line is always null; `using System.Linq` in SbHost.cs is unused.

**Fix:** As proposed. Note that `family` is also always null, so the page's tooltip from it is always empty: either fill it or drop it with `line`. Remove `using System.Linq` only if tools\check-build.ps1 still builds.

### 64. Unreachable Ctrl branch in Each object on own layer
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Arrange/ArrangeLayers.cs:16](../src/DeepCarveForCorel/Tools/Arrange/ArrangeLayers.cs:16)

**Problem:** ArrangeLayers.ToLayers starts with `if (a.Ctrl) { Merge(); return; }` and its summary says "(Ctrl: merge all layers instead)", but the only caller strips the keys: ArrangeTools.cs:56 `a => ArrangeLayers.ToLayers(new ToolArgs { Values = a.Values })`, and the tool has no Keys hint. Merge has its own menu entry (macros.layers-merge).

**Fix:** Drop the Ctrl branch and the ToolArgs parameter (call `ArrangeLayers.ToLayers()`), and fix the summary.

### 65. Three unused methods
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Fills/FillsFinishes.cs:247](../src/DeepCarveForCorel/Tools/Fills/FillsFinishes.cs:247)

**Problem:** Each name appears exactly once across src, ui and tools (declaration only): `public static void EnsureAll()` in Fills/FillsFinishes.cs:247 ("for a docker that shows them" - no docker calls it), `internal static List<string> InstalledMlc()` in Lettering/LetteringFonts.cs:217 ("for the editor tools' lists"), and `internal static LetterRole? TaggedRoleIn(IEnumerable<Shape> shapes)` in Lettering/LetteringRoles.cs:396 ("For the Panels tools" - Panels never calls it).

**Fix:** Delete EnsureAll and InstalledMlc. Ask the owner about TaggedRoleIn first, because its comment describes a planned Panels feature (panel kind from lettering). If that feature is not wanted, delete it too.

### 68. Edit font sets and Edit font groups are the same method twice
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Lettering/LetteringTools.cs:263](../src/DeepCarveForCorel/Tools/Lettering/LetteringTools.cs:263)

**Problem:** EditFontSets and EditFontGroups differ only in the file getter and one word of the message; both end with `try { Process.Start("notepad.exe", "\"" + file + "\""); } catch (Exception ex) { throw new ToolStop("The file could not be opened: " + ex.Message + "\n\n" + file); }`. The shop is asked to hand-edit JSON in Notepad, and the tips show the raw path and file name ("Documents\\DeepCarve\\Lettering\\font-sets.json"), which is not plain shop wording.

**Fix:** One `OpenShopFile(Func<string> file, string what)` helper used by both tools. Longer term, a small form for font sets instead of Notepad.

### 70. Leftover "stain" action in the Granite panel bridge has no caller
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Fills/FillsPanel.cs:101](../src/DeepCarveForCorel/Tools/Fills/FillsPanel.cs:101)

**Problem:** `case "stain":` is commented "the old stain buttons (pages from before 2026-12-05)". The pages ship with the add-on, and neither ui/tools/fills.js nor finishes.js sends 'stain' any more (grep for 'stain' in ui/*.js finds only comments). Reading old stain tags in drawings (FillsOldStains, used by FillsGranite/FillsActions) is still needed; only this panel action is dead.

**Fix:** Remove only the case "stain" block in FillsPanel.Handle. Keep FillsOldStains, the Stain JSON field in FillsGranite and the 'stain' text match in FillsLibrary. If WebView2 could keep showing a cached pre-2026-12-05 page, an old stain button would get the generic unknown-action error instead of the friendly message. That is acceptable.

### 83. PlotExport.PdfSettings dialog is never opened
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Plot/PlotExport.cs:56](../src/DeepCarveForCorel/Tools/Plot/PlotExport.cs:56)

**Problem:** `public static bool PdfSettings()` (a 7-field form that saves seven settings) has no caller. PlotTools.cs says "(no \"PDF settings…\" entry: the PDF choices are on the one Settings page, Plot section)" and help/plot-tools.md says "there is no separate PDF settings window". The class comment also still says "unless set in Folder locations".

**Fix:** Delete PdfSettings() and update the class comment.

### 87. Small dead bits: unused helpers, unused action, unread state, stray argument
Low · Small · fix risk Low · no visible change · [ui/app.js:182](../ui/app.js:182)

**Problem:** `function txt(v)` is never called. `act()` has `else if (name === "proofUse") { startProof(null); }` but nothing in index.html or app.js emits data-act="proofUse" (the comment at 1021 still mentions a "Use current selection" control that is gone). `ACC.site` is assigned in setConn and never read. `upWhy(p)` takes one parameter but is called as `upWhy(p, o)` at 1223 and 1586. `window.dcOpenSettings = openSettings` has no caller anywhere in the project (C# or JS). pieceName() repeats the lookup itemOf() already does. In renderList one line is mis-indented and re-tests `loaded && !loadFailed` inside the branch that already established it.

**Fix:** Also update the comment at 1757 that mentions window.dcOpenSettings. Keep openSettings itself: act("settings") and hostCommand use it.

### 79. Self-tests and a test hook ship in the add-on but nothing runs them
Low · Small · fix risk Medium · no visible change · [src/DeepCarveForCorel/Tools/Pieces/PiecesGeometry.cs:267](../src/DeepCarveForCorel/Tools/Pieces/PiecesGeometry.cs:267)

**Problem:** `public static List<string> SelfTest()` exists in PiecesGeometry.cs:267 (about 90 lines of Check(...) calls, "From PowerShell: Add-Type -Path DeepCarve.dll; [DeepCarve.Corel.Tools.PiecesGeometry]::SelfTest()"), PieceRoles.cs:263, ShapesBand.cs:367, ShapesIso.cs:266 and ShapesLine.cs:273. There is no test project and tools\check-build.ps1 never calls them, so they can rot unnoticed. ToolDialogs.cs:48 also exposes `public static Func<string, string, string, object> Scripted;` ("For test scripts only"): when set, every confirm answers yes without showing a dialog.

**Fix:** Having check-build.ps1 run the SelfTests is low risk, but load the DLL in a separate process so the build output is not locked. Do not make Scripted internal unless every test script is updated too: InternalsVisibleTo does not help PowerShell Add-Type scripts. Leave it public with its existing 'test scripts only' doc comment.

## E. Merge copied code into one place (no visible change, medium risk) (22)

### 4. Proof upload and plot upload are two near-identical 70-line methods
Medium · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/Proofs/ProofUploader.cs:146](../src/DeepCarveForCorel/Proofs/ProofUploader.cs:146)

**Problem:** UploadPlotClaimedAsync is a copy of UploadProofClaimedAsync with Proof->Plot renamed: same `keepReason = !result.Ok && result.Reason != "notSignedIn" && result.Reason != "sample"`, same `hereOnly` / LocalFiles.Find / Keep block, same fallback that patches the record in memory. ProofService.RecordUpload and RecordPlotUpload (ProofService.cs:370 and 396) are the same lambda twice, and ProofUploadOutcome / PlotUploadOutcome and the upload fields of ProofRecord / PlotRecord (Uploaded, UploadedAt, UploadError, MediaId, KeptHereOnly, LocalPath, Sample) are duplicated too. A fix to one path (e.g. the MediaUrl handling) is easy to miss in the other.

**Fix:** Add an IUploadRecord interface over the existing properties (Uploaded, UploadedAt, UploadError, MediaId, KeptHereOnly, LocalPath, Sample, FilePath, OrderId). Do not use a base class, and do not rename or move any property, so Newtonsoft writes proofs.json / plots.json exactly as now. Write one private generic routine that takes delegates for Find/Record/LocalFiles.FolderOf and the slot name. Keep the public UploadAsync/UploadPlotAsync signatures and the outcome classes, because the page reads up.Proof and up.Plot. Decide on purpose whether plots should also store MediaUrl. Leave the store write code (mutex + temp + File.Replace + .bak) unchanged.

### 7. FilesBridge copies about 100 lines of WebBridge message handling
Medium · Medium · fix risk Medium · no visible change · [src/DeepCarveFiles/Program.cs:346](../src/DeepCarveFiles/Program.cs:346)

**Problem:** FilesBridge.HandleMessageAsync repeats WebBridge.HandleMessageAsync case for case: ready, getAccount, signIn, signOut, searchOrders, refreshOrders, getOrder, submitProof, uploadProof, submitPlot, uploadPlot, printProof, listPlots, listProofs, revealFile, dragOut. E.g. both contain `result = new { proof = up.Proof, order, upload = new { ok = up.Ok, message = up.Message, hereOnly = up.HereOnly } };` and `result = new { orders, sample = orders.Count > 0 ? orders[0].IsSample : !_client.IsConnected };`. They have already drifted: the docker calls `ProofInfoBar.Remember(orders)` and `OrderTimer.ProofSubmitted`, Files does not; the docker starts explorer inline, Files uses `Reveal()` with an existence check. Each also declares its own identical `JsonSerializerSettings Json` (a third copy is in SettingsDocker).

**Fix:** Move only the pure DeepCarve/list actions into a shared handler: account, sign-in/out, search/refresh/getOrder, uploadProof, uploadPlot, listPlots, listProofs and revealFile with the existence check. Give it hooks such as onOrdersRead(orders) for ProofInfoBar.Remember. Keep submitProof and submitPlot in each bridge for now, because the docker's autosave hold release and info-bar order lookup sit between the save and the upload. Keep host-only cases (getArtwork/pickFile, placeFile, dragOut source window, timer, folders) per host. Share one internal static Json settings object from DeepCarve.dll.

### 11. WebView2 start-up code is copied into five hosts
Medium · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/Docker/DockerUI.cs:92](../src/DeepCarveForCorel/Docker/DockerUI.cs:92)

**Problem:** The same block appears in DockerUI.cs:92, SettingsDocker.cs:94, Tools\ToolsDocker.cs:198, ShapeBuilder\ShapeBuilderDocker.cs:119 and DeepCarveFiles\Program.cs:207: `var loader = Path.Combine(folder, "WebView2Loader.dll"); if (!File.Exists(loader)) loader = Path.Combine(folder, "runtimes", "win-x64", "native", ...); LoadLibrary(loader);` then the userData path, `CoreWebView2Environment.CreateAsync(null, userData)`, `SetVirtualHostNameToFolderMapping("deepcarve.local", ...)`, a PostToPage wrapper, a GetAncestor OwnerWindow and a "could not start ... Details: Log.FilePath" status block. Each file also redeclares the LoadLibrary / GetAncestor P/Invokes. The copies have drifted (see the missing navigation guard in DockerUI). Crosses into the Tools and ShapeBuilder areas.

**Fix:** Make an internal WebHost helper with EnsureLoader(folder), UserData(name), and CreateAsync(webView, userDataName, extraMappings, allowedOrigins, onMessage). The user-data folder name and the extra host mappings and allowed origins must be parameters, so DeepCarve Files keeps WebView2Files and the Tools/ShapeBuilder dockers keep mdlib.local/dclib.local. Move one host at a time and check each with tools\check-build.ps1, plus a DeepCarve Files build, since check-build does not compile it.

### 61. WebView2 docker start-up is repeated in every docker (cross-area)
Low · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/ShapeBuilder/ShapeBuilderDocker.cs:118](../src/DeepCarveForCorel/ShapeBuilder/ShapeBuilderDocker.cs:118)

**Problem:** The same block - find `WebView2Loader.dll` (then `runtimes\win-x64\native`), `LoadLibrary(loader)`, build the `%LocalAppData%\DeepCarveForCorel\WebView2` user-data folder, create the environment, map `deepcarve.local` to the ui folder, cancel foreign navigation, plus its own `[DllImport("kernel32")] LoadLibrary` - is in ShapeBuilderDocker.cs:119-121/565, Tools\ToolsDocker.cs:198-200/282, Docker\SettingsDocker.cs:94-96/208, Docker\DockerUI.cs:92-95/189 and DeepCarveFiles\Program.cs:207-209/296. A change to the loader path or the user-data folder has to be made in five places; the sign-in depends on all dockers using the same data folder.

**Fix:** Share the helper only among the three add-on dockers plus DockerUI, and keep the exact current user-data path, because the shared sign-in cookies depend on it. Keep the per-docker extras (mdlib/dclib mappings, WebResourceRequested) at each call site. Leave DeepCarve Files alone apart from the loader lookup, since it is a separate exe with its own AppDir.

### 80. Tools docker adds handlers to static events and never removes them; WebView2 start-up is copied in four dockers
Low · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/Tools/ToolsDocker.cs:214](../src/DeepCarveForCorel/Tools/ToolsDocker.cs:214)

**Problem:** StartAsync does `ToolPaths.FoldersChanged += key => Dispatcher.BeginInvoke(... MapLibraries(c) ...)` and (line 231) `DocumentEvents.SelectionChanged += () => { if (_newest == this) Post(...) }` with lambdas that capture the docker. Nothing removes them, so every time CorelDRAW builds the docker again the old control and its WebView2 stay alive, and the FoldersChanged handler (no `_newest == this` check) keeps remapping folders on dead instances. ShapeBuilderDocker.cs:138/289 has the same lines. The loader/userData/CreateAsync/virtual-host/NavigationStarting block is copy-pasted in ToolsDocker.cs:200, ShapeBuilderDocker.cs:121, Docker/SettingsDocker.cs:96 and Docker/DockerUI.cs:95. The comment at line 219 says "links elsewhere open in the browser" but the code only cancels them.

**Fix:** Use one static subscription that forwards to _newest (and guard FoldersChanged with _newest == this). Don't unsubscribe on Unloaded unless it is resubscribed on Loaded: CorelDRAW may unload and reload the same docker instance when it is hidden or docked, and _started stops StartAsync from running again. Do the shared WebView2 helper as a separate step.

### 18. Face page mark read/write and small JSON helpers are copy-pasted across the ShapeBuilder classes
Medium · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/ShapeBuilder/SbLinks.cs:62](../src/DeepCarveForCorel/ShapeBuilder/SbLinks.cs:62)

**Problem:** SbLinks.Mark/WriteMark (lines 62-76) and SbFaces.PageMark/WriteMark (747-755, 242-246) are the same code on the same page property (`p.Properties[SbFaces.Tag, 1]`), differing only in the log text. JToken-to-number exists four times with different failure values: SbDraw.N (0, and clamps >100000), SbFaces.Num (0), SbLinks.Num (NaN), SbPricing.Num (null). `Simple(string)` is identical in SbGranites (452) and SbPricing (299) and again privately in Tools\Fills\FillsLibrary.cs:317 (cross-area). The temp-folder setup `Path.Combine(Path.GetTempPath(), "DeepCarve-faces-" + Guid...)` and the `Begin / try ... finally End / Abandon` link-step wrapper are written out twice (SbFaces.Place and UpdatePages; SbHost.Insert and SbFaces.Place). Plot/joint/panel tag names are typed as literals (`"DeepCarvePlot"`, `"DeepCarveJoint"`, `"DeepCarveProofInfo"`, `"DeepCarvePanel"`, `"DeepCarvePanelId"` in SbLinks 259-263, 931, 951 and SbDraw 380) although constants exist (PlotDraw.Tag, Pieces.JointTag, Pieces.ProofInfoTag, PanelsBuilder.Tag, PanelsModel.IdTag).

**Fix:** Make SbFaces call SbLinks.Mark/WriteMark, or the reverse, and switch the literal tags to the constants; both are low risk. For the number helper, add a shared `double? JNum(JToken)` and keep each caller's own fallback and SbDraw.N's >100000 clamp explicitly at the call site, so NaN, 0 and null behaviour does not change. SbGranites.Simple is already public, so SbPricing can call it; FillsLibrary is in another area and can move later.

### 23. IsText / IsGroup / IsLocked / Leaves shape helpers repeated in most tool folders
Medium · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/Tools/Engraving/EngravingOutline.cs:39](../src/DeepCarveForCorel/Tools/Engraving/EngravingOutline.cs:39)

**Problem:** The identical one-liner `try { return s.Type == cdrShapeType.cdrTextShape; } catch { return false; }` is declared in Arrange/ArrangeShapes.cs:39, Engraving/EngravingOutline.cs:44, Fills/FillsGranite.cs:193, Lettering/LetteringPlace.cs:250, Lines/LinesGeometry.cs:110, Extras/ExtrasEffects.cs:152, plus Text/TextGeometry.cs:75, Panels/PanelsSwap.cs:65 and Panels/PanelsText.cs:41 (other areas). IsGroup is in EngravingOutline:39, LetteringPlace:255, TextGeometry:85, PanelsSwap:234. `Leaves(Shape)` ("A shape and, for a group, everything inside it") is word-for-word the same in EngravingOutline.cs:50 and LetteringPlace.cs:261, and TextGeometry.cs:91 has a third version without the try/catch around `s.Shapes`, so the copies already behave differently on a bad shape. Also identical: `Clean(string)` in EngravingByColor.cs:532 and EngravingTypes.cs:141.

**Fix:** Move IsText, IsGroup, IsLocked and Leaves into ToolKit using the snapshot form (copy the children into a list inside try/catch, then recurse). Some callers change shapes while walking, so do not use TextGeometry's lazy version. Do it folder by folder, and leave the genuinely different walkers alone (PanelsSwap with depth, LinesGeometry's mark-layer skip, ExtrasEffects' PowerClip walk, FillsPaints/ShapesEffects until compared). FillsLibrary.Clean is a different function (it also strips quotes and backslashes): do not merge it with the EngravingTypes/EngravingByColor Clean.

### 37. Same shape helpers re-written in many tool files (IsText, Leaves, IsGroup, Count, box structs)
Medium · Large · fix risk High · no visible change · [src/DeepCarveForCorel/Tools/Text/TextGeometry.cs:75](../src/DeepCarveForCorel/Tools/Text/TextGeometry.cs:75)

**Problem:** `IsText(Shape)` is defined 9 times (TextGeometry.cs:75, PanelsSwap.cs:65, PanelsText.cs:41, plus Arrange, Engraving, Extras, Fills, Lettering, Lines), `Leaves` 8 times (TextGeometry.cs:91, PanelsSwap.cs:394, ShapesEffects.cs:150/155, plus Engraving, Fills, Lettering, Lines), `IsGroup` 6 times, the plural helper `Count(int n, string word)` 5 times (TextTools.cs:190 ...), and there are four near-identical box structs (PanelBox, PieceBox, PlotBox, LinesBox). They already differ in ways that matter: PanelsSwap.Leaves stops at depth 6 and survives COM errors, ShapesEffects.Leaves throws on a failed `s.Type`, PlotDraw.Deep also opens PowerClips, PanelsText.IsText excludes text on a path while the others do not.

**Fix:** Merging the copies changes behavior where they differ: depth limit, COM-error tolerance, PowerClip descent, and text on a path. Only merge copies that behave the same. Keep named variants (e.g. LeavesSafe, DeepWithPowerClips, IsTextNotOnPath) so each call site keeps exactly what it does today. Leave the box structs alone; PieceBox is public and used by the SelfTest geometry.

### 26. Cut-type names are spelled out as literals in three places instead of using EngravingTypes
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Lettering/LetteringCheck.cs:283](../src/DeepCarveForCorel/Tools/Lettering/LetteringCheck.cs:283)

**Problem:** EngravingTypes holds the names as constants (`public const string FrostEdge = "Frost edge";` ...). LetteringCheck.Advice compares lowercased literals: `c == "v sunk" || c == "v-tooled" || c == "v tooled"`, `c == "u sunk" || c == "sandblast sunk" || c == "frosted" || c == "dusted letter in polish" ...`. LetteringCheck.CutMins (line 24) repeats them again as strings (`new CutMin("Frost edge", "lettering.min-frost-edge", 1.0)`), and LetteringPresets.cs:28 redeclares `public const string FrostEdge = "Frost edge";` etc. Renaming a type in EngravingTypes (see the Frost/Steeled wording finding) would silently switch off the advisor and the per-cut minimum for that type with no compile error.

**Fix:** In LetteringPresets write e.g. 'public const string FrostEdge = EngravingTypes.FrostEdge;' (or remove and qualify). In Advice compare Canonical(type) against the EngravingTypes constants with OrdinalIgnoreCase. Keep the literal 'v tooled' alias unless Canonical already maps it. In CutMins, use the constants for the display name only: the setting keys ('lettering.min-frost-edge' etc.) must stay exactly as they are, because they hold saved shop values.

### 28. Lot number finds its paint list by reflection and carries a second hard-coded paint table
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Lettering/LotNumber.cs:71](../src/DeepCarveForCorel/Tools/Lettering/LotNumber.cs:71)

**Problem:** LotNumber.FromFills() scans every type in the assembly for a static class whose name contains "Paint" and has a member called "All" (`foreach (var t in typeof(LotNumber).Assembly.GetTypes())` ... `t.Name.IndexOf("Paint", ...)` ... `t.GetField("All", f)`), then reads Name/Hex/Css/Color by reflection. FillsPaints.All (Fills/FillsPaints.cs:40, with Name and Hex) is in the same assembly, so this was a guess written before it existed. It silently picks the first matching class in type order; adding another static '*Paint*' class with an 'All' list would change the lot-number paint choices (and the 'Lot number paint' setting options) without a compile error. The fallback `ShopPaints` table (25 hex colors, line 61) is a second copy of the owner's Lithichrome colors that is only used if the reflection fails.

**Fix:** Replace with FillsPaints.All.Select(p => { var c = Hex(p.Hex); return c == null ? null : new Paint{ Name = p.Name.Trim(), R = c[0], G = c[1], B = c[2] }; }).Where(x => x != null).ToList(), and do NOT filter out the leaf entries. Filtering them would remove options from the 'Lot number paint' setting and change saved choices. The setting matches by name, so keeping the same names and order keeps it exactly as it is. Then delete ShopPaints, Member() and the Reflection using.

### 35. On/off settings are stored two ways and read by five different On() helpers
Medium · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/Tools/Shapes/ShapesSketch.cs:246](../src/DeepCarveForCorel/Tools/Shapes/ShapesSketch.cs:246)

**Problem:** An on/off setting is either the number 1/0 (SettingDef Unit "on/off", 17 of them) or true/false. Readers disagree: ShapesDraw.On and Pieces.On (Pieces.cs:61) read both ("saved as true/false ... or as a number 1 / 0; both are read") and have matching copy-pasted SetOn (Pieces.cs:72, ShapesSketch.cs:254); PanelsLineWidth.On is `ToolSettings.Number(Key, 1) >= 0.5` (a saved `false` would read as on); LetteringCheck.On is `Number(...) != 0`; FillsActions.On is `ToolSettings.Flag(key, true)` (a saved 0 would read as on); LayoutCheck.On is another copy. Only SettingsBridge.IsNumberSwitch keeps the Settings page writing the form each reader expects. Pieces.On also has a hidden side effect (`if (key == SnapKey) PiecesTools.ShowSnap(on);`).

**Fix:** Add ToolSettings.Switch/SetSwitch that read both forms, and keep writing whichever form is already stored (SettingsBridge.IsNumberSwitch relies on the form). Keep the ShowSnap side effect by calling it explicitly where Pieces.On is used for SnapKey.

### 45. Proof and plot code paths are copy-pasted pairs
Medium · Medium · fix risk Medium · no visible change · [ui/app.js:1245](../ui/app.js:1245)

**Problem:** uploadPlot (1245) and uploadProof (1260) are the same function with different keys and one word ("Cut File" / "Design Proof"). renderProofList (1576) and renderPlotList (1596) build the same row. The #proofList and #plotList click and keydown handlers are four identical listeners. submitProof builds the 'saved / Saved here only / Not uploaded' sentence twice (plot branch and proof branch). The 'throw away the open proof and detail' reset `$("proofView").hidden = true; $("sheetView").hidden = true; P = null; proofSeq++; $("printRoot").textContent = ""; S.detailId = null; ...` appears in applyConn (2281), load (2344) and partly in setTab and closeProof. The plot format list is written out again in mockFiles instead of using PLOT_FORMATS. A fix made to one copy (for example a new upload message) will be missed in the other.

**Fix:** Keep the upBusy keys distinct (proofs use the bare proofId, plots use "plot:"+plotId, and renderDetail reads them that way). Pass the record-specific line-1/line-2 text into the shared row builder instead of trying to make one row fit both. Keep the response field names (res.plot vs res.proof, plotsBy vs proofsBy). Delegate one click/keydown handler to both list containers.

### 69. Finish gray table (name + K) is defined again outside FillsFinish
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Engraving/EngravingByColor.cs:55](../src/DeepCarveForCorel/Tools/Engraving/EngravingByColor.cs:55)

**Problem:** FillsFinish (Fills/FillsLibrary.cs) is the one table: ByK {100 Lettering, 0 White, 50 Starburst, 40 Rough, 30 Polish, 20 Pitched, 10 Frost} plus Words(). EngravingByColor repeats it by hand: `("Lettering (cut)", 100), ("Polished", 30), ("Steeled", 10), ("Sawn", 40), ("Rock Pitch", 20), ("Starburst", 50), ("White", 0)`. FillsNewGranite.cs:29 repeats names and file names (`Name = "Steeled", File = "Frost.fil"`), and the percentages are typed into the FillsTools summary/tips and the fills.js tip. The 2026-12-05 rename had to touch each copy.

**Fix:** Build FinishGrays from an explicit order array of GraniteFinish values mapped through FillsFinish.Words and FillsFinish.K, keeping today's order (Lettering, Polish, Frost, Rough, Pitched, Starburst, White), because that order is what the Settings page shows. For FillsNewGranite, only take Name from FillsFinish.Words. Keep the File names and the Pitched across/down boxes hand-written, since library files keep the old names on purpose.

### 88. Bridge and page helpers are duplicated across app.js, settings.js and tools/core.js
Low · Medium · fix risk Medium · no visible change · [ui/settings.js:19](../ui/settings.js:19)

**Problem:** settings.js re-declares, character for character, helpers that app.js has: el, closest, helpEl, showTip (same 260px positioning math), fmtNum, same, the pending/reqSeq send() bridge and the message listener. tools/core.js (another area) has a third bridge. Cross-area note: this is the shared layer every docker page needs; today a change to the tooltip or the bridge has to be made in up to three files.

**Fix:** app.js and settings.js are each a closure using these as local names, and the C# hosts reply to different bridges (WebBridge vs SettingsBridge), so a shared ui/common.js must expose a namespaced object (for example window.DCCommon) and leave each page's message listener and mock routing to that page. Load it before app.js in index.html, which DeepCarve Files also uses. Make sure the dist/packaging step copies the new file. Do this after finding 0.

### 12. OrderTimer reads ArtboardService's private field by reflection
Medium · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Orders/OrderTimer.cs:114](../src/DeepCarveForCorel/Orders/OrderTimer.cs:114)

**Problem:** `app = typeof(ArtboardService).GetField("_corelApp", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(boards);` inside `catch { /* no CorelDRAW: the tracker stays off */ }`. Renaming that field silently turns the time tracker off for dockers that started without ToolKit.App, with nothing in the log. Both classes are in the same assembly, so reflection is not needed.

**Fix:** Add `internal object CorelApp => _corelApp;` to ArtboardService and use `app = boards.CorelApp;` in Ensure. Remove the reflection and the empty catch. Start() already logs when the tracker is not on.

### 52. SettingsBridge guesses SettingDef members by name through reflection
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Docker/SettingsBridge.cs:284](../src/DeepCarveForCorel/Docker/SettingsBridge.cs:284)

**Problem:** `(Member(s, "Kind") ?? Member(s, "Type"))`, `Member(s, "Options") ?? Member(s, "Choices")`, `Member(s, "DefaultText") ?? Member(s, "DefaultValue")`, and KindOf accepts 20 aliases ("bool", "toggle", "checkbox", "select", "path"...). SettingDef (Tools\ToolCatalog.cs:41) now has real public fields `Kind`, `Options`, `DefaultText`; "Type", "Choices" and "DefaultValue" do not exist. The kinds actually used are choice, text, number, flag, folder, colorRules. Time tracker settings are also round-tripped through `JObject.FromObject(OrderTimer.GetSettings())` anonymous objects instead of a typed value. A typo in a Kind falls through to "number" with no warning.

**Fix:** Read s.Kind, s.Options and s.DefaultText directly. Keep the fallbacks that matter: Unit "on/off" means flag, Options present means choice, and a saved bool or string value decides the kind. Instead of dropping the aliases at once, log any unknown Kind once and map it to number as now. Then trim the alias list after a full grep of every `new SettingDef` across all areas. Typing OrderTimer.GetSettings is optional and separate.

### 53. Proof info bar finds its letter counter by scanning the assembly for class names
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Proofs/ProofInfoBar.cs:302](../src/DeepCarveForCorel/Proofs/ProofInfoBar.cs:302)

**Problem:** Counter() looks for a type named "CharacterCount", "LetterCount", "LetteringCount" or "CharCount" and a static method named Count / CountLetters / PerPiece / ForPiece / Letters with one of four signatures, then calls it with MethodInfo.Invoke (about 50 lines). The real counter exists and registers itself: LetteringCount.Hook() sets `ProofInfoBar.LetterCounter = ForPiece` (Tools\Lettering\LetteringCount.cs:91), but only "when the Lettering tools are listed". So the same method is reached by two routes, one of them by name matching that breaks on a rename and could pick the wrong overload (LetteringCount also has PerPiece overloads).

**Fix:** In ProofInfoBar, fall back to Tools.LetteringCount.ForPiece directly: `LetterCounter ?? LetteringCount.ForPiece`. Delete the reflection search, _counterLooked/_foundCounter, ToCount and TextsOf. Keep the LetterCounter hook field so Hook() still compiles.

### 67. Event hooks are started as a side effect of listing the tools
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Fills/FillsTools.cs:17](../src/DeepCarveForCorel/Tools/Fills/FillsTools.cs:17)

**Problem:** The save/open granite behavior, the proof letter counter and the new-drawing page naming only start because the catalog happens to enumerate these lists: FillsTools.Tools() begins with `FillsAuto.Start();   // open / save behaviour, once the toolbar loads`, LetteringTools.Tools() with `LetteringCount.Hook();`, and ArrangeTools uses a static constructor (`DocumentEvents.Created += ArrangePages.NameNewDocument;`). They are C# iterators, so nothing runs until the first MoveNext, and a caller that only wants Settings() or never lists a group gets no hooks. LetteringCount.Hook also hides any failure: `try { if (...LetterCounter == null) ...LetterCounter = ForPiece; } catch { }`.

**Fix:** Add ToolCatalog.StartHooks() and call it right where ToolCatalog.Load enumerates the groups today, so the timing stays the same (the 'once the toolbar loads' comment shows the timing matters). Call FillsAuto.Start() (already guarded by _started), LetteringCount.Hook() (null check) and a guarded one-time subscription for ArrangePages.NameNewDocument. Remove the static constructor only together with that move, so the event is not subscribed twice. Log the Hook failure instead of swallowing it.

### 56. Every new docker adds CorelDRAW event handlers that are never removed
Low · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/Artboards/ArtboardService.cs:279](../src/DeepCarveForCorel/Artboards/ArtboardService.cs:279)

**Problem:** ArtboardService.Watch subscribes `app.WindowActivate`, `DocumentOpen`, `DocumentAfterSave`, `DocumentClose`, `WindowDeactivate` with lambdas and has no way to unsubscribe. DockerUI.StartAsync creates a new ArtboardService and calls Watch for each docker instance, and OrderTimer.Start makes one more. The code elsewhere knows several docker instances happen ("the newest docker's", `_connectionHandler` is swapped so "an earlier one is not kept alive"), but these handlers keep every earlier DockerUI and its WebView alive and each posts an "artboard" event to a dead page on every window switch. OrderTimer.Listeners likewise only ever grows.

**Fix:** Make Watch return an IDisposable that removes the five handlers (keep the delegates in fields so -= works on the COM events), and dispose it when a newer DockerUI starts, the same way _connectionHandler is swapped. Do not dispose on Unloaded, because a docker that is only hidden fires Unloaded and comes back through the Loaded/_started path. Keep OrderTimer's own watcher. Drop an OrderTimer listener only when the newest docker replaces it, not on a single failed post.

### 63. Docker subscribes to app-wide events and never unsubscribes
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/ShapeBuilder/ShapeBuilderDocker.cs:287](../src/DeepCarveForCorel/ShapeBuilder/ShapeBuilderDocker.cs:287)

**Problem:** Hook() and StartAsync() add lambdas that capture `this` to static/long-lived events - `DocumentEvents.SelectionChanged/Activated/Opened/AfterSave/Closing`, `client.ConnectionChanged`, `SbStore.Changed`, `ToolPaths.FoldersChanged` - and start `_settingsTimer` (every 3 s). Nothing is removed in `Unloaded` (only DetachSession runs). The static `_newest` and the `if (_newest == this)` guards on two of the handlers show a second instance is expected; an older instance then stays alive, keeps its 3-second timer, and its Order/SignIn/Settings handlers keep serializing and posting to a WebView that is gone (`Post` logs "post failed"). The settings timer also keeps polling while the docker is closed.

**Fix:** Unsubscribing in Unloaded would mean re-hooking in Loaded's early-return path, which is easy to get wrong. Instead, add `if (_newest != this) return;` to every handler (OrderMaybeChanged, SignInMaybeChanged, SettingsMaybeChanged, FoldersChanged), and in the timer tick stop the timer when `_newest != this` or when the docker is not loaded (IsLoaded false). Restart the timer in Loaded.

### 9. check-build.ps1 keeps its own copy of the project file and never compiles DeepCarve Files or Setup
Medium · Medium · fix risk Medium · no visible change · [tools/check-build.ps1:13](../tools/check-build.ps1:13)

**Problem:** The script writes a hand-copied csproj (`<PackageReference Include="Microsoft.Web.WebView2" Version="1.0.2957.106" />`, Newtonsoft 13.0.3, the VGCore HintPath, LangVersion) instead of using src\DeepCarveForCorel\DeepCarveForCorel.csproj, so a package or reference change in the real project is not checked until make-setup. It compiles only `$src\**\*.cs` of the add-on: DeepCarveFiles uses add-on internals through InternalsVisibleTo (`WebBridge.AccountOf`, `WebBridge.OnUiContext`, `AddonRuntime`, `Log`, `ProofService.SafeName`), so renaming any of them prints "check build OK" and breaks the DeepCarve Files build. It also leaves out the InternalsVisibleTo attribute and hard-codes `C:\Program Files\dotnet\dotnet.exe` and `...\Graphics Suite\27\...` (also in make-setup.ps1 and the csproj).

**Fix:** Keep the private, per -Name folder so parallel runs stay possible. Write a Directory.Build.props into the private folder that sets BaseIntermediateOutputPath=$dir\obj\$(MSBuildProjectName)\, or generate a second private csproj for DeepCarveFiles that ProjectReferences the generated add-on check project and adds the InternalsVisibleTo attribute. Then build with -o $dir\out so src\...\obj and bin are never touched. Move shared versions and the Corel path into Directory.Build.props as a separate step, then run make-setup once to confirm.

### 85. Engraving-by-color editor stashes scratch state on the setting and styles inline
Low · Small · fix risk Low · no visible change · [ui/settings.js:632](../ui/settings.js:632)

**Problem:** ebcChange keeps a half-edited row on the shared setting definition: `cur.color = { kind: t.value }; s._tmp = cur;` then builds `tmpS = { value: s.value }` and swaps `tmpS.value[wasEditing] = s._tmp`. `_tmp` is never cleared, lives on the object that is also sent/re-read by ebcSave and redrawEbc, and `var rows = s.value || []; rows = rows.slice();` is a leftover double assignment. ebcRow sets layout in JS (`box.style.flexBasis = "100%"; box.style.display = "flex"; box.style.flexDirection = "column"; box.style.gap = "8px"`) although settings.css exists for this, and the data-find string is built twice (ebcRow and redrawEbc).

**Fix:** Pass the draft row to editorEl as an argument (editorEl(s, draft)) instead of s._tmp; move the .ebc-wrap layout into settings.css; build the data-find text in one helper.

## F. Split oversized files (large, later) (6)

### 20. sb-app.js is one 4,248-line, 390 KB function; SbLinks.cs holds four jobs in 1,181 lines
Medium · Large · fix risk High · no visible change · [ui/shapebuilder/sb-app.js:27](../ui/shapebuilder/sb-app.js:27)

**Problem:** sb-app.js is a single IIFE with 30+ sections sharing module-level state (`P`, `S`, `ED`, `LAST`, `HIST`): shape types and granite data tables (lines 75-360, including one 3.8 KB and one 2.5 KB data line), geometry, pricing, the three.js view and rock pitch (1089-1558), 2D editing, all panels, the Admin editors, a DXF/SVG reader (2686-3001), face flattening and SVG export (3051-3275), 3D cuts, and the pen editor (3965-4242). Nine lines are over 600 characters, so diffs and searches are hard to read. Its header says the one-off port is done: "make further changes here, by hand". On the C# side SbLinks.cs mixes link finding, sync/copy, the Undo/Redo step record (548-860), the face-view layout (862-1040) and the page-switch timer. Styles are also stacked three deep: `button.primary` is defined in sb.css line 98, again at 447, and overridden again in sb-theme.css 69.

**Fix:** Split in stages, without changing behaviour. First move only the pure data tables (granite and shape-type tables) into a separate script that sets one namespace object, loaded before sb-app.js in shapebuilder.html, then check the docker in CorelDRAW. Move closure-sharing sections (P, S, ED, LAST, HIST) only after they are exposed through that namespace. On the C# side, split SbLinks with partial classes first (same class, several files), which changes no behaviour. Fold the CSS layers only during a restyle with screenshots before and after.

### 44. Browser-preview mock and ?stress test code make up a large part of the shipped app.js
Medium · Large · fix risk Medium · no visible change · [ui/app.js:85](../ui/app.js:85)

**Problem:** app.js is 2,699 lines / 179 KB in one closure. About 300 of those lines only run when there is no host: mock(), mockTimer(), mockSettings() (a hand-kept copy of setting definitions and a fake granite library path), stress() with nine made-up organizations, mockFiles(), mockProof(), `if (!hasHost) window.dcCommand = hostCommand`, and the `fetch("sample-orders.json")` + `?stress=N` branch in init. The rest mixes unrelated features: order list, order detail, proof/plot confirm, print sheet, time tracker card, Files browser, Settings page, sign-in, and a 320-line init() of event wiring.

**Fix:** Splitting the closure means turning shared locals (S, P, byId, ACC, send, $ and more) into a shared namespace. That is a large refactor with no tests behind it. Do it after finding 0, and start only with moving the preview mock into preview-mock.js, loaded when window.chrome.webview is missing (send() is the only call into mock, and the mocks must still work in the plain-browser preview). Check that the dist step copies the new files, and test both the docker and DeepCarve Files (?app=files) before splitting further by feature.

### 51. Three files hold several classes each and are past 800 lines
Low · Medium · fix risk Low · no visible change · [src/DeepCarveFiles/Program.cs:1](../src/DeepCarveFiles/Program.cs:1)

**Problem:** Program.cs (810 lines) holds Program, FilesSettings, MainWindow and FilesBridge. Proofs\ProofInfoBar.cs (898 lines) mixes order-data gathering, the reflection counter lookup, preview/remove and about 300 lines of drawing. Proofs\ProofService.cs (820 lines) holds ArtworkInfo, ProofRecord, PlotRecord, capture, export and the proofs.json / plots.json store. Docker\DockerUI.cs also hides AddonRuntime and Log (used by every file and by DeepCarve Files) at its bottom, and AddonSettings.cs holds the unrelated PlotRule class. `SafeName` is defined twice, identically (ArtboardService.cs:78 and ProofService.cs:468).

**Fix:** Split by class into new files with the same namespaces and accessibility. That is a pure move: types keep their names, so InternalsVisibleTo users in DeepCarve Files still compile. Make ArtboardService call ProofService.SafeName, or move SafeName to one shared internal helper while keeping ProofService.SafeName as a forwarder, because DeepCarve Files calls it. Move the proofs.json/plots.json store code without changing it. Build both the add-on and DeepCarve Files after the split.

### 66. FillsGranite.cs is 1,181 lines covering five separate jobs
Low · Medium · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/Fills/FillsGranite.cs:1](../src/DeepCarveForCorel/Tools/Fills/FillsGranite.cs:1)

**Problem:** Its own section markers show the seams: "tags" (line 80), "text (artistic and paragraph)" (188), "finding shapes" (354), "putting granite on" (497), "greyscale and back" (898), "the whole drawing" (1057). It holds 53 catch blocks (25 empty). Related: the code still spells identifiers and log lines the UK way while the UI is US (153 'grey' and 19 'colour' hits in the area, e.g. `FillsActions.ToGrey`, tool id "fills.to-grey", log "tools: greyscale before save", "lines trace colour mode"), which makes searching for a user-visible word miss the code.

**Fix:** Split into partial class files with no code changes first: make the class 'internal static partial class FillsGranite' and add the new files to the .csproj, since an old-style .NET Framework csproj needs explicit Compile items. Do the renames as a separate pass. Keep tool ids, setting keys, the JS bridge action strings (FillsPanel case "grey" called from fills.js) and the JSON tag property names unchanged. Log lines are cosmetic but may be grepped by support notes.

### 76. File and folder names no longer match what they hold
Low · Small · fix risk Low · no visible change · [src/DeepCarveForCorel/Tools/ToolKit.cs:225](../src/DeepCarveForCorel/Tools/ToolKit.cs:225)

**Problem:** ToolKit.cs (469 lines) is half ToolPaths (folder settings, lines 217-468) plus ToolStop. ShapesSketch.cs also holds the shared ShapesDraw class (On/SetOn, layers, notes) that six other Shapes files call. SettingSections.cs holds StorageSettings; ToolsDocker.cs holds IToolPanel, ToolPanels and SettingsPanel. Tools\Text\ holds LetteringPanel.cs and the 'Lettering' drop-down's TextTools while Tools\Lettering\ holds LetteringTools; Tools\Shapes\ShapesBuilder + ShapeBuilderPanel (old builder) sit beside the ShapeBuilder\ namespace (new one), which makes the two easy to confuse.

**Fix:** Move files only and keep namespaces. Check that the .csproj picks up the files (an SDK-style project globs them; an old-style project lists each Compile item and needs updating).

### 21. Each page switch rescans the whole drawing several times for the face links
Medium · Medium · fix risk Medium · no visible change · [src/DeepCarveForCorel/ShapeBuilder/SbLinks.cs:440](../src/DeepCarveForCorel/ShapeBuilder/SbLinks.cs:440)

**Problem:** In a drawing with linked faces every page switch runs Auto -> Needed -> FollowUndo (Snapshot = Links + MainDesigns + two hashes per face) + Links + Plan (MainDesigns + hashes again). When something changed it then runs Sync -> Begin (FollowUndo/Snapshot again, then Snapshot) -> SyncNow (Links, Plan, MainDesigns) -> End (Snapshot): about seven full scans. Each `Links()` walks every page reading and JSON-parsing the page mark, and per stone calls MainPage (ShapesBuilder.Stones on every non-face page), StoneParts (Stones again) and ViewShapes (`main.Shapes.FindShapes()` with a JSON parse per shape); MainDesigns reads 5-8 COM tags and a bounding box for every top-level shape of the main page. All of this is COM on CorelDRAW's UI thread 400 ms after the switch, so drawings with many pages/shapes will feel sticky when flipping pages.

**Fix:** Measure first: log the time of each Auto pass on a large drawing. Then reuse the link list inside one operation, but do not reuse a Snapshot across the Begin/SyncNow/End boundary without care: the Undo/Redo step record depends on Begin's fingerprints being taken before the copy and End's after it. Start with per-pass caching of MainPage and StoneParts, which carries no undo-semantics risk.

