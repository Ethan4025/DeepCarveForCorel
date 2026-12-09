# Check order layout (DeepCarve Files)

## What it is for

To put names, dates and epitaphs on a stone straight from a DeepCarve order, the add-on needs to know how
DeepCarve lays out one order's details (which boxes there are for decedents, epitaphs, weddings, the date
format and so on). It does not need anyone's actual names or words.

**Check order layout** reads one order and saves only its *layout*: the box names, what kind of thing is in
each box, how long the text is, and how many entries a list has. Every name, date, epitaph, address,
e-mail, phone number, price and note is left out. The only words kept are short format and status words
such as "MMMM D, YYYY" or "in_progress", and only when they have no numbers in them and are not
found anywhere else in the order.

Nothing is changed on DeepCarve. It is one read of one order, the same kind of read the order list already does.

This check is needed only once. The inscription import will read each order itself. Owner (Q10, 2026-12-06): keep it
until the layout file has been received, then remove it (docs\Later.md, "Inscription import").
Received 2026-12-07 and the import built (Place inscription); it is to be removed once the owner confirms the import
works (TechDebtReview-2026-12-06 Q10).

## How to run it

1. Open **DeepCarve Files** and sign in as usual (if you are not signed in, it says "Sign in first").
2. Click the **More** button (the three dots, top right) and choose **Check order layout** (the last item).
3. Type the order number, for example `1234-26-0001`, and press **Check** (or Enter).
4. When it says **Saved**, click **Open folder**. The file is
   `Documents\DeepCarve\Support\order-layout-<order number>.json`.
5. Send that file to whoever is building the inscription feature. You can open it in Notepad first and see
   for yourself that it holds no customer names, dates or text.

If the order number is wrong it says "Order ... was not found on DeepCarve." Running it again for the same
order replaces the file.

## What the file holds (the exact rules)

- Every text becomes `{"type":"string","length":N}`. A short sample is added (as `samples`) ONLY in two cases:
  - the box name ends with `format` (e.g. `names_date_format`) and the text is made only of date/time format
    letters and marks (`M D Y H h m s A a`, space, `, . / : -`) with a `D` or `Y` in it, such as "MMMM D, YYYY";
  - the box name is, or ends with `_`, `status`, `type`, `kind`, `role` or `state`, and the text is ONE code word,
    all small letters or all capitals, no spaces and no numbers, under 25 letters, such as "in_progress" or "verse".
  - And in both cases the same word must not appear in any other text of the order (a name, a note, an epitaph).
  So "in_progress" is kept; "In Progress", "Father", "Nana", "Wife of John" and "In Loving Memory" are not.
- Every number becomes `{"type":"number","integer":true|false}` (no value).
- Yes/no becomes `{"type":"boolean"}`; empty becomes `{"type":"null"}`.
- A list becomes `{"type":"array","count":N,"element":...}`: the count and one combined layout of its first
  three entries (all box names of the three, shortest and longest text length, `nullable` when a box is
  sometimes empty, `mixed` with one entry per kind when entries differ in kind).
- Every box name of an object is kept, except one that looks like data: written as `#key1`, `#key2`. That is
  a name that does not start with a small letter or `_`, has characters other than letters, digits and `_`, is
  longer than 40, is only digits, or has a part (split at `_`) that is also a word in some text of the order
  (for example `smith_john` when a name "John Smith" is in the order). Common field words such as `name`,
  `date`, `first`, `last`, `birth`, `death` do not count, so `first_name` stays `first_name`.
- Also saved: the HTTP answer code (`httpStatus`), the top-level box names (`topLevelKeys`) and the names
  inside `data` (`dataKeys`).
- Never saved: the sign-in token, cookies, headers, your account or e-mail, or the order's answer itself.
  The add-on log records only "order layout saved: <path>". The answer is held in memory for the moment it
  takes to make the layout and then dropped. If anything goes wrong while making the layout, a fixed short
  message is shown, never the error text.

Known limit: a box *name* made of a person's name that appears nowhere else in the order and is written in
small letters (for example `archie`) would still be kept. DeepCarve's order boxes are field names such as
`first_name`, so this is not expected.

Note on signing in: like every other DeepCarve action in the app, if DeepCarve refuses the sign-in twice in a
row, DeepCarve Files signs out on this PC and you sign in again. Nothing else changes.

## For the developer

- Button and box: `src\DeepCarveFiles\OrderLayoutProbe.cs` (`PageScript`, added to the page by DeepCarve Files
  only with `AddScriptToExecuteOnDocumentCreatedAsync`; `ui\index.html` is not changed, so the CorelDRAW docker
  does not show it). Bridge actions `orderLayout` and `openSupportFolder` in `src\DeepCarveFiles\FilesBridge.cs`.
- The call: `GET {ApiBase}/order/{order_number}` through `DeepCarveSession.SendApiAsync` (the existing sign-in).
  As with every API call, a 401 makes it read the sign-in once more; a second 401 signs out on this PC.
- Redaction: `src\Shared\OrderLayout.cs` (`OrderLayout.Describe`, `OrderLayout.NotFound`), linked into
  `DeepCarveFiles.csproj`. Its self-test `DeepCarve.Corel.Tools.OrderLayoutSelfTest` is in the same file and is
  compiled by `tools\check-build.ps1` (it takes `src\Shared\*.cs`).

### Self-test registration (not done: check-build.ps1 is shared with other work)

To run it with the other self-tests, change line 53 of `tools\check-build.ps1` to add `'OrderLayoutSelfTest'`
to the list:

```powershell
foreach ($n in 'PiecesGeometry','PieceRoles','ShapesBand','ShapesIso','ShapesLine','ShopSetup','SubscriptionSelfTest','PictureSelfTest','FinishShades','EngravingTypes','OrderLayoutSelfTest') {
```
