// One big umbrella on a wet square, just after the rain. Under it stand the four things people insure; each plinth rises with the number of contracts in force of that kind.
// data: { kinds: [TNDS, vật chất, tai nạn người ngồi, hàng hóa] }
import {
  AdditiveBlending, BufferAttribute, BufferGeometry, CapsuleGeometry, CylinderGeometry, DoubleSide, Group, InstancedMesh, LatheGeometry, Mesh, MeshBasicMaterial, MeshPhysicalMaterial, MeshStandardMaterial, Object3D, PlaneGeometry,
  RingGeometry, SphereGeometry, TorusGeometry, TubeGeometry, CatmullRomCurve3, Vector2, Vector3, BoxGeometry, Color, Shape, ExtrudeGeometry,
} from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';
import { box, clamp, noise, normalsOf, paint, pixels, rnd } from './stage.js';
import { car, forgetCars } from './car.js';

const R = 6.5; const TOP = 7.5; const N = 8; const TURN = Math.PI * 2;
/** Point on the cloth: a is the angle, r 0..1 from the tip to the rim. The cloth hangs a little between the ribs. */
function cloth(a, r) {
  const u = (((a / TURN) * N) % 1 + 1) % 1; const sag = Math.sin(u * Math.PI); const q = r * (1 - 0.075 * sag * r * r);
  return new Vector3(Math.cos(a) * R * q * (1 - 0.1 * (1 - r) * r), TOP - 2.35 * (0.25 * r + 0.75 * r ** 2.5) - 0.16 * sag * r + 0.1 * sag * r ** 6, Math.sin(a) * R * q * (1 - 0.1 * (1 - r) * r));
}
const merge = (list) => mergeGeometries(list.map((g) => { const q = g.index ? g.toNonIndexed() : g; for (const k of Object.keys(q.attributes)) if (!['position', 'normal', 'uv'].includes(k)) q.deleteAttribute(k); return q; }));

export function build({ scene, gl, key, lamp, redraw }) {
  forgetCars(); gl.toneMappingExposure = 0.92;
  key.color.set('#ffe2b4'); key.intensity = 2.5; key.position.set(-12, 9, 9); scene.environmentIntensity = 0.42; Object.assign(key.shadow.camera, { left: -11, right: 11, top: 11, bottom: -9 });
  const S = 512; const grain = noise(S, 8, 5); const fine = noise(S, 64, 2); const o = new Object3D();
  const put = (geo, mat, parent = scene) => { const m = new Mesh(geo, mat); m.castShadow = m.receiveShadow = true; parent.add(m); return m; };

  /* wet paving: round stones, darker and mirror-like where water stands */
  const paving = noise(S, 5, 4); const joint = (x, y) => { const row = (y / 32) | 0; const u = (x + (row % 2) * 32) % 64; return u < 3 || y % 32 < 3; };
  const map = pixels(S, (i, x, y) => { const wet = clamp((paving[i] - 0.44) * 6, 0, 1); const k = (joint(x, y) ? 86 : 150 + ((((x / 64) | 0) * 7 + ((y / 32) | 0) * 5) % 4) * 9) * (0.74 + grain[i] * 0.5) * (1 - wet * 0.36); return [k * 0.9, k * 0.99, k]; }, { repeat: [5, 5] });
  const rough = pixels(S, (i) => { const wet = clamp((paving[i] - 0.44) * 6, 0, 1); const k = 205 - wet * 185; return [k, k, k]; }, { color: false, repeat: [5, 5] });
  const bump = normalsOf(Float32Array.from({ length: S * S }, (_, i) => { const wet = clamp((paving[i] - 0.44) * 6, 0, 1); return ((joint(i % S, (i / S) | 0) ? 0 : 0.6) + grain[i] * 0.5) * (1 - wet); }), S, 1.8, { repeat: [5, 5] });
  const fade = paint(256, 256, (g) => { g.fillStyle = '#000'; g.fillRect(0, 0, 256, 256); const c = g.createRadialGradient(128, 128, 40, 128, 128, 126); c.addColorStop(0, '#fff'); c.addColorStop(0.55, '#fff'); c.addColorStop(1, '#000'); g.fillStyle = c; g.fillRect(0, 0, 256, 256); }, { color: false });
  const ground = new Mesh(new PlaneGeometry(34, 34).rotateX(-Math.PI / 2).translate(0, -0.01, 0), new MeshPhysicalMaterial({ map, roughnessMap: rough, normalMap: bump, alphaMap: fade, transparent: true, clearcoat: 0.55, clearcoatRoughness: 0.12, envMapIntensity: 1.3 })); ground.receiveShadow = true; scene.add(ground);

  /* cloth: eight gores with weave, seams and hem */
  const weave = paint(512, 512, (g, w, h) => { g.fillStyle = '#fff'; g.fillRect(0, 0, w, h); for (let y = 0; y < h; y += 3) { g.fillStyle = `rgba(0,40,44,${0.05 + rnd() * 0.08})`; g.fillRect(0, y, w, 1); } for (let x = 0; x < w; x += 3) { g.fillStyle = `rgba(0,40,44,${0.05 + rnd() * 0.07})`; g.fillRect(x, 0, 1, h); } for (let i = 0; i < 26; i++) { const x = rnd() * w; const c = g.createLinearGradient(x, 0, x + 26, 0); c.addColorStop(0, 'rgba(0,30,34,0)'); c.addColorStop(0.5, 'rgba(0,30,34,.13)'); c.addColorStop(1, 'rgba(0,30,34,0)'); g.fillStyle = c; g.fillRect(x, 0, 26, h); } g.fillStyle = 'rgba(0,30,34,.4)'; g.fillRect(0, h * 0.045, w, 3); g.fillStyle = 'rgba(0,30,34,.28)'; g.fillRect(0, 0, 5, h); g.fillRect(w - 5, 0, 5, h); });
  const tones = ['#005f64', '#e3d3b0']; const gores = Array.from({ length: N }, (_, k) => {
    const U = 14; const V = 26; const pos = []; const uv = []; const idx = [];
    for (let j = 0; j <= V; j++) for (let i = 0; i <= U; i++) { const r = 0.02 + 0.98 * (j / V); const p = cloth(((k + i / U * 0.9999) / N) * TURN, r); pos.push(p.x, p.y, p.z); uv.push(i / U, 1 - r); }
    for (let j = 0; j < V; j++) for (let i = 0; i < U; i++) { const a = j * (U + 1) + i; idx.push(a, a + 1, a + U + 1, a + 1, a + U + 2, a + U + 1); }
    const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(pos), 3)); g.setAttribute('uv', new BufferAttribute(new Float32Array(uv), 2)); g.setIndex(idx); g.computeVertexNormals();
    const m = put(g, new MeshPhysicalMaterial({ map: weave, color: tones[k % 2], roughness: 0.5, sheen: 0.2, sheenColor: new Color('#bff5f2'), side: DoubleSide, emissive: tones[k % 2], emissiveMap: weave, emissiveIntensity: 0.12, clearcoat: 0.25, clearcoatRoughness: 0.3 })); return m;
  });
  const hem = []; for (let k = 0; k < N; k++) { const pts = Array.from({ length: 13 }, (_, i) => cloth(((k + (i / 12) * 0.9999) / N) * TURN, 1)); hem.push(new TubeGeometry(new CatmullRomCurve3(pts), 16, 0.028, 6)); } put(merge(hem), new MeshStandardMaterial({ color: '#f6f0e0', roughness: 0.6 }));

  /* frame: ribs, stretchers, runner, shaft, tip */
  const steel = new MeshStandardMaterial({ color: '#c9d2d4', metalness: 0.95, roughness: 0.25, envMapIntensity: 1.4 }); const wood = paint(128, 512, (g, w, h) => { g.fillStyle = '#7a4a2a'; g.fillRect(0, 0, w, h); for (let i = 0; i < 240; i++) { g.fillStyle = `rgba(${30 + rnd() * 110},${16 + rnd() * 56},12,.22)`; g.fillRect(rnd() * w, 0, 1 + rnd() * 3, h); } });
  const timber = new MeshPhysicalMaterial({ map: wood, roughness: 0.4, clearcoat: 0.7, clearcoatRoughness: 0.2 }); const frame = [];
  for (let k = 0; k < N; k++) {
    const a = (k / N) * TURN; const rib = Array.from({ length: 12 }, (_, i) => { const p = cloth(a, 0.03 + (i / 11) * 0.985); p.y -= 0.045; return p; }); frame.push(new TubeGeometry(new CatmullRomCurve3(rib), 28, 0.035, 7));
    const mid = cloth(a, 0.56); mid.y -= 0.06; frame.push(new TubeGeometry(new CatmullRomCurve3([new Vector3(Math.cos(a) * 0.2, 4.9, Math.sin(a) * 0.2), mid.clone().lerp(new Vector3(0, 4.9, 0), 0.5), mid]), 10, 0.026, 6)); const tip = cloth(a, 1); frame.push(new SphereGeometry(0.07, 12, 8).translate(tip.x, tip.y - 0.03, tip.z));
  }
  frame.push(new CylinderGeometry(0.24, 0.2, 0.42, 24).translate(0, 4.86, 0), new CylinderGeometry(0.2, 0.26, 0.3, 24).translate(0, TOP - 0.12, 0), new CylinderGeometry(0.03, 0.09, 0.75, 16).translate(0, TOP + 0.3, 0), new SphereGeometry(0.1, 16, 12).translate(0, TOP + 0.7, 0)); put(merge(frame), steel);
  put(new CylinderGeometry(0.115, 0.115, TOP, 24).translate(0, TOP / 2, 0), timber);
  put(new LatheGeometry([[0, 0], [1.05, 0], [1.05, 0.16], [0.86, 0.26], [0.5, 0.36], [0.34, 0.62], [0.2, 0.8], [0, 0.8]].map((p) => new Vector2(...p)), 48), new MeshStandardMaterial({ color: '#53686b', roughness: 0.7, normalMap: normalsOf(fine, S, 1.4, { repeat: [4, 2] }) }));

  /* four plinths with what the contracts protect */
  const stone = new MeshStandardMaterial({ color: '#a9b8b4', roughness: 0.55, map: pixels(256, (i) => { const k = 214 + grain[i * 2] * 60 - fine[i] * 22; return [k, k, k - 4]; }), normalMap: normalsOf(fine, S, 0.8, { repeat: [3, 1] }) });
  const seat = [[-3.05, 1.95, 1.95], [3.0, 1.95, 1.95], [-0.05, 3.35, 1.05], [0.1, -2.6, 1.6]];
  const reach = new MeshBasicMaterial({ transparent: true, opacity: 0, depthWrite: false });
  const kinds = seat.map(([x, z, r], i) => {
    const g = new Group(); g.position.set(x, 0, z); g.userData.i = i; scene.add(g); const lift = new Group(); g.add(lift);
    const post = put(new CylinderGeometry(r * 1.12, r * 1.18, 1, 64).translate(0, 0.5, 0), stone, g); put(new CylinderGeometry(r * 1.16, r * 1.12, 0.09, 64).translate(0, -0.045, 0), stone, lift);
    const band = new Mesh(new TorusGeometry(r * 1.15, 0.026, 10, 80).rotateX(Math.PI / 2).translate(0, -0.1, 0), new MeshBasicMaterial({ color: '#ffd089' })); lift.add(band); const halo = lamp(0, 0.35, r * 0.9, r * 2.4, '#ff9c3f', lift); halo.material.opacity = 0;
    const hit = new Mesh(new CylinderGeometry(r * 1.32, r * 1.32, [2.3, 2.5, 1.7, 3.6][i], 16).translate(0, [2.3, 2.5, 1.7, 3.6][i] / 2, 0), reach); g.add(hit); return { g, hit, lift, post, band, halo, want: 0.14, now: 0.02, up: 0 };
  });
  const small = (type, color, turn, k) => { const c = car(type, color); c.scale.setScalar(k); c.rotation.y = turn; return c; };
  const first = small('sedan', '#0b7d80', -0.5, 0.78); kinds[0].lift.add(first); const second = small('suv', '#e9e4d6', Math.PI + 0.55, 0.78); kinds[1].lift.add(second);
  // a family of three: coat, legs, head, hair
  const skinTone = new MeshStandardMaterial({ color: '#d9a47c', roughness: 0.7 }); const hair = new MeshStandardMaterial({ color: '#2a1d18', roughness: 0.8 }); const cotton = (c) => new MeshStandardMaterial({ color: c, roughness: 0.85, normalMap: normalsOf(fine, S, 0.8, { repeat: [2, 2] }) });
  const person = (x, z, h, coat, legs, skirt) => {
    const p = new Group(); p.position.set(x, 0, z); p.scale.setScalar(h); kinds[2].lift.add(p); const c = cotton(coat); const l = cotton(legs);
    put(merge([[-0.075, 0], [0.075, 0]].map(([q]) => new CapsuleGeometry(0.062, 0.36, 6, 14).translate(q, 0.25, 0))), l, p); put(merge([new RoundedBoxGeometry(0.11, 0.06, 0.2, 2, 0.025).translate(-0.075, 0.03, 0.03), new RoundedBoxGeometry(0.11, 0.06, 0.2, 2, 0.025).translate(0.075, 0.03, 0.03)]), hair, p);
    put(new LatheGeometry((skirt ? [[0, 0.36], [0.2, 0.37], [0.13, 0.62], [0.15, 0.78], [0.12, 0.88], [0.05, 0.92], [0, 0.92]] : [[0, 0.42], [0.145, 0.43], [0.14, 0.6], [0.17, 0.8], [0.13, 0.89], [0.05, 0.93], [0, 0.93]]).map((q) => new Vector2(...q)), 28).scale(1, 1, 0.72), c, p);
    const arms = [-1, 1].map((s) => { const a = new Group(); a.position.set(s * 0.165, 0.84, 0); a.rotation.z = s * 0.16; put(new CapsuleGeometry(0.04, 0.3, 5, 12).translate(0, -0.17, 0), c, a); put(new SphereGeometry(0.042, 12, 10).translate(0, -0.37, 0), skinTone, a); p.add(a); return a; });
    put(merge([new CylinderGeometry(0.04, 0.045, 0.1, 14).translate(0, 0.95, 0), new SphereGeometry(0.095, 24, 18).scale(0.9, 1.1, 0.95).translate(0, 1.07, 0)]), skinTone, p); put(new SphereGeometry(0.104, 24, 14, 0, TURN, 0, 1.75).scale(0.95, 1.08, 1).rotateX(-0.42).translate(0, 1.083, -0.012), hair, p); if (skirt) put(new CapsuleGeometry(0.05, 0.12, 5, 12).translate(0, 1.0, -0.085), hair, p); return { p, arms };
  };
  const family = [person(-0.42, 0, 1.18, '#1f5f78', '#2a3138'), person(0.42, 0.04, 1.1, '#c05a3c', '#3a2f3a', true), person(0, 0.26, 0.72, '#e8b23a', '#31566a')];
  // cargo: a lashed pallet of crates and a small container
  const steelBox = paint(512, 256, (g, w, h) => { g.fillStyle = '#c9742e'; g.fillRect(0, 0, w, h); for (let x = 0; x < w; x += 22) { const c = g.createLinearGradient(x, 0, x + 22, 0); c.addColorStop(0, 'rgba(50,20,0,.42)'); c.addColorStop(0.45, 'rgba(255,220,180,.24)'); c.addColorStop(1, 'rgba(50,20,0,.3)'); g.fillStyle = c; g.fillRect(x, 12, 22, h - 24); } for (let i = 0; i < 90; i++) { g.fillStyle = `rgba(70,34,14,${rnd() * 0.3})`; g.fillRect(rnd() * w, rnd() * h, 2 + rnd() * 5, rnd() * 50); } });
  put(new RoundedBoxGeometry(2.5, 1.15, 1.15, 2, 0.04).translate(-0.1, 0.62, 0), new MeshStandardMaterial({ map: steelBox, roughness: 0.5, metalness: 0.35 }), kinds[3].lift); const crates = []; for (const [x, y, z, k] of [[-0.6, 1.5, 0, 0.62], [0.15, 1.47, 0.1, 0.55], [0.7, 1.42, -0.1, 0.46]]) crates.push(new RoundedBoxGeometry(k, k, k, 2, 0.02).translate(x, y, z)); put(merge(crates), new MeshStandardMaterial({ map: wood, color: '#e0b98c', roughness: 0.8 }), kinds[3].lift);

  /* the street behind, half lost in the haze */
  const facade = (hue) => paint(256, 256, (g, w, h) => { g.fillStyle = hue; g.fillRect(0, 0, w, h); for (let i = 0; i < 400; i++) { g.fillStyle = `rgba(255,255,255,${rnd() * 0.06})`; g.fillRect(rnd() * w, rnd() * h, 14, 2); } for (let y = 26; y < 220; y += 64) for (let x = 24; x < 230; x += 58) { const on = rnd() > 0.45; g.fillStyle = '#f7f4ea'; g.fillRect(x - 4, y - 4, 38, 48); g.fillStyle = on ? '#ffd58c' : '#5d8088'; g.fillRect(x, y, 30, 40); g.fillStyle = 'rgba(255,255,255,.7)'; g.fillRect(x + 14, y, 2, 40); g.fillRect(x, y + 18, 30, 2); } });
  const roof = new MeshStandardMaterial({ color: '#8aa3a4', roughness: 0.8 }); [[-9.4, 2.5, 3.5, '#a9c4c4'], [-6.7, 2.7, 4.4, '#c9d3c8'], [-3.9, 2.6, 3.3, '#d9c9b2'], [-1.2, 2.6, 4.8, '#b3cbd0'], [1.5, 2.6, 3.7, '#cfd6d0'], [4.3, 2.8, 4.6, '#d8c4ae'], [7.0, 2.4, 3.4, '#aec8c6'], [9.6, 2.6, 4.2, '#c5d2cf']].forEach(([x, w, h, hue], i) => {
    const z = -8.6 - (i % 2) * 0.5; put(new BoxGeometry(w, h, 2).translate(x, h / 2, z), new MeshStandardMaterial({ map: facade(hue), roughness: 0.85 })); const s = new Shape(); s.moveTo(-w / 2 - 0.16, 0); s.lineTo(0, 1.15); s.lineTo(w / 2 + 0.16, 0); s.closePath(); put(new ExtrudeGeometry(s, { depth: 2.3, bevelEnabled: false }).translate(x, h, z - 1.15), roof);
  });
  const mist = paint(16, 256, (g, w, h) => { const c = g.createLinearGradient(0, 0, 0, h); c.addColorStop(0, 'rgba(222,238,238,0)'); c.addColorStop(0.45, 'rgba(206,226,224,.3)'); c.addColorStop(1, 'rgba(214,228,222,.5)'); g.fillStyle = c; g.fillRect(0, 0, w, h); });
  const haze = new Mesh(new PlaneGeometry(36, 7).translate(0, 3.3, -6.7), new MeshBasicMaterial({ map: mist, transparent: true, depthWrite: false, toneMapped: false })); scene.add(haze);

  /* water: rain in the air, beads sliding down the cloth and dripping off the rim, rings on the ground */
  const RAIN = 260; const streak = new InstancedMesh(new BoxGeometry(0.012, 0.42, 0.012), new MeshBasicMaterial({ color: '#5fa3a8', transparent: true, opacity: 0.5 }), RAIN); streak.frustumCulled = false; scene.add(streak);
  const rain = Array.from({ length: RAIN }, () => ({ x: (rnd() - 0.5) * 22, y: rnd() * 11, z: (rnd() - 0.65) * 15, v: 0.16 + rnd() * 0.08 }));
  const BEADS = 230; const glassy = new MeshPhysicalMaterial({ color: '#eafcff', roughness: 0.04, metalness: 0.1, clearcoat: 1, envMapIntensity: 2.4 }); const beads = new InstancedMesh(new SphereGeometry(0.062, 10, 8), glassy, BEADS); beads.frustumCulled = false; scene.add(beads);
  const bead = Array.from({ length: BEADS }, () => ({ a: rnd() * TURN, r: rnd(), v: 0.0016 + rnd() * 0.0034, drop: 0, size: 0.3 + rnd() * 0.6 })); const RINGS = 46; const ripple = new InstancedMesh(new RingGeometry(0.86, 1, 36).rotateX(-Math.PI / 2), new MeshBasicMaterial({ color: '#ffffff', transparent: true, opacity: 0.4, depthWrite: false, blending: AdditiveBlending }), RINGS); ripple.frustumCulled = false; scene.add(ripple);
  const ring = Array.from({ length: RINGS }, () => ({ x: 0, z: 0, age: 1 + rnd() * 2, top: 0.3 })); let nextRing = 0; const splash = (x, z, top) => { const q = ring[nextRing++ % RINGS]; q.x = x; q.z = z; q.age = 0; q.top = top; };
  const base = new Color('#ffb45e'); const lit = new Color('#fff0c4');

  return {
    eye: [0.4, 4.5, 18.6], look: [0, 3.45, 0], fov: 32, aspect: 1.18, sway: 0.9, hot: kinds.map((k) => k.g),
    setData(d) { const list = d?.kinds || []; const max = Math.max(1, ...list); kinds.forEach((k, i) => { k.want = 0.12 + ((list[i] || 0) / max) * 0.92; k.full = (list[i] || 0) / max; }); },
    update(t, dt, { open, mouse, ground: spot, live }) {
      const e = (r) => 1 - Math.pow(1 - r, dt); const wind = Math.sin(t * 0.7) * 0.5 + mouse.x * 0.9;
      kinds.forEach((k, i) => {
        k.now += (k.want - k.now) * e(t > 0.3 + i * 0.2 ? 0.06 : 0); k.up += ((open === i ? 1 : 0) - k.up) * e(0.13); k.hit.scale.setScalar(1 + k.up * 0.22); k.post.scale.y = k.now + k.up * 0.26; k.lift.position.y = k.now + 0.09 + k.up * 0.26; k.halo.material.opacity = 0.05 + (k.full || 0) * 0.08 + k.up * 0.3; k.band.material.color.copy(base).lerp(lit, k.up);
      });
      first.rotation.y = -0.5 + kinds[0].up * 0.45; second.rotation.y = Math.PI + 0.55 - kinds[1].up * 0.45; family.forEach((f, i) => { f.p.rotation.y = Math.sin(t * 0.6 + i * 2) * 0.12; f.arms[1].rotation.z = 0.16 + (i === 2 ? 0.5 + kinds[2].up * 1.7 + Math.sin(t * 5) * 0.22 * kinds[2].up : Math.sin(t * 0.9 + i) * 0.05); });
      gores.forEach((g, k) => { const near = [2, 1].includes(k) ? kinds[0].up : [0, 7].includes(k) ? kinds[1].up : 0; g.material.emissiveIntensity = 0.12 + Math.sin(t * 0.8 + k) * 0.035 + near * 0.12; g.rotation.y = 0; });
      rain.forEach((p, i) => {
        p.y -= p.v * dt; p.x += wind * 0.012 * dt; const d = Math.hypot(p.x, p.z); if (d < R && p.y < TOP - 2.35 * (d / R) ** 2.2) { p.y = -1; if (i % 3 === 0) { const q = bead[i % BEADS]; if (!q.drop) { q.a = Math.atan2(p.z, p.x); q.r = clamp(d / R, 0.05, 0.9); } } }
        if (p.y < 0) { if (d > R && i % 4 === 0) splash(p.x, p.z, 0.22 + rnd() * 0.2); p.x = (rnd() - 0.5) * 22; p.z = (rnd() - 0.65) * 15; p.y = 9 + rnd() * 3; } o.position.set(p.x, p.y, p.z); o.rotation.set(0, 0, wind * 0.075); o.scale.setScalar(1); o.updateMatrix(); streak.setMatrixAt(i, o.matrix);
      });
      bead.forEach((p, i) => {
        if (p.drop) { p.drop += 0.013 * dt; p.y -= p.drop * dt; if (p.y < 0) { splash(p.x, p.z, 0.45); p.drop = 0; p.r = 0.06 + rnd() * 0.5; p.a = rnd() * TURN; } } else { p.r += p.v * (0.3 + p.r) * (1 + 0.8 * Math.sin(t * 2 + i)) * dt; const seam = (Math.round((p.a / TURN) * N - 0.5) + 0.5) / N * TURN; p.a += (seam - p.a) * 0.0035 * dt; const q = cloth(p.a, Math.min(1, p.r)); p.x = q.x; p.y = q.y + 0.035; p.z = q.z; if (p.r >= 1) p.drop = 0.001; }
        o.position.set(p.x, p.y, p.z); o.rotation.set(0, 0, 0); o.scale.set(p.size, p.size * (p.drop ? 1.7 : 0.7), p.size); o.updateMatrix(); beads.setMatrixAt(i, o.matrix);
      });
      if (live && Math.hypot(spot.x, spot.z) > 2 && (t * 60 | 0) % 14 === 0) splash(spot.x, clamp(spot.z, -6, 9), 0.75);
      ring.forEach((p, i) => { p.age += 0.018 * dt; const k = p.age < 1 ? p.age : 0; o.position.set(p.x, 0.02, p.z); o.rotation.set(0, 0, 0); o.scale.setScalar(k ? 0.03 + k * p.top : 0.0001); o.updateMatrix(); ripple.setMatrixAt(i, o.matrix); });
      streak.instanceMatrix.needsUpdate = beads.instanceMatrix.needsUpdate = ripple.instanceMatrix.needsUpdate = true; haze.material.opacity = 0.9 + Math.sin(t * 0.3) * 0.1; if (t < 5 || kinds.some((k) => k.up > 0.02 && k.up < 0.98) || (t * 8 | 0) % 2) redraw();
    },
  };
}
