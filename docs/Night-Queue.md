# Job queue (2026-12-09, owner: "pause all but one of your jobs and then do one at a time"; install Corel at the end)
Running: Pricing window (branch pricing, worktree ..\DC-pricing, run wf_d799bb1d-f6d).
Paused (resume one at a time with Workflow resumeFromRunId; finished agents come back from cache):
1. Emblem editor rounds 1-6: branch emblems, ..\DC-emblems, run wf_b2a26b94-7f4. Round 1 committed (44d1549); round 2 was in
   its fix step: uncommitted edits sit in ..\DC-emblems and the fix step re-runs on resume.
2. Update checker: branch updater, ..\DC-updater, run wf_56c63096-909 (stopped during build; edits uncommitted).
3. Night batch (toolbar plan + icons, small items, templates): branches toolbar/small/templates, run wf_97c12041-627
   (stopped at the start).
4. After the Pricing job: add the sandblast rule (family name only = its price; else $151/sq ft, $280 minimum, send sq ft
   + note) and Custom Corner ($350 when an etching is in the design) on the pricing branch.
5. Morning, with the owner: delete Test-org quote Q-2189-26-0001; set up the sandblast sq-ft rate and the 1.5x shaped-end
   rates on DeepCarve; owner makes the read-only update key.
After each job: merge into main, build check (7 OK), install with CorelDRAW closed, push.

01:41 restart (after the usage reset): emblems (task w5blj29ui), updater (w8x760kw3), night batch (wgnd6vn84) resumed from
their runs; new job quote rules (branch quoterules, ..\DC-quoterules, run wf_ed0912ce-568) for sandblast sq ft + Custom
Corner. Each is merged, build-checked, installed and pushed when it finishes, one install at a time.
DONE 01:58: quote rules merged (7943959), build 7 OK, installed (284 files, 0 mismatched), pushed.
DONE 02:00: update checker merged (54ca46b; check-build list conflict resolved), build 7 OK, installed (287 files, 0 mismatched), pushed. Off until the owner makes the read-only key (docs\Updates.md). Nothing published.
DONE 02:15: small fixes (SEPT., Format dates, etching proof), templates library (3 rounds) and toolbar plan + icons merged; build 7 OK; installed (631 files: the new toolbar icon images ride along in ui\icons but are not wired in yet), pushed. Toolbar is a PLAN for the owner: open docs\toolbar-preview.html and docs\Toolbar-Plan.md (7 questions).
