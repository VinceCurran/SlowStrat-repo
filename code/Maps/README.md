# Map files

The bot loads its map from `Maps/ireland.json` at startup. To use another file, set `MapFile`
(in `appsettings.json` or as an environment variable) to a path relative to the app folder, or an absolute path.

If anything in the file is wrong, the bot refuses to start and lists every problem it found:
duplicate names, borders that name a place that doesn't exist, links of 0 days or less,
two provinces on the same grid cell, or places that can't be reached from the rest of the map.

**Don't rename places in a running game.** Saved games store where everyone is by place name,
so a renamed tricha cét would leave its occupants nowhere. Start a new game after renaming.

## Layout

```jsonc
{
  "name": "Ireland",          // shown at the top of "show map"
  "linkDays": 1.0,            // default travel days for a link that doesn't give its own

  // Reusable shapes for a tuath. Cell names are suffixes: tuath "Fernmag" with layout "five"
  // gets tricha cét "Fernmag Lár", "Fernmag Thuaidh" and so on. Links join two cells, linkDays apart.
  "layouts": {
    "five": { "cells": ["Lár", "Thuaidh", "Theas", "Thiar", "Thoir"],
              "links": [["Lár", "Thuaidh"], ["Lár", "Theas"], ...] }
  },

  "provinces": [
    { "name": "Ulaidh", "abbrev": "ULA",   // abbrev: 1 to 3 letters, shown on the overview grid
      "row": 0, "col": 4,                  // position on the "show map" grid
      "terrain": "Plain",                  // Plain, Mountain, Marsh, Forest or Coast
      "tuatha": [
        // A tuath built from a layout. terrain defaults to the province's.
        { "name": "Dál nAraide", "terrain": "Plain", "layout": "five" },

        // Or a tuath with its own shape: full names, optional terrain and days per link.
        { "name": "Leth Cathail",
          "trichaCeata": [ { "name": "Leth Cathail Lár" }, { "name": "Inis Cumhscraigh", "terrain": "Coast" } ],
          "links": [ { "from": "Leth Cathail Lár", "to": "Inis Cumhscraigh", "days": 1.5 } ] }
      ] }
  ],

  // Roads between tuatha and between provinces, by full tricha cét name. Every link works both ways.
  "borders": [
    { "from": "Dál nAraide Theas", "to": "Uí Echach Coba Thuaidh", "days": 1.5 }
  ]
}
```

The Ireland map uses 1.0 days inside a tuath, 1.5 between tuatha and 2.0 between provinces.
Every place name must be unique across provinces, tuatha and tricha cét.
