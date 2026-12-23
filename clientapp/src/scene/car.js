// Procedural car: body and cabin are smooth surfaces swept along the length (front = +x, metres), split by region into paint, glass, trim and lamps.
import { BoxGeometry, BufferAttribute, BufferGeometry, CylinderGeometry, ExtrudeGeometry, Group, LatheGeometry, Mesh, MeshPhysicalMaterial, MeshStandardMaterial, Path, Shape, Vector2 } from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';

// deck: height of the centre line, belt: shoulder line, roof: cabin line (first and last points sit on the deck)
const TYPES = {
  sedan: { L: 4.72, W: 1.84, r: 0.34, wheel: [-1.4, 1.42], deck: [[-2.36, 0.86], [-2.1, 1.0], [-1.3, 1.04], [0.8, 0.98], [1.5, 0.9], [2.1, 0.76], [2.36, 0.6]], belt: [[-2.36, 0.8], [-1.8, 0.93], [0, 0.89], [1.4, 0.8], [2.36, 0.58]], roof: [[-1.92, 1.0], [-0.95, 1.38], [-0.2, 1.46], [0.35, 1.41], [1.25, 0.95]], flat: [-0.98, 0.38], post: [-0.32, 0.5, -1.2] },
  suv: { L: 4.66, W: 1.92, r: 0.39, wheel: [-1.38, 1.4], deck: [[-2.33, 1.0], [-2.1, 1.12], [-1, 1.14], [0.9, 1.12], [1.7, 1.05], [2.15, 0.93], [2.33, 0.74]], belt: [[-2.33, 0.92], [-1.8, 1.05], [0, 1.02], [1.5, 0.96], [2.33, 0.72]], roof: [[-2.2, 1.1], [-1.72, 1.62], [-0.6, 1.72], [0.25, 1.67], [1.18, 1.1]], flat: [-1.76, 0.28], post: [-0.38, 0.46, -1.36] },
  hatch: { L: 4.05, W: 1.76, r: 0.32, wheel: [-1.22, 1.26], deck: [[-2.02, 0.84], [-1.85, 1.0], [-1, 1.02], [0.8, 1.0], [1.4, 0.9], [1.86, 0.76], [2.02, 0.6]], belt: [[-2.02, 0.78], [-1.6, 0.93], [0, 0.89], [1.2, 0.82], [2.02, 0.58]], roof: [[-1.92, 0.98], [-1.42, 1.4], [-0.4, 1.5], [0.25, 1.45], [1.08, 0.97]], flat: [-1.46, 0.28], post: [-0.36, 0.44, -1.14] },
  pickup: { L: 5.3, W: 1.9, r: 0.4, wheel: [-1.62, 1.62], deck: [[-2.65, 1.0], [-2.5, 1.02], [-0.8, 1.02], [0.9, 1.12], [1.9, 1.06], [2.45, 0.94], [2.65, 0.74]], belt: [[-2.65, 1.03], [-0.8, 1.05], [0, 1.03], [1.6, 0.98], [2.65, 0.74]], roof: [[-0.98, 1.0], [-0.72, 1.62], [-0.2, 1.74], [0.45, 1.69], [1.36, 1.1]], flat: [-0.74, 0.48], post: [0.0, 0.56, -0.62] },
};
const along = (pts, x) => { // smooth curve through control points (monotone cubic-ish)
  const n = pts.length - 1; if (x <= pts[0][0]) return pts[0][1]; if (x >= pts[n][0]) return pts[n][1];
  let i = 0; while (x > pts[i + 1][0]) i++; const [x0, y0] = pts[i]; const [x1, y1] = pts[i + 1]; const h = x1 - x0; const u = (x - x0) / h;
  const slope = (k) => (k <= 0 ? (pts[1][1] - pts[0][1]) / (pts[1][0] - pts[0][0]) : k >= n ? (pts[n][1] - pts[n - 1][1]) / (pts[n][0] - pts[n - 1][0]) : (pts[k + 1][1] - pts[k - 1][1]) / (pts[k + 1][0] - pts[k - 1][0]));
  return (1 + 2 * u) * (1 - u) ** 2 * y0 + u * (1 - u) ** 2 * h * slope(i) + u * u * (3 - 2 * u) * y1 + u * u * (u - 1) * h * slope(i + 1);
};

/** rows[i][j] = [x,y,z]; kind(cx,cy,cz,i,j) names the part of each cell. */
function skin(rows, kind, flip) {
  const w = rows[0].length; const pos = []; for (const r of rows) for (const p of r) pos.push(...p);
  const parts = {}; const mean = (i, j, k) => (rows[i][j][k] + rows[i + 1][j][k] + rows[i][j + 1][k] + rows[i + 1][j + 1][k]) / 4; const all = [];
  for (let i = 0; i < rows.length - 1; i++) for (let j = 0; j < w - 1; j++) {
    const a = i * w + j; const quad = !flip ? [a, a + w, a + 1, a + 1, a + w, a + w + 1] : [a, a + 1, a + w, a + 1, a + w + 1, a + w]; all.push(...quad); (parts[kind(mean(i, j, 0), mean(i, j, 1), mean(i, j, 2), i, j)] ||= []).push(...quad);
  }
  const whole = new BufferGeometry(); whole.setAttribute('position', new BufferAttribute(new Float32Array(pos), 3)); whole.setIndex(all); whole.computeVertexNormals();
  const out = {}; for (const [k, idx] of Object.entries(parts)) { const g = whole.clone(); g.setIndex(idx); const q = g.toNonIndexed(); out[k] = q; } return out;
}
const flat = (g) => { const q = g.index ? g.toNonIndexed() : g; q.deleteAttribute('uv'); return q; };
const mixPts = (p, n) => Array.from({ length: n + 1 }, (_, k) => { const u = (k / n) * (p.length - 1); const i = Math.min(p.length - 2, Math.floor(u)); const f = u - i; const at = (q) => p[Math.max(0, Math.min(p.length - 1, q))]; return [0, 1].map((c) => { const [a, b, d, e] = [at(i - 1)[c], at(i)[c], at(i + 1)[c], at(i + 2)[c]]; return 0.5 * (2 * b + (d - a) * f + (2 * a - 5 * b + 4 * d - e) * f * f + (3 * b - a - 3 * d + e) * f ** 3); }); });

const made = {};
/** Merged geometries of one body style: { paint, glass, trim, lampF, lampR, chrome, tyre, rim } plus wheel positions. fine: 1 full detail, 0.5 for crowds. */
export function carParts(type = 'sedan', fine = 1) {
  const id = `${type}${fine}`; if (made[id]) return made[id];
  const T = TYPES[type]; const H = T.L / 2; const NX = Math.round(112 * fine); const NV = Math.round(16 * fine); const box = {}; const add = (o) => { for (const [k, g] of Object.entries(o)) (box[k] ||= []).push(flat(g)); };
  const half = (x) => (T.W / 2) * (1 - 0.13 * Math.abs(x / H) ** 4 - 0.1 * Math.abs(x / H) ** 14);
  const sill = (x) => { let y = 0.24 + 0.1 * Math.max(0, Math.abs(x / H) - 0.86) / 0.14; for (const wx of T.wheel) { const d = Math.abs(x - wx); const R = T.r + 0.075; if (d < R) y = Math.max(y, T.r + Math.sqrt(R * R - d * d)); } return y; };
  const section = (x) => { // half outline, bottom edge to centre line
    const w = half(x); const b = sill(x); const s = along(T.belt, x); const t = along(T.deck, x); const h = s - b; const bed = type === 'pickup' && x < -1.02 && x > -2.5;
    if (bed) return mixPts([[w * 0.94, b], [w, b + h * 0.36], [w * 0.985, b + h * 0.8], [w * 0.95, s], [w * 0.88, s], [w * 0.86, 0.62], [w * 0.5, 0.6], [0, 0.6]], NV);
    return mixPts([[w * 0.93, b], [w * 1.0, b + h * 0.34], [w * 0.985, b + h * 0.74], [w * 0.94, b + h * 0.97], [w * 0.8, s + (t - s) * 0.5], [w * 0.45, t], [0, t + 0.012]], NV);
  };
  const full = (x, pts) => [...pts.map(([z, y]) => [x, y, z]), ...pts.slice(0, -1).reverse().map(([z, y]) => [x, y, -z])];
  const xs = Array.from({ length: NX + 1 }, (_, i) => { const u = (i / NX) * 2 - 1; return H * (u * 0.78 + 0.22 * Math.sin((u * Math.PI) / 2)); });
  const body = xs.map((x) => full(x, section(x)));
  const band = (j, a, b) => { const v = ((j < NV ? j : 2 * NV - 1 - j) + 0.5) / NV; return v > a && v < b; }; const zf = T.W / 2; // lamps follow the lines of the body
  add(skin(body, (x, y, z, i, j) => {
    if (x > H * 0.87 && band(j, 0.31, 0.5)) return 'lampF'; if (x < -H * 0.91 && band(j, 0.31, 0.5)) return 'lampR';
    if (y < 0.33 && Math.abs(x) < H * 0.97) return 'trim'; return 'paint';
  }));
  for (const s of [1, -1]) { // nose and tail
    const x = s * H; const pts = section(x); const K = Math.max(6, Math.round(14 * fine)); const rows = Array.from({ length: K * 2 + 1 }, (_, k) => pts.map(([z, y]) => { const q = 1 - k / K; return [x + s * 0.09 * (1 - Math.abs(q) ** 3) * Math.min(1, (y - 0.2) * 3), y, z * q]; }));
    const top = along(T.belt, x); add(skin(rows, (cx, y, z, i, j) => {
      const a = Math.abs(z); const v = (j + 0.5) / NV; if (s > 0) { if (v > 0.31 && v < 0.5 && a > zf * 0.42) return 'lampF'; if (y < top - 0.05 && y > 0.36 && a < zf * 0.58) return 'trim'; }
      else { if (v > 0.31 && v < 0.5) return a > zf * 0.3 ? 'lampR' : 'trim'; if (y < 0.42) return 'trim'; } return y < 0.34 ? 'trim' : 'paint';
    }, s < 0));
    add({ chrome: new RoundedBoxGeometry(0.02, 0.022, zf * 1.05, 1, 0.008).translate(x + s * 0.1, top - 0.06, 0), white: new BoxGeometry(0.012, 0.11, 0.46).translate(x + s * 0.112, s > 0 ? 0.42 : top - 0.26, 0) });
    if (s > 0) for (const y of [0.05, 0.1, 0.15]) add({ chrome: new BoxGeometry(0.012, 0.008, zf * 0.95).translate(x + 0.095, top - 0.06 - y, 0) });
  }
  // cabin
  const [xa, xb] = [T.roof[0][0], T.roof.at(-1)[0]]; const NC = Math.round(64 * fine); const NW = Math.round(14 * fine); const cab = [];
  for (let i = 0; i <= NC; i++) {
    const x = xa + ((xb - xa) * i) / NC; const r = along(T.roof, x); const b = Math.min(r, along(T.belt, x) - 0.02); const w = half(x) * 0.93; const h = r - b;
    cab.push(full(x, Array.from({ length: NW + 1 }, (_, k) => { const v = k / NW; const p = v < 0.62 ? [w * (1 - 0.2 * (v / 0.62) ** 1.5 * Math.min(1, h / 0.45)), b + h * 0.93 * (v / 0.62)] : [w * 0.8 * (1 - ((v - 0.62) / 0.38)) + 0, b + h * (0.93 + 0.07 * Math.sin((((v - 0.62) / 0.38) * Math.PI) / 2))]; if (v >= 0.62) p[0] = w * (1 - 0.2 * Math.min(1, h / 0.45)) * (1 - (v - 0.62) / 0.38); return p; })));
  }
  const [r0, r1] = T.flat; const [pb, , pc] = T.post;
  add(skin(cab, (x, y, z, i, j) => {
    const k = j < NW ? j : 2 * NW - 1 - j; const v = (k + 0.5) / NW; const slope = x > r1 || x < r0;
    if (v > 0.66) return slope ? 'glass' : 'paint'; if (v > 0.55) return 'paint'; if (Math.abs(x - pb) < 0.045 || Math.abs(x - pc) < 0.05) return 'trim'; if (x < xa + 0.16 || x > xb - 0.2) return 'paint'; return 'glass';
  }));
  // door cuts, handles, mirrors, underbody
  const onBody = (x, f, out = 0.004) => { const pts = section(x); const u = f * NV; const i = Math.min(NV - 1, Math.floor(u)); const q = u - i; return [x, pts[i][1] * (1 - q) + pts[i + 1][1] * q, pts[i][0] * (1 - q) + pts[i + 1][0] * q + out]; };
  for (const x of [T.post[1] + 0.42, pb, T.wheel[0] + T.r + 0.13]) for (const s of [1, -1]) { const rows = [-0.007, 0.007].map((d) => Array.from({ length: 12 }, (_, k) => { const p = onBody(x + d, 0.06 + (k / 11) * 0.5); return [p[0], p[1], p[2] * s]; })); add({ trim: skin(rows, () => 'a', s < 0).a }); }
  for (const x of [pb + 0.17, pb - 0.62]) for (const s of [1, -1]) { const p = onBody(x, 0.4, 0.014); add({ chrome: new RoundedBoxGeometry(0.2, 0.028, 0.03, 2, 0.012).translate(p[0], p[1], p[2] * s) }); }
  for (const s of [1, -1]) { const x = T.post[1] + 0.3; const y = along(T.belt, x) + 0.09; const z = (half(x) + 0.09) * s; add({ paint: new RoundedBoxGeometry(0.17, 0.13, 0.2, 3, 0.05).translate(x, y, z), trim: new BoxGeometry(0.05, 0.035, 0.16).translate(x, y - 0.05, z - 0.1 * s) }); }
  add({ trim: new BoxGeometry(T.L * 0.93, 0.32, T.W * 0.76).translate(0, 0.38, 0) });
  // wheels: tyre, ten thin spokes, brake disc
  const R = T.r; const tyre = new LatheGeometry([[R * 0.68, -0.11], [R * 0.9, -0.115], [R * 0.99, -0.085], [R, -0.04], [R, 0.04], [R * 0.99, 0.085], [R * 0.9, 0.115], [R * 0.68, 0.11]].map((p) => new Vector2(...p)), Math.round(40 * fine)).rotateX(Math.PI / 2);
  const rimS = new Shape(); rimS.absarc(0, 0, R * 0.71, 0, 7, false); for (let i = 0; i < 5; i++) { const a = (i / 5) * Math.PI * 2; const h = new Path(); h.absarc(0, 0, R * 0.61, a + 0.2, a + 1.06, false); h.absarc(0, 0, R * 0.24, a + 0.86, a + 0.4, true); h.closePath(); rimS.holes.push(h); }
  const rim = mergeGeometries([flat(new ExtrudeGeometry(rimS, { depth: 0.03, bevelEnabled: true, bevelSize: 0.008, bevelThickness: 0.012, bevelSegments: 1, curveSegments: Math.round(12 * fine) }).translate(0, 0, 0.07)), flat(new CylinderGeometry(R * 0.5, R * 0.5, 0.03, 24).rotateX(Math.PI / 2).translate(0, 0, 0.02))]);
  const out = { wheels: T.wheel.flatMap((x) => [1, -1].map((s) => [x, R, (T.W / 2 - 0.15) * s, s])), tyre, rim, length: T.L, height: Math.max(...T.roof.map((p) => p[1])) };
  for (const [k, list] of Object.entries(box)) out[k] = mergeGeometries(list); return (made[id] = out);
}

let mats;
export const carMats = () => (mats ||= {
  glass: new MeshPhysicalMaterial({ color: '#10171c', roughness: 0.06, metalness: 0.2, clearcoat: 1, clearcoatRoughness: 0.03, envMapIntensity: 1.5 }), trim: new MeshStandardMaterial({ color: '#15171a', roughness: 0.62, metalness: 0.2 }),
  chrome: new MeshStandardMaterial({ color: '#dfe3e6', roughness: 0.18, metalness: 1, envMapIntensity: 1.4 }), white: new MeshStandardMaterial({ color: '#f1f1ec', roughness: 0.5 }), tyre: new MeshStandardMaterial({ color: '#141416', roughness: 0.88 }),
  rim: new MeshStandardMaterial({ color: '#b9bfc5', roughness: 0.26, metalness: 0.95, envMapIntensity: 1.4 }), lampF: new MeshStandardMaterial({ color: '#f4f8ff', roughness: 0.12, metalness: 0.3, emissive: '#dfeaff', emissiveIntensity: 0.55 }), lampR: new MeshStandardMaterial({ color: '#8e0d12', roughness: 0.2, emissive: '#ff1a1a', emissiveIntensity: 0.5 }),
});
export const paintOf = (color) => new MeshPhysicalMaterial({ color, metalness: 0.45, roughness: 0.34, clearcoat: 1, clearcoatRoughness: 0.04, envMapIntensity: 1.25 });
/** One ready car. group.userData.wheels turn with rotation.z. */
export function car(type, color, fine = 1) {
  const p = carParts(type, fine); const m = carMats(); const g = new Group(); const put = (geo, mat, to = g) => { const x = new Mesh(geo, mat); x.castShadow = x.receiveShadow = true; to.add(x); return x; }; g.userData.paint = paintOf(color);
  for (const k of ['paint', 'glass', 'trim', 'chrome', 'white', 'lampF', 'lampR']) if (p[k]) put(p[k], k === 'paint' ? g.userData.paint : m[k]);
  g.userData.wheels = p.wheels.map(([x, y, z, s]) => { const hub = new Group(); hub.position.set(x, y, z); hub.scale.z = s; put(p.tyre, m.tyre, hub); put(p.rim, m.rim, hub); g.add(hub); return hub; }); return g;
}
/** Shared caches must go when the stage is thrown away, or a second visit draws with freed textures. */
export const forgetCars = () => { mats = undefined; for (const k of Object.keys(made)) delete made[k]; };
