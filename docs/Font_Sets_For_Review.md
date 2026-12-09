# Font sets for review (2026-12-04)

Starter font sets for **Lettering > Apply font set…**, built from the MLC fonts in
`Documents\DeepCarve\Fonts\MLC57` (89 font files; only their family names were read).
As decided: a roman font for the names in most sets, Vermarco (the more popular) or Elbreco for the epitaph,
and a more detailed or decorative font for the family name.

- The add-on ships them in `ui\data\font-sets.json`. The shop's own copy is
  `Documents\DeepCarve\Lettering\font-sets.json`. **Lettering > Edit font sets** makes that copy the first time and
  opens it in Notepad. Each set has `name`, `familyName`, `names`, `dates`, `epitaph` and `why`. Font names
  are written as CorelDRAW lists them. Leave a font empty (`""`) to keep that line's font.
- The tool guesses which line is the family name, names, dates and epitaph from the letter size and the words
  (years and dashes mean dates, sentence-like lines mean epitaph). The designer can correct each line before
  anything changes. Letter heights stay the same unless "Keep each line's letter height" is unticked.

| # | Set | Family name | Names | Dates | Epitaph | Why |
|---|---|---|---|---|---|---|
| 1 | Classic Roman | MLC Roman Bold SS | MLC Classic Roman SR | MLC Classic Roman SR | MLC Vermarco SR | Safe everyday stone: a bold roman family name, classic roman names and a Vermarco epitaph. |
| 2 | Old English | MLC Old English SR | MLC Modified Roman SR | MLC Vermarco SR | MLC Vermarco SR | Traditional look: an Old English family name over plain roman names. |
| 3 | Shadow outline | MLC Shadow Outline SS | MLC Modified Roman SR | MLC Modified Roman SR | MLC Vermarco SR | A shadowed family name with depth that stands out on a large die. |
| 4 | Double outline | MLC Double Outline SKS 2in-3.5in | MLC Modified Roman SKS 1.25in-3.5in | MLC Modified Roman SKS .75in-1in | MLC Vermarco SKS | Detailed double-outline family name; the SKS fonts come sized for each line. |
| 5 | Polished edge | MLC Polished Edge SKS 2in-3in | MLC Modified Roman SKS 1.25in-3.5in | MLC Modified Roman SKS .75in-1in | MLC Vermarco SKS | Polished-edge family name for a frosted panel, with matching SKS roman. |
| 6 | Lombardic | MLC Lombardic FAH | MLC Classic Roman FAH | MLC Classic Roman FAH | MLC Elbreco SS | Old-world ornate capitals with a calm roman and an Elbreco epitaph. |
| 7 | Rose Deco | MLC Rose Deco SS | MLC Modified Roman Sans SS | MLC Modified Roman Sans SS | MLC Elbreco SS | Decorative family name for floral designs; SS fonts all the way through. |
| 8 | Art-Line | MLC Art-Line CR | MLC De Luxe Roman SR | MLC Vermarco CR | MLC Vermarco CR | Line-art family name for a lighter, upscale look. |
| 9 | Condensed roman | MLC Roman Bold SS | MLC Condensed Roman SR | MLC Condensed Roman SR | MLC Vermarco SR | For long names or narrow tablets: condensed roman fits more letters. |
| 10 | Presto cut | MLC Triple Outline PC | MLC Modified Roman PC 1.25in-1.75in | MLC Modified Roman PC .75in-1in | MLC Vermarco PC | All PC fonts from one maker, sized for each line. |
| 11 | Uncial | MLC Uncial Gothic SR | MLC Special Roman 2 SR | MLC Special Roman 2 SR | MLC Elbreco SS | Celtic feel for Irish and Scottish families. |
| 12 | Script family name | MLC Formal Script SS Original | MLC Classic Roman SR | MLC Classic Roman SR | MLC Vermarco SR | Soft script family name over clear roman names. |
| 13 | Broad double outline | MLC Broad Double Outline CR | MLC Modified Roman SR | MLC Modified Roman SR | MLC Vermarco CR | Heavy outlined family name that reads from the road on wide monuments. |
| 14 | Frosted bar | MLC Frosted Bar ERP | MLC Modified Roman SR | MLC Modified Roman SR | MLC Vermarco SR | Frosted-bar family name for a bold, modern panel. |
| 15 | Modern sans | MLC Modern Outline DGW | MLC Commercial Gothic SS | MLC Commercial Gothic SS | MLC Elbreco SS | Clean modern look. This is the only set without a roman (veterans, modern designs). |

## Owner's answers (2026-12-04)

1. Vermarco: each set uses the version that matches the rest of the set (SR, SKS, PC or CR).
2. Dates: generally the same font as the names. Sets 2 (Old English) and 8 (Art-Line) mix it up: their dates use
   the epitaph's Vermarco.
3. Sets 12 (script family name) and 15 (no roman) stay.
4. Size-range fonts: the lettering check warns only below the low end of the range (no warning above it).

## Smallest size per font (starter values to review)

These are in `ui\data\font-minimums.json` (the shop's copy: `Documents\DeepCarve\Lettering\font-minimums.json`, edited
with **Lettering > Smallest size per font…**). Fonts whose names give a size range use the low end of it. Fonts
that are not listed have no smallest size of their own. Only the shop minimum per cut type applies to them
(Settings > Lettering).

| Font | Smallest letter height |
|---|---|
| MLC Vermarco SR / SKS / PC / CR, MLC Elbreco SS | 0.375 in |
| MLC Old English SR / SKS, MLC Lombardic FAH, MLC Uncial Gothic SR, MLC Formal Script SS (both) | 0.75 in |
| MLC Shadow Outline SS / SKS, MLC Rose Deco SS, MLC Art-Line CR / ERP, MLC Frosted Bar ERP, MLC Modern Outline DGW | 1 in |
| MLC Broad Double Outline CR, MLC Triple Outline PC | 1.5 in |
| Any "… .75in-1in", "… 1.25in-3.5in", "… 2in-3.5in" font | the low end of its range |
