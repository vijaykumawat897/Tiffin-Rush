// Applies road picks from the road picker page (Logs/road_picker.html) to a city file.
//
//   node Tools/roadpicks2city.js <city.json> <picks.json> <out.json>
//
// picks.json: { edges: [type per city edge, 0 = dropped], drawn: [{ pts: [[x, z]...], width }],
//              gaps: [[x, z]...], signals: [[x, z]...] }
// gaps and signals (optional) are hand-placed divider gaps and traffic lights; when present the
// game uses them instead of placing its own.
// roadNames (optional): [{ name, segs: [[ax, az, bx, bz]...] }], the stretches of road each name
// covers; areas (optional): [{ name, pts: [[x, z]...] }], outlines of named residential areas.
// They come out as roadNames + edgeName (a name index per edge, -1 = none) and areas with flat
// [x, z, x, z...] outlines.
// restaurants, pumps (optional): [{ name, x, z }], planned places: the point beside the road where
// the building goes. When present the game builds exactly these instead of choosing spots itself.
// Types are road widths: 7 (colony lane), 11 (road with a centre line), 15 (divided road).
// The result is a clean road graph: drawn roads joined where they cross or touch other roads,
// ends that stop just short of a road snapped onto it, junctions closer than a few metres
// merged, and only the largest connected network kept.
const fs = require('fs');
const [cityPath, picksPath, outPath] = process.argv.slice(2);
if (!outPath) { console.error('usage: node roadpicks2city.js <city.json> <picks.json> <out.json>'); process.exit(1); }
const city = JSON.parse(fs.readFileSync(cityPath, 'utf8'));
const picks = JSON.parse(fs.readFileSync(picksPath, 'utf8'));
if (picks.edges.length !== city.edges.length) throw new Error('picks do not match this city file');

const MERGE = 4;        // points closer than this are one node
const SNAP = 8;         // a loose end this close to another road's edge is joined to it
const ON_ROAD = 1;      // a node within a road's asphalt plus this splits the road there
const WALL_GAP = 2;     // road edge + footpath stay this far inside the boundary wall
const MIN_EDGE = 8;     // shorter edges are collapsed into a junction
const MIN_STUB = 12;    // shorter dead ends are dropped
const STRAIGHT = Math.cos(4 * Math.PI / 180);
const KIND = { 7: 'lane', 11: 'main', 15: 'divided' };

const dist = (p, q) => Math.hypot(p[0] - q[0], p[1] - q[1]);
function project(p, a, b) {
  const dx = b[0] - a[0], dz = b[1] - a[1], l2 = dx * dx + dz * dz || 1e-9;
  const t = Math.max(0, Math.min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dz) / l2));
  const q = [a[0] + t * dx, a[1] + t * dz];
  return { t, q, d: dist(p, q) };
}
const polyDist = (p, pts) => Math.min(...pts.slice(1).map((q, k) => project(p, pts[k], q).d));

// ---- 1. Drawn roads, minus any that retrace another drawn road (the wider one wins).
let drawn = picks.drawn.filter(r => r.pts.length >= 2);
const covered = (r, s) => r.pts.every(p => polyDist(p, s.pts) < 3);
drawn = drawn.filter((r, i) => !drawn.some((s, j) => j !== i && covered(r, s) &&
  (s.width > r.width || (s.width === r.width && j < i && covered(s, r)))));
const dropDrawn = picks.drawn.length - drawn.length;

// ---- 2. Segments: kept city roads (unless a drawn road runs over them) and drawn roads.
const segs = [];
let overdrawn = 0;
city.edges.forEach((e, i) => {
  const w = picks.edges[i]; if (!w) return;
  const a = [city.nodes[e.a].x, city.nodes[e.a].z], b = [city.nodes[e.b].x, city.nodes[e.b].z];
  const mid = [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2];
  if (drawn.some(r => [a, mid, b].every(p => polyDist(p, r.pts) < 4))) { overdrawn++; return; }
  segs.push({ a, b, w });
});
drawn.forEach(r => r.pts.slice(1).forEach((q, k) => segs.push({ a: r.pts[k].slice(), b: q.slice(), w: r.width })));

// ---- 3. Nodes: merge nearby points.
const nodes = [];
function nodeAt(p) {
  for (let i = 0; i < nodes.length; i++) if (dist(nodes[i], p) < MERGE) return i;
  nodes.push(p.slice()); return nodes.length - 1;
}
let edges = segs.map(s => ({ a: nodeAt(s.a), b: nodeAt(s.b), w: s.w })).filter(e => e.a !== e.b);
const P = i => nodes[i];

// ---- 3b. Keep every road (with its footpath) inside the boundary wall.
function insetFromWall() {
  const widest = new Array(nodes.length).fill(0);
  edges.forEach(e => { widest[e.a] = Math.max(widest[e.a], e.w); widest[e.b] = Math.max(widest[e.b], e.w); });
  let moved = 0;
  nodes.forEach((p, n) => {
    if (!widest[n]) return;
    const m = widest[n] / 2 + 1.5 + WALL_GAP;
    const q = [Math.max(m, Math.min(city.size - m, p[0])), Math.max(m, Math.min(city.size - m, p[1]))];
    if (q[0] !== p[0] || q[1] !== p[1]) { nodes[n] = q; moved++; }
  });
  return moved;
}
const inset = insetFromWall();

// ---- 4. Loose ends that stop just short of a road: join them to it.
function degrees() { const d = new Array(nodes.length).fill(0); edges.forEach(e => { d[e.a]++; d[e.b]++; }); return d; }
let snapped = 0;
{
  const deg = degrees();
  for (let n = 0; n < nodes.length; n++) {
    if (deg[n] !== 1) continue;
    const p = P(n);
    if (Math.min(p[0], p[1], city.size - p[0], city.size - p[1]) < 6 + 7.5 + 1.5 + WALL_GAP) continue; // runs to the wall
    const own = edges.find(e => e.a === n || e.b === n), other = own.a === n ? own.b : own.a;
    const dir = [p[0] - P(other)[0], p[1] - P(other)[1]], dl = Math.hypot(...dir);
    let best = null;
    edges.forEach(e => {
      if (e === own || e.a === n || e.b === n) return;
      const r = project(p, P(e.a), P(e.b));
      if (r.d >= e.w / 2 + SNAP) return;
      // Only join roads ahead of the loose end (or right beside it), not ones behind it.
      const ahead = ((r.q[0] - p[0]) * dir[0] + (r.q[1] - p[1]) * dir[1]) / dl;
      if (ahead < -2) return;
      if (!best || r.d < best.d) best = { ...r, e };
    });
    if (!best) continue;
    const ends = [best.e.a, best.e.b].filter(m => dist(P(m), best.q) < MERGE * 1.5);
    if (ends.length) { const m = ends[0]; edges.forEach(e => { if (e.a === n) e.a = m; if (e.b === n) e.b = m; }); }
    else nodes[n] = best.q;
    snapped++;
  }
  edges = edges.filter(e => e.a !== e.b);
}

// ---- 5. Split roads where they cross, and where a node sits on a road's middle.
function crossPoint(a, b, c, d) {
  const r = [b[0] - a[0], b[1] - a[1]], s = [d[0] - c[0], d[1] - c[1]];
  const den = r[0] * s[1] - r[1] * s[0]; if (Math.abs(den) < 1e-9) return null;
  const t = ((c[0] - a[0]) * s[1] - (c[1] - a[1]) * s[0]) / den, u = ((c[0] - a[0]) * r[1] - (c[1] - a[1]) * r[0]) / den;
  return t > 0.001 && t < 0.999 && u > 0.001 && u < 0.999 ? [a[0] + t * r[0], a[1] + t * r[1]] : null;
}
let crossings = 0, joinedOnRoad = 0;
const widestAt = n => edges.reduce((w, e) => e.a === n || e.b === n ? Math.max(w, e.w) : w, 0);
for (let changed = true, guard = 0; changed && guard < 100000; guard++) {
  changed = false;
  for (let i = 0; i < edges.length && !changed; i++) {
    const e = edges[i];
    // A node inside this road's asphalt (a lane ending on it, or a junction drawn a little off
    // the road's line): pull it onto the centre line and make it a junction.
    for (let n = 0; n < nodes.length; n++) {
      if (n === e.a || n === e.b) continue;
      const r = project(P(n), P(e.a), P(e.b));
      if (r.d >= e.w / 2 + ON_ROAD || r.t <= 0.02 || r.t >= 0.98) continue;
      // A junction of wider roads stays put, but a dead end of any road joins the road it stops on.
      if (r.d > 0.5) { if (widestAt(n) >= e.w && edges.filter(f => f.a === n || f.b === n).length > 1) continue; nodes[n] = r.q; joinedOnRoad++; }
      edges.splice(i, 1, { a: e.a, b: n, w: e.w }, { a: n, b: e.b, w: e.w }); changed = true; break;
    }
    if (changed) break;
    for (let j = i + 1; j < edges.length; j++) {
      const f = edges[j];
      if (f.a === e.a || f.a === e.b || f.b === e.a || f.b === e.b) continue;
      const x = crossPoint(P(e.a), P(e.b), P(f.a), P(f.b)); if (!x) continue;
      const n = nodeAt(x); crossings++;
      const parts = [];
      for (const g of [e, f]) { if (n !== g.a) parts.push({ a: g.a, b: n, w: g.w }); if (n !== g.b) parts.push({ a: n, b: g.b, w: g.w }); }
      edges.splice(j, 1); edges.splice(i, 1); edges.push(...parts); changed = true; break;
    }
  }
}

// ---- 6. Collapse very short edges into one junction, and drop duplicate edges.
function dedupe() {
  const seen = new Map();
  edges.filter(e => e.a !== e.b).forEach(e => {
    const k = Math.min(e.a, e.b) + '-' + Math.max(e.a, e.b), o = seen.get(k);
    if (!o || e.w > o.w) seen.set(k, e);
  });
  edges = [...seen.values()];
}
let collapsed = 0;
for (let changed = true; changed;) {
  changed = false; dedupe();
  const deg = degrees();
  for (const e of edges) {
    if (dist(P(e.a), P(e.b)) >= MIN_EDGE) continue;
    // Keep the busier node where it is (or the one on the map edge); merge the other into it.
    const keepA = deg[e.a] >= deg[e.b];
    const k = keepA ? e.a : e.b, m = keepA ? e.b : e.a;
    if (deg[e.a] === deg[e.b]) nodes[k] = [(P(e.a)[0] + P(e.b)[0]) / 2, (P(e.a)[1] + P(e.b)[1]) / 2];
    edges.forEach(f => { if (f.a === m) f.a = k; if (f.b === m) f.b = k; });
    collapsed++; changed = true; break;
  }
}

// ---- 7. Straighten: drop bend points on nearly straight runs of one road type.
let straightened = 0;
for (let changed = true; changed;) {
  changed = false;
  const at = new Map(); edges.forEach(e => { [e.a, e.b].forEach(n => (at.get(n) || at.set(n, []).get(n)).push(e)); });
  for (const [n, es] of at) {
    if (es.length !== 2 || es[0].w !== es[1].w) continue;
    const o1 = es[0].a === n ? es[0].b : es[0].a, o2 = es[1].a === n ? es[1].b : es[1].a;
    if (o1 === o2) continue;
    const d1 = [P(n)[0] - P(o1)[0], P(n)[1] - P(o1)[1]], d2 = [P(o2)[0] - P(n)[0], P(o2)[1] - P(n)[1]];
    if ((d1[0] * d2[0] + d1[1] * d2[1]) / (Math.hypot(...d1) * Math.hypot(...d2)) < STRAIGHT) continue;
    edges = edges.filter(e => e !== es[0] && e !== es[1]); edges.push({ a: o1, b: o2, w: es[0].w });
    straightened++; changed = true; break;
  }
}
dedupe();

// ---- 8. Keep the largest connected network, then drop tiny dead ends.
function largest() {
  const adj = new Map(); edges.forEach(e => { (adj.get(e.a) || adj.set(e.a, []).get(e.a)).push(e.b); (adj.get(e.b) || adj.set(e.b, []).get(e.b)).push(e.a); });
  const comp = new Map(); let best = -1, bestLen = -1, c = 0;
  for (const s of adj.keys()) {
    if (comp.has(s)) continue; const stack = [s]; comp.set(s, c);
    while (stack.length) { const v = stack.pop(); for (const w of adj.get(v)) if (!comp.has(w)) { comp.set(w, c); stack.push(w); } }
    const len = edges.filter(e => comp.get(e.a) === c).reduce((t, e) => t + dist(P(e.a), P(e.b)), 0);
    if (len > bestLen) { bestLen = len; best = c; } c++;
  }
  const before = edges.length; edges = edges.filter(e => comp.get(e.a) === best); return before - edges.length;
}
const cutOff = largest();
let stubs = 0;
for (let changed = true; changed;) {
  const deg = degrees(); const before = edges.length;
  edges = edges.filter(e => !((deg[e.a] === 1 || deg[e.b] === 1) && dist(P(e.a), P(e.b)) < MIN_STUB));
  stubs += before - edges.length; changed = edges.length !== before;
}

insetFromWall(); // merges above may have nudged a node back towards the wall

// ---- 8b. Hand-placed markers: traffic signals snap to the nearest junction, divider gaps to the
// nearest node on a divided road (or split the road there).
let marked = null;
if (picks.gaps || picks.signals) {
  marked = { gaps: [], signals: [], dropped: [] };
  const live = () => [...new Set(edges.flatMap(e => [e.a, e.b]))];
  const nearestNode = (p, r, ok) => { let best = -1, bd = r; for (const n of live()) { const d = dist(P(n), p); if (d < bd && (!ok || ok(n))) { bd = d; best = n; } } return best; };
  const onDivided = n => edges.some(e => (e.a === n || e.b === n) && e.w >= 13);
  for (const p of picks.signals || []) {
    const deg = degrees(), n = nearestNode(p, 15, m => deg[m] >= 3);
    if (n < 0) marked.dropped.push('signal at ' + p.map(Math.round) + ' (no junction within 15 m)');
    else if (!marked.signals.includes(n)) marked.signals.push(n);
  }
  for (const p of picks.gaps || []) {
    let n = nearestNode(p, 6, onDivided);
    if (n < 0) {
      let best = null;
      edges.forEach(e => { if (e.w < 13) return; const r = project(p, P(e.a), P(e.b)); if (r.d < e.w / 2 + 4 && (!best || r.d < best.d)) best = { ...r, e }; });
      if (!best) { marked.dropped.push('gap at ' + p.map(Math.round) + ' (not on a divided road)'); continue; }
      const e = best.e;
      if (dist(best.q, P(e.a)) < MIN_EDGE) n = e.a;
      else if (dist(best.q, P(e.b)) < MIN_EDGE) n = e.b;
      else { nodes.push(best.q); n = nodes.length - 1; edges.splice(edges.indexOf(e), 1, { a: e.a, b: n, w: e.w }, { a: n, b: e.b, w: e.w }); }
    }
    if (!marked.gaps.includes(n)) marked.gaps.push(n);
  }
}

// ---- 9. Check the result: every crossing is a junction, no road ends inside another's asphalt
// without joining it, no two roads overlap side by side, and nothing reaches past the wall.
const problems = [];
edges.forEach((e, i) => {
  const ew = e.w / 2 + 1.5 + WALL_GAP - 0.01;
  [e.a, e.b].forEach(n => { const p = P(n); if (Math.min(p[0], p[1], city.size - p[0], city.size - p[1]) < ew) problems.push('past the wall at ' + p.map(v => v.toFixed(0))); });
  edges.forEach((f, j) => {
    if (j <= i) return;
    const shared = [f.a, f.b].filter(n => n === e.a || n === e.b);
    if (!shared.length && crossPoint(P(e.a), P(e.b), P(f.a), P(f.b))) problems.push('unjoined crossing near ' + P(e.a).map(v => v.toFixed(0)));
    if (!shared.length) {
      // Side by side: the shorter road runs within the other's asphalt all along.
      const [s, l] = dist(P(e.a), P(e.b)) < dist(P(f.a), P(f.b)) ? [e, f] : [f, e];
      const lim = (s.w + l.w) / 2;
      const pts = [0.25, 0.5, 0.75].map(t => [P(s.a)[0] + (P(s.b)[0] - P(s.a)[0]) * t, P(s.a)[1] + (P(s.b)[1] - P(s.a)[1]) * t]);
      if (pts.every(p => project(p, P(l.a), P(l.b)).d < lim)) problems.push('roads overlap near ' + pts[1].map(v => v.toFixed(0)));
    }
  });
  nodes.forEach((p, n) => {
    if (n === e.a || n === e.b || !edges.some(f => f.a === n || f.b === n)) return;
    const r = project(p, P(e.a), P(e.b));
    if (r.d < e.w / 2 + ON_ROAD && r.t > 0.02 && r.t < 0.98) problems.push('road end not joined near ' + p.map(v => v.toFixed(0)));
  });
});
// Lanes that stop just short of a road (they should join it).
{
  const deg = degrees();
  nodes.forEach((p, n) => {
    if (deg[n] !== 1 || Math.min(p[0], p[1], city.size - p[0], city.size - p[1]) < 7.5 + 1.5 + WALL_GAP + 1) return;
    if (edges.some(e => e.a !== n && e.b !== n && project(p, P(e.a), P(e.b)).d < e.w / 2 + SNAP))
      problems.push('lane stops short of a road at ' + p.map(v => v.toFixed(0)));
  });
}
// Roads leaving one junction at a very sharp angle run into each other.
{
  const at = new Map(); edges.forEach(e => [e.a, e.b].forEach(n => (at.get(n) || at.set(n, []).get(n)).push(e)));
  for (const [n, es] of at) for (let i = 0; i < es.length; i++) for (let j = i + 1; j < es.length; j++) {
    const o1 = es[i].a === n ? es[i].b : es[i].a, o2 = es[j].a === n ? es[j].b : es[j].a;
    const d1 = [P(o1)[0] - P(n)[0], P(o1)[1] - P(n)[1]], d2 = [P(o2)[0] - P(n)[0], P(o2)[1] - P(n)[1]];
    const cos = (d1[0] * d2[0] + d1[1] * d2[1]) / (Math.hypot(...d1) * Math.hypot(...d2));
    if (cos > Math.cos(25 * Math.PI / 180)) problems.push('sharp fork at ' + P(n).map(v => v.toFixed(0)));
  }
}

// ---- 9b. Road names: an edge takes a name when it lies along that name's segments (its quarter
// points all within the road's width of them, running the same way).
const roadNames = (picks.roadNames || []).filter(r => r.name && r.segs.length).map(r => r.name);
const edgeName = edges.map(e => {
  if (!picks.roadNames) return -1;
  const a = P(e.a), b = P(e.b), len = dist(a, b) || 1, dir = [(b[0] - a[0]) / len, (b[1] - a[1]) / len];
  let best = -1, bestD = Infinity;
  picks.roadNames.forEach(r => {
    const i = roadNames.indexOf(r.name); if (i < 0) return;
    let worst = 0;
    for (const t of [0.25, 0.5, 0.75]) {
      const p = [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];
      let d = Infinity;
      r.segs.forEach(s => { const sa = [s[0], s[1]], sb = [s[2], s[3]], sl = dist(sa, sb) || 1;
        const cos = Math.abs(((sb[0] - sa[0]) * dir[0] + (sb[1] - sa[1]) * dir[1]) / sl);
        if (cos > 0.9) d = Math.min(d, project(p, sa, sb).d); });
      worst = Math.max(worst, d);
    }
    if (worst < e.w / 2 + 4 && worst < bestD) { bestD = worst; best = i; }
  });
  return best;
});
const areas = (picks.areas || []).filter(a => a.name && a.pts.length >= 3)
  .map(a => ({ name: a.name, pts: a.pts.flatMap(p => [+p[0].toFixed(1), +p[1].toFixed(1)]) }));

// ---- 10. Write it out with the unused nodes removed.
const used = [...new Set(edges.flatMap(e => [e.a, e.b]))].sort((a, b) => a - b);
const index = new Map(used.map((n, i) => [n, i]));
const out = {
  name: city.name, size: city.size, attribution: city.attribution,
  nodes: used.map(n => ({ x: +P(n)[0].toFixed(2), z: +P(n)[1].toFixed(2) })),
  edges: edges.map(e => ({ a: index.get(e.a), b: index.get(e.b), kind: KIND[e.w] || 'lane', width: e.w })),
};
if (marked) {
  out.markers = true;
  out.dividerGaps = marked.gaps.map(n => index.get(n));
  out.signals = marked.signals.map(n => index.get(n));
}
if (roadNames.length) { out.roadNames = roadNames; out.edgeName = edgeName; }
if (areas.length) out.areas = areas;
const planned = list => (list || []).filter(p => p.name && isFinite(p.x) && isFinite(p.z)).map(p => ({ name: p.name, x: +(+p.x).toFixed(2), z: +(+p.z).toFixed(2) }));
if (picks.restaurants) out.restaurants = planned(picks.restaurants);
if (picks.pumps) out.pumps = planned(picks.pumps);
fs.writeFileSync(outPath, JSON.stringify(out));

const deg = degrees();
const km = w => (edges.filter(e => !w || e.w === w).reduce((t, e) => t + dist(P(e.a), P(e.b)), 0) / 1000).toFixed(1);
console.log(`${out.nodes.length} nodes, ${out.edges.length} edges, ${km()} km (7 m ${km(7)}, 11 m ${km(11)}, 15 m ${km(15)})`);
console.log(`${used.filter(n => deg[n] >= 3).length} junctions, ${used.filter(n => deg[n] === 1).length} dead ends`);
console.log(`moved in from the wall ${inset}, joined onto roads ${joinedOnRoad}, retraced drawn roads dropped ${dropDrawn}, city roads under drawn ones ${overdrawn}, loose ends joined ${snapped}, ` +
  `crossings ${crossings}, short edges merged ${collapsed}, bends straightened ${straightened}, cut off ${cutOff}, stubs ${stubs}`);
if (marked) console.log(`markers: ${marked.gaps.length} divider gaps, ${marked.signals.length} signals` +
  (marked.dropped.length ? '\n  not placed: ' + marked.dropped.join('\n  not placed: ') : ''));
if (roadNames.length) console.log('road names: ' + roadNames.map((n, i) => `${n} ${(edges.filter((e, k) => edgeName[k] === i).reduce((t, e) => t + dist(P(e.a), P(e.b)), 0) / 1000).toFixed(2)} km`).join(', '));
if (out.restaurants || out.pumps) console.log(`planned places: ${(out.restaurants || []).length} restaurants, ${(out.pumps || []).length} fuel stations`);
if (areas.length) console.log(`areas: ${areas.length} (${areas.map(a => a.name).join(', ')})`);
console.log(problems.length ? "PROBLEMS (" + problems.length + "):\n  " + [...new Set(problems)].join("\n  ") : "checks: no problems");
