// Turns an OpenStreetMap export into a Tiffin Rush city file (roads as a graph, in metres).
// Usage: node Tools/osm2city.js <map.osm> <out.json> <name> <centreX> <centreY> <size>
//   centreX / centreY: box centre in metres from the export's south-west corner (the area
//   picker prints these); size: box side in metres.
// The output has no latitude/longitude: only local metres, origin at the box's SW corner.
const fs = require('fs');
const [, , inPath, outPath, cityName, cxArg, cyArg, sizeArg] = process.argv;
const CX = +cxArg, CY = +cyArg, SIZE = +sizeArg;
const xml = fs.readFileSync(inPath, 'utf8');

const WIDTH = { trunk: 14, primary: 12, secondary: 11, tertiary: 9, unclassified: 7, residential: 7, living_street: 6 };
const KIND = t => t && t.replace('_link', '') in WIDTH ? t.replace('_link', '') : null;
const MERGE = 10;        // junctions closer than this become one (metres)
const SIMPLIFY = 2.5;    // Douglas-Peucker tolerance for curves
const MIN_SEG = 14;      // bend points closer than this to a neighbour are dropped
const STUB = 35;         // dead-end lanes shorter than this are trimmed

// ---- parse and project
const [minlat, minlon, maxlat, maxlon] = /<bounds minlat="([\d.]+)" minlon="([\d.]+)" maxlat="([\d.]+)" maxlon="([\d.]+)"/.exec(xml).slice(1).map(Number);
const lat0 = (minlat + maxlat) / 2, mLat = 111320, mLon = 111320 * Math.cos(lat0 * Math.PI / 180);
const x0 = CX - SIZE / 2, y0 = CY - SIZE / 2;
const pos = new Map();
for (const m of xml.matchAll(/<node id="(\d+)"[^>]*lat="([-\d.]+)" lon="([-\d.]+)"/g))
  pos.set(m[1], [(+m[3] - minlon) * mLon - x0, (+m[2] - minlat) * mLat - y0]);
const ways = [];
for (const m of xml.matchAll(/<way id="(\d+)"[^>]*>([\s\S]*?)<\/way>/g)) {
  const tags = {}; for (const t of m[2].matchAll(/<tag k="([^"]+)" v="([^"]*)"/g)) tags[t[1]] = t[2];
  const kind = KIND(tags.highway); if (!kind || tags.area === 'yes') continue;
  ways.push({ kind, refs: [...m[2].matchAll(/<nd ref="(\d+)"/g)].map(x => x[1]).filter(r => pos.has(r)) });
}

// ---- clip every way to the box (cut points become new nodes)
const inside = p => p[0] >= 0 && p[0] <= SIZE && p[1] >= 0 && p[1] <= SIZE;
let cutId = 0;
function clipPoint(a, b) { // point where segment a->b crosses the box edge (a inside, b outside)
  let lo = 0, hi = 1;
  for (let i = 0; i < 30; i++) { const t = (lo + hi) / 2; const p = [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t]; inside(p) ? lo = t : hi = t; }
  return [a[0] + (b[0] - a[0]) * lo, a[1] + (b[1] - a[1]) * lo];
}
const pieces = [];
for (const w of ways) {
  let cur = [];
  for (let i = 0; i < w.refs.length; i++) {
    const id = w.refs[i], p = pos.get(id), inP = inside(p);
    const prevId = w.refs[i - 1], prev = prevId && pos.get(prevId);
    if (inP) {
      if (prev && !inside(prev)) { const c = 'cut' + cutId++; pos.set(c, clipPoint(p, prev)); cur.push(c); }
      cur.push(id);
    } else if (prev && inside(prev)) {
      const c = 'cut' + cutId++; pos.set(c, clipPoint(prev, p)); cur.push(c);
      if (cur.length > 1) pieces.push({ kind: w.kind, refs: cur }); cur = [];
    }
  }
  if (cur.length > 1) pieces.push({ kind: w.kind, refs: cur });
}

// ---- merge nearby junctions (nodes shared by several ways, or ends)
const uses = new Map();
for (const p of pieces) p.refs.forEach((r, i) => uses.set(r, (uses.get(r) || 0) + (i === 0 || i === p.refs.length - 1 ? 2 : 1)));
const isJunction = r => (uses.get(r) || 0) >= 2;
const juncs = [...uses.keys()].filter(isJunction);
const parent = new Map(juncs.map(j => [j, j]));
const find = j => { while (parent.get(j) !== j) j = parent.get(j); return j; };
const d2 = (a, b) => (a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2;
const grid = new Map(); const key = (x, y) => Math.floor(x / MERGE) + ',' + Math.floor(y / MERGE);
for (const j of juncs) { const p = pos.get(j); const k = key(p[0], p[1]); (grid.get(k) || grid.set(k, []).get(k)).push(j); }
for (const j of juncs) {
  if (j.startsWith('cut')) continue; // never merge the box-edge cut points
  const p = pos.get(j), gx = Math.floor(p[0] / MERGE), gy = Math.floor(p[1] / MERGE);
  for (let dx = -1; dx <= 1; dx++) for (let dy = -1; dy <= 1; dy++)
    for (const o of grid.get((gx + dx) + ',' + (gy + dy)) || [])
      if (o !== j && !o.startsWith('cut') && d2(p, pos.get(o)) < MERGE * MERGE) parent.set(find(o), find(j));
}
const groups = new Map();
for (const j of juncs) { const r = find(j); (groups.get(r) || groups.set(r, []).get(r)).push(j); }
for (const [r, members] of groups) {
  const c = members.reduce((s, m) => [s[0] + pos.get(m)[0] / members.length, s[1] + pos.get(m)[1] / members.length], [0, 0]);
  pos.set('J' + r, c);
}
const jid = r => 'J' + find(r);

// ---- split pieces into chains between junctions, simplify their curves
function dp(pts, tol) {
  if (pts.length < 3) return pts;
  const [a, b] = [pts[0], pts[pts.length - 1]];
  let best = -1, bi = 0;
  for (let i = 1; i < pts.length - 1; i++) {
    const p = pts[i], dx = b[0] - a[0], dy = b[1] - a[1], L = Math.hypot(dx, dy) || 1;
    const d = Math.abs((p[0] - a[0]) * dy - (p[1] - a[1]) * dx) / L;
    if (d > best) { best = d; bi = i; }
  }
  if (best <= tol) return [a, b];
  return dp(pts.slice(0, bi + 1), tol).slice(0, -1).concat(dp(pts.slice(bi), tol));
}
let chains = []; // {kind, a, b, pts:[[x,y]...]} a/b = junction ids, pts includes ends
for (const p of pieces) {
  let start = 0;
  for (let i = 1; i < p.refs.length; i++) {
    if (!isJunction(p.refs[i])) continue;
    const a = jid(p.refs[start]), b = jid(p.refs[i]);
    const mid = p.refs.slice(start + 1, i).map(r => pos.get(r));
    if (a !== b) chains.push({ kind: p.kind, a, b, pts: [pos.get(a), ...mid, pos.get(b)] });
    start = i;
  }
}
// One chain per junction pair (dual mapping of the same road).
const seen = new Set();
chains = chains.filter(c => { const k = [c.a, c.b].sort().join('|'); if (seen.has(k)) return false; seen.add(k); return true; });
for (const c of chains) {
  let pts = dp(c.pts, SIMPLIFY);
  // drop bends that make very short segments (keep the ends)
  let changed = true;
  while (changed && pts.length > 2) {
    changed = false;
    for (let i = 1; i < pts.length - 1; i++)
      if (Math.sqrt(d2(pts[i], pts[i - 1])) < MIN_SEG || Math.sqrt(d2(pts[i], pts[i + 1])) < MIN_SEG) { pts.splice(i, 1); changed = true; break; }
  }
  c.pts = pts;
  c.len = pts.slice(1).reduce((s, p, i) => s + Math.sqrt(d2(p, pts[i])), 0);
}

// ---- trim short dead ends (twice, so a stub on a stub goes too), keep the biggest connected part
const degree = () => { const d = new Map(); for (const c of chains) { d.set(c.a, (d.get(c.a) || 0) + 1); d.set(c.b, (d.get(c.b) || 0) + 1); } return d; };
const atEdge = id => { const p = pos.get(id); return p[0] < 1 || p[1] < 1 || p[0] > SIZE - 1 || p[1] > SIZE - 1; };
for (let pass = 0; pass < 2; pass++) {
  const d = degree();
  chains = chains.filter(c => !((d.get(c.a) === 1 && !atEdge(c.a) || d.get(c.b) === 1 && !atEdge(c.b)) && c.len < STUB));
}
// Roads that only touch the box edge for a few metres are noise.
chains = chains.filter(c => !((atEdge(c.a) || atEdge(c.b)) && c.len < 20));
{
  const adj = new Map(); for (const c of chains) { (adj.get(c.a) || adj.set(c.a, []).get(c.a)).push(c.b); (adj.get(c.b) || adj.set(c.b, []).get(c.b)).push(c.a); }
  const comp = new Map(); let best = null, bestSize = 0;
  for (const s of adj.keys()) {
    if (comp.has(s)) continue; const stack = [s], members = []; comp.set(s, s);
    while (stack.length) { const u = stack.pop(); members.push(u); for (const v of adj.get(u)) if (!comp.has(v)) { comp.set(v, s); stack.push(v); } }
    if (members.length > bestSize) { bestSize = members.length; best = s; }
  }
  chains = chains.filter(c => comp.get(c.a) === best);
}

// ---- output graph: nodes (junctions + bend points), edges with a road kind and width
const nodes = [], index = new Map();
const nodeOf = (k, p) => { if (!index.has(k)) { index.set(k, nodes.length); nodes.push(p); } return index.get(k); };
const edges = [];
let bend = 0;
for (const c of chains) {
  let prev = nodeOf(c.a, pos.get(c.a));
  for (let i = 1; i < c.pts.length; i++) {
    const cur = i === c.pts.length - 1 ? nodeOf(c.b, pos.get(c.b)) : nodeOf('B' + bend++, c.pts[i]);
    edges.push({ a: prev, b: cur, kind: c.kind, width: WIDTH[c.kind] });
    prev = cur;
  }
}
const round = v => Math.round(v * 100) / 100;
const out = {
  name: cityName, size: SIZE,
  attribution: 'Map data (c) OpenStreetMap contributors, ODbL',
  nodes: nodes.map(p => ({ x: round(p[0]), z: round(p[1]) })),
  edges
};
fs.writeFileSync(outPath, JSON.stringify(out));
const km = chains.reduce((s, c) => s + c.len, 0) / 1000;
const deg = degree(); let j = 0, dead = 0; for (const v of deg.values()) { if (v >= 3) j++; if (v === 1) dead++; }
const byKind = {}; for (const c of chains) byKind[c.kind] = (byKind[c.kind] || 0) + c.len / 1000;
console.log(`${cityName}: ${nodes.length} nodes, ${edges.length} edges, ${km.toFixed(1)} km of road, ${j} junctions, ${dead} dead ends`);
console.log(Object.entries(byKind).map(([k, v]) => `${k} ${v.toFixed(1)} km`).join(', '));
