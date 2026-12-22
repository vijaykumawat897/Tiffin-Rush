// Makes a layout planner page for one city: the planner template filled with the city's roads and
// the picks to start from. Open the page in a browser to edit roads, signals, names and places.
//
//   node Tools/LayoutPlanner/make.js <city source.json> [picks.json] <out.html> [--places <City.places.json>]
//
// city source.json  the full road graph from Tools/osm2city.js (every road the map has)
// picks.json        optional: earlier picks (from the page's "Save picks file") to carry on from
// --places          optional: a game places file (Cities/<Name>.places.json); its restaurants and
//                   fuel stations start the page's places when the picks have none yet
//
// The page keeps your work in the browser (per city name), so reopening it carries on where you
// stopped. Pages hold real map data: keep them out of git (Logs/ is ignored).
const fs = require('fs');
const path = require('path');

const args = process.argv.slice(2);
let placesPath = null;
const pi = args.indexOf('--places');
if (pi >= 0) { placesPath = args[pi + 1]; args.splice(pi, 2); }
if (args.length < 2 || args.length > 3) {
  console.error('usage: node make.js <city source.json> [picks.json] <out.html> [--places <City.places.json>]');
  process.exit(1);
}
const [cityPath, picksPath, outPath] = args.length === 3 ? args : [args[0], null, args[1]];

const city = JSON.parse(fs.readFileSync(cityPath, 'utf8'));
if (!city.name || !city.size || !Array.isArray(city.nodes) || !Array.isArray(city.edges)) throw new Error(cityPath + ' is not a city file');
const picks = picksPath ? JSON.parse(fs.readFileSync(picksPath, 'utf8')) : null;
if (picks && picks.edges && picks.edges.length !== city.edges.length) throw new Error('the picks were made for a different city file');

// Places from a game build: the point a little behind the kerb, on the building's side.
let seed = picks;
if (placesPath) {
  const placed = JSON.parse(fs.readFileSync(placesPath, 'utf8'));
  const point = s => ({ x: +(s.roadPoint.x + s.outward.x * (s.halfWidth + 6)).toFixed(2), z: +(s.roadPoint.y + s.outward.y * (s.halfWidth + 6)).toFixed(2) });
  seed = seed || {};
  if (!seed.restaurants && placed.restaurants) seed.restaurants = placed.restaurants.map(r => ({ name: r.name, ...point(r.spot) }));
  if (!seed.pumps && placed.pumps) seed.pumps = placed.pumps.map(r => ({ name: r.name, ...point(r.spot) }));
}

const template = fs.readFileSync(path.join(__dirname, 'planner.html'), 'utf8');
const fill = (text, mark, value) => {
  if (text.split(mark).length !== 2) throw new Error('template is missing ' + mark);
  return text.replace(mark + 'null', () => JSON.stringify(value));
};
let page = fill(template, '/*CITY*/', city);
page = seed ? fill(page, '/*PICKS*/', seed) : page;
fs.writeFileSync(outPath, page);
const n = k => seed && seed[k] ? seed[k].length : 0;
console.log(`${outPath}: ${city.name}, ${city.edges.length} roads` + (seed ? `, starting from ${seed.edges ? 'your picks' : 'every road'}` +
  ` (${n('restaurants')} restaurants, ${n('pumps')} fuel stations, ${n('roadNames')} road names, ${n('areas')} areas)` : ', every road kept'));
