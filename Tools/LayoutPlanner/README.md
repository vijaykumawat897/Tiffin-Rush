# Layout planner

A browser page for planning a city map for Tiffin Rush. On top of a real road network
you can:

- keep or drop roads, draw new ones and set each road's width (7 m lane, 11 m road, 15 m divided road)
- mark divider gaps and traffic signals
- name roads and residential areas
- place restaurants and fuel stations and name them

The game then builds exactly that map.

## Files

| File | What it is |
| --- | --- |
| `planner.html` | The page template. It holds no map data, so don't open it directly. |
| `make.js` | Fills the template with one city's roads and your saved picks, making a page you can open. |
| `../osm2city.js` | Turns an OpenStreetMap export into a city source file: every road, in local metres. |
| `../roadpicks2city.js` | Applies your picks to the city source and writes the game's city file. |

Pages, sources and picks hold real map data. Keep them in `Logs/` (git ignores it) and
never commit them. Only the city file the game reads goes in the repo.

## Making a map

1. **Export the area** from openstreetmap.org (Export, then a box about 1.2 km across) and save the `.osm` file.
2. **Make the city source:**
   ```
   node Tools/osm2city.js map.osm Logs/<city>_city_source.json <Name> <centreX> <centreY> <size>
   ```
3. **Make the planner page:**
   ```
   node Tools/LayoutPlanner/make.js Logs/<city>_city_source.json Logs/<city>_planner.html
   ```
   To carry on from earlier work, add your picks file after the source. To start from the
   restaurants and pumps a build already chose, add `--places Assets/_Project/Cities/<Name>.places.json`.
4. **Plan the map.** Open the page in a browser. Your work is saved in the browser as you go,
   per city name, so reopening the page carries on where you stopped. When you're done, press
   **Save picks file** and move the file to `Logs/<city>_picks.json`.
5. **Write the game's city file:**
   ```
   node Tools/roadpicks2city.js Logs/<city>_city_source.json Logs/<city>_picks.json Assets/_Project/Cities/<Name>.json
   ```
   It cleans up the road graph and prints anything it could not place. Fix any listed
   problems in the planner and repeat.
6. **Rebuild the scenes** with Tiffin Rush > Build All Cities, or in batch mode with
   `PrototypeSceneBuilder.BuildAndCapture`. Customers and the rider's home are still chosen
   by the build. Their spots are saved in `<Name>.places.json` and chosen afresh whenever the
   city file changes.

A new city also needs a scene builder entry next to Jaipur's in
`Assets/_Project/Editor/PrototypeSceneBuilder.City.cs`, which sets the scene path, the
city file and the made-up names its colonies fall back on.

## What the picks file holds

```
edges        type per source road: 0 = dropped, 7 / 11 / 15 = kept at that width
drawn        [{ pts: [[x, z]...], width }]   roads you drew
gaps         [[x, z]...]                      divider gaps
signals      [[x, z]...]                      traffic signals (snap to the nearest junction)
roadNames    [{ name, segs: [[ax, az, bx, bz]...] }]
areas        [{ name, pts: [[x, z]...] }]
restaurants  [{ name, x, z }]                 the point beside the road where the building goes
pumps        [{ name, x, z }]
```

All positions are metres from the map's south-west corner, the same as in the game.
