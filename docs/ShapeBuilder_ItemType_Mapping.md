# Shape Builder item types → DeepCarve item types

The Shape Builder keeps its own 16 item types (the owner's decision). Each one is mapped to a DeepCarve item type
**only where the match is certain**. The page sends the result with every `insert`, `sizes` and `pricing` call as
`itemType.deepcarve = { name, certain: true }`, or `null` when unmapped (see `docs\ShapeBuilder_Bridge.md`, section 8).

No DeepCarve API was called to make this list. The evidence is what the repository already holds:

- **Quote calculator**: the item types DeepCarve's own quote calculator lists, as written down in
  `docs\DeepCarve_API_Map.md` (Base, Tablet, Slant, Bevel, Flush, Bench Top, and more not named there).
- **Sample orders**: the `pieceType` values in `ui\sample-orders.json` (Base, Tablet, Granite Vase, Bench Leg,
  Bench Seat, Bevel Marker, Flat Marker, Slant). These are order line names and may not be item type names.

The live list is `GET /api/item-types`. At run time the host looks up only the certain mappings below, by their
exact DeepCarve name (case-insensitive); an unmapped builder item type is never matched by its own name and prices its
granite line as Request for Quote.

## Certain (mapped)

| Builder id | Builder name | DeepCarve item type | Evidence |
|---|---|---|---|
| `tablet` | Tablet | Tablet | Quote calculator; sample orders |
| `base` | Base | Base | Quote calculator; sample orders |
| `slant` | Slant | Slant | Quote calculator; sample orders |
| `bevel` | Bevel | Bevel | Quote calculator |
| `flush` | Flush | Flush | Quote calculator |
| `benchTop` | Bench Top | Bench Top | Quote calculator |

These six are the `DC_ITEM` table in `ui\shapebuilder\sb-corel.js`.

## Unmapped (best guesses, for the owner to confirm)

| Builder id | Builder name | Best guess | Why it is not certain |
|---|---|---|---|
| `benchLegs` | Bench Legs | Bench Leg | Only seen as an order line name ("Bench Leg"); singular vs plural. |
| `benchPed` | Bench Pedestal | none known (perhaps Bench Leg) | No DeepCarve name seen. |
| `vase` | Vase | Granite Vase | Only seen as an order line name. |
| `footstone` | Footstone | Flat Marker (or Flush) | "Flat Marker" is an order line name; a footstone is usually a flush marker. |
| `ledger` | Ledger | none known | No DeepCarve name seen. |
| `cross` | Cross | none known | No DeepCarve name seen. |
| `coping` | Coping | none known | No DeepCarve name seen. |
| `pedestal` | Pedestal | none known | No DeepCarve name seen. |
| `columbarium` | Columbarium | none known | No DeepCarve name seen; it is an assembly of several pieces. |
| `custom` | Custom | none (Request for Quote) | A custom outline has no fixed item type. |

## Names that could be confused

- The sample orders say **Bevel Marker** and **Flat Marker**; the quote calculator says **Bevel** and **Flush**.
  `bevel` maps to Bevel and `flush` maps to Flush. Whether Bevel Marker and Flat Marker are the same item types
  under other names is not known.
- **Bench Seat** (sample orders) is probably the same piece as Bench Top, but only Bench Top is mapped.

To add a mapping once the owner confirms it, add the line to `DC_ITEM` in `ui\shapebuilder\sb-corel.js` and move
the row to the Certain table above.
