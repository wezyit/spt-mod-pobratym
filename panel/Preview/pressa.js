// The reloading station. The bench, the press and everything on it are the model "Ammo Reloading Workbench" by HippoStance
// (CC BY 4.0, see licenze/): the press is moved by its own bones. The turning plate on the ram is ours: five stations work at once,
// so every pull of the lever after the first four gives a finished round.
//
//   await pobratymPressa.start(canvas, owner) owner.invokeMethodAsync('Made', made, total) after each round, 'Idle' when a run ends
//   pobratymPressa.load(canvas, total)        a new batch of so many rounds
//   pobratymPressa.pull(canvas)               one pull of the lever, by hand
//   pobratymPressa.auto(canvas, perSecond)    keeps pulling; 0 stops
//   pobratymPressa.pose(canvas, pulled)       the lever held at a point of the pull, for a still picture
import * as T from './three.js';
import { readGlb, studio } from './glb.js';

const presses = new WeakMap();
const MODEL = '/modelli/banco-ricarica.glb';
const STATIONS = 5, STEP = Math.PI * 2 / STATIONS;
// In metres, as the model: how far from the plate's middle the cases stand, how high the ram comes up, how tall a case is
const RADIUS = 0.0165, RISE = 0.04, CASE = 0.047, SEATED = 0.037, LOOSE = 0.045;

// The panel's three.js is a small build without the ready-made round shapes: these make them by turning a profile around the axis.
function lathe(profile, sides) {
    const points = [], index = [], ring = sides + 1;
    for (const [radius, y] of profile) {
        for (let i = 0; i <= sides; i++) {
            const angle = i / sides * Math.PI * 2;
            points.push(Math.sin(angle) * radius, y, Math.cos(angle) * radius);
        }
    }
    for (let row = 0; row < profile.length - 1; row++) {
        for (let i = 0; i < sides; i++) {
            const a = row * ring + i, b = a + ring;
            index.push(a, b, a + 1, b, b + 1, a + 1);
        }
    }
    const shape = new T.BufferGeometry();
    shape.setAttribute('position', new T.BufferAttribute(new Float32Array(points), 3));
    shape.setIndex(index);
    shape.computeVertexNormals();
    return shape;
}

/** A cylinder standing on the Y axis, as wide as asked at the top and at the bottom. Edges stay sharp. */
const cyl = (top, bottom, height, sides = 24) => lathe([[0, height], [top, height], [bottom, 0], [0, 0]], sides);

/** A copy of one of the model's small parts, upright with the middle of its foot at the copy's origin. */
function copyOf(model, name) {
    const source = model.named(name), box = new T.Box3().setFromObject(source), mesh = source.isMesh ? source : source.children.find(child => child.isMesh);
    const copy = new T.Mesh(mesh.geometry, mesh.material), foot = new T.Matrix4().makeTranslation(-(box.min.x + box.max.x) / 2, -box.min.y, -(box.min.z + box.max.z) / 2);
    foot.multiply(mesh.matrixWorld).decompose(copy.position, copy.quaternion, copy.scale);
    return () => new T.Group().add(copy.clone());
}

function makeRound(state) {
    const round = new T.Group(), brass = state.makeCase(), bullet = state.makeBullet();
    bullet.visible = false;
    bullet.position.y = LOOSE;
    round.add(brass, bullet);
    round.userData = { bullet, stage: 0 };
    return round;
}

function seat(round, depth) {
    round.userData.bullet.position.y = LOOSE - (LOOSE - SEATED) * depth;
}

/** Puts a part where it should be in the room, whatever it hangs from. */
function place(node, x, y, z) {
    node.parent.updateWorldMatrix(true, false);
    node.position.copy(node.parent.worldToLocal(new T.Vector3(x, y, z)));
}

function build(state, model) {
    const scene = state.scene;
    scene.add(model.scene);
    scene.updateMatrixWorld(true);
    const bones = Object.fromEntries(['Lever_03', 'ShellHolder_02', 'PullArm_05', 'ArmTarget_04', 'PrimerHolder_06'].map(name => [name.split('_')[0], model.named(name)]));
    // The round that the author left standing in the press: ours take its place
    const shown = model.named('CartridgeComplete.001');
    const top = new T.Box3().setFromObject(shown).min, die = new T.Vector3(top.x + 0.00485, top.y, top.z + 0.0048);
    shown.visible = false;
    state.makeCase = copyOf(model, 'EmptyCase.006');
    state.makeBullet = copyOf(model, 'Bullet');
    state.makeWhole = copyOf(model, 'CartridgeComplete.001');

    // The bin for the finished rounds comes out from under the shelf, behind the press
    const bin = model.named('StorageContainer_Open.003'), was = bin.getWorldPosition(new T.Vector3());
    place(bin, was.x, was.y, was.z + 0.2);
    scene.updateMatrixWorld(true);
    const inside = new T.Box3().setFromObject(bin);

    // Our plate, on the ram: its last station is the one under the die
    const lift = new T.Group(), plate = new T.Group();
    const steel = new T.MeshStandardMaterial({ color: '#3c3d3f', metalness: 1, roughness: 0.38 });
    plate.position.set(die.x - RADIUS, die.y, die.z);
    plate.add(new T.Mesh(cyl(RADIUS + 0.0085, RADIUS + 0.0085, 0.0035), steel), new T.Mesh(cyl(0.004, 0.005, 0.0065, 6), steel));
    for (let i = 0; i < STATIONS; i++) {
        // A ring around each station, so that the plate reads as one
        const ring = new T.Mesh(cyl(0.0064, 0.0064, 0.0042, 16), steel), [x, z] = at(i);
        ring.position.set(x, 0, z);
        plate.add(ring);
    }
    lift.add(plate);
    scene.add(lift);

    // How the press is made, read from its bones: the lever's hinge rides on the ram, and a link ties it to the frame
    const lever = bones.Lever, link = bones.PullArm, target = bones.ArmTarget;
    const rest = { lever: lever.position.clone(), holder: bones.ShellHolder.position.clone(), primer: bones.PrimerHolder.position.clone() };
    const arm = { y: target.position.y, z: target.position.z, length: Math.hypot(link.position.y - lever.position.y - target.position.y, target.position.z), top: link.position.y - lever.position.y };
    const riseAt = angle => {
        const y = arm.y * Math.cos(angle) - arm.z * Math.sin(angle), z = arm.y * Math.sin(angle) + arm.z * Math.cos(angle);
        return { rise: arm.top - y - Math.sqrt(Math.max(0, arm.length * arm.length - z * z)), y, z };
    };
    // The pull that brings the ram up by RISE
    let low = 0, high = 1.9;
    for (let i = 0; i < 24; i++) {
        const middle = (low + high) / 2;
        (riseAt(middle).rise < RISE ? (low = middle) : (high = middle));
    }
    Object.assign(state, { model, bones, lift, plate, rest, riseAt, full: low, bin: inside });
}

/** Where a station is on the plate, seen from its middle: the last one is under the die. */
function at(station) {
    const angle = (STATIONS - 1 - station) * STEP;
    return [Math.cos(angle) * RADIUS, Math.sin(angle) * RADIUS];
}

function onPlate(round, station) {
    const [x, z] = at(station);
    round.position.set(x, 0.0035, z);
}

function sound(name) {
    window.pobratymBanco?.play(name);
}

async function create(canvas, owner) {
    const renderer = new T.WebGLRenderer({ canvas, antialias: true, alpha: true });
    renderer.toneMapping = T.NeutralToneMapping;
    renderer.toneMappingExposure = 1.15;
    const scene = new T.Scene(), camera = new T.PerspectiveCamera(30, 1, 0.05, 30);
    scene.environment = studio(renderer);
    const sun = new T.DirectionalLight('#ffe9cf', 2.4);
    sun.position.set(1.5, 3, 2.5);
    const fill = new T.DirectionalLight('#b7c9dd', 0.7);
    fill.position.set(-3, 2, -1);
    scene.add(sun, fill);
    const state = {
        renderer, scene, camera, owner, canvas, turn: 0.92, slots: Array(STATIONS).fill(null), flying: [], pile: [],
        total: 0, fed: 0, made: 0, stroke: null, rate: 0, frame: 0, down: null, stops: new AbortController(),
    };
    presses.set(canvas, state);
    build(state, await readGlb(MODEL, renderer));
    setRam(state, 0);
    canvas.addEventListener('pointerdown', e => { state.down = e.clientX; canvas.setPointerCapture(e.pointerId); }, { signal: state.stops.signal });
    canvas.addEventListener('pointermove', e => {
        if (state.down !== null) {
            state.turn = Math.max(-0.9, Math.min(1.5, state.turn + (e.clientX - state.down) * 0.006));
            state.down = e.clientX;
            draw(state);
        }
    }, { signal: state.stops.signal });
    canvas.addEventListener('pointerup', () => { state.down = null; }, { signal: state.stops.signal });
    state.watch = new ResizeObserver(() => draw(state));
    state.watch.observe(canvas);
    draw(state);
    return state;
}

function setRam(state, pulled) {
    const { bones, rest } = state, angle = pulled * state.full, { rise, y, z } = state.riseAt(angle);
    bones.Lever.rotation.set(angle, 0, 0);
    bones.Lever.position.y = rest.lever.y + rise;
    bones.ShellHolder.position.y = rest.holder.y + rise;
    bones.PrimerHolder.position.y = rest.primer.y + rise;
    // The link keeps pointing at its pin on the lever
    const down = rest.lever.y + rise + y - bones.PullArm.position.y;
    bones.PullArm.rotation.set(Math.atan2(z, down), 0, 0);
    state.lift.position.y = rise;
}

function draw(state) {
    const { canvas, renderer, camera } = state, w = canvas.clientWidth, h = canvas.clientHeight, ratio = Math.min(devicePixelRatio, 2);
    if (!w || !h || !state.model) {
        return;
    }
    if (canvas.width !== Math.floor(w * ratio) || canvas.height !== Math.floor(h * ratio)) {
        renderer.setPixelRatio(ratio);
        renderer.setSize(w, h, false);
    }
    camera.aspect = w / h;
    // Far enough to hold the press and its bin in a wide or a narrow view
    const distance = 0.8 * Math.max(1, 1.45 / camera.aspect), look = [0.93, 0.9, 0.5];
    camera.position.set(look[0] + Math.sin(state.turn) * distance, 1.27, look[2] + Math.cos(state.turn) * distance);
    camera.lookAt(...look);
    camera.updateProjectionMatrix();
    renderer.render(state.scene, camera);
}

/** A case is set on the first station, while there are still rounds to make. */
function feed(state) {
    if (state.fed < state.total && !state.slots[0]) {
        const round = makeRound(state);
        onPlate(round, 0);
        state.plate.add(round);
        state.slots[0] = round;
        state.fed++;
    }
}

/** The top of the stroke: every station does its work at once. */
function work(state) {
    state.slots.forEach((round, station) => {
        if (round) {
            round.userData.stage = station + 1;
        }
    });
}

/** The plate has turned one station: the finished round leaves for the bin, the others move on. */
function index(state) {
    const done = state.slots[STATIONS - 1];
    for (let i = STATIONS - 1; i > 0; i--) {
        state.slots[i] = state.slots[i - 1];
        if (state.slots[i]) {
            onPlate(state.slots[i], i);
        }
    }
    state.slots[0] = null;
    state.plate.rotation.y = 0;
    // A bullet is set on the mouth of the case that comes under the die
    const next = state.slots[STATIONS - 1];
    if (next) {
        next.userData.bullet.visible = true;
        seat(next, 0);
    }
    if (done) {
        const from = done.getWorldPosition(new T.Vector3());
        done.removeFromParent();
        const round = state.makeWhole();
        round.position.copy(from);
        state.scene.add(round);
        // Laid in rows on the bin's inner floor, which is well above the bench, layer over layer
        const n = state.pile.length + state.flying.length, { min, max } = state.bin, across = 4, deep = 14, layer = Math.floor(n / (across * deep));
        const to = new T.Vector3(min.x + 0.075 + (n % across) * 0.066 + Math.random() * 0.006, min.y + 0.092 + (layer % 4) * 0.0095,
            min.z + 0.045 + (Math.floor(n / across) % deep) * 0.0108 + Math.random() * 0.002);
        state.flying.push({ round, from, to, t: 0, spin: (Math.random() - 0.5) * 0.3 });
        state.made++;
        state.owner?.invokeMethodAsync('Made', state.made, state.total);
    }
    feed(state);
}

function settle(state, fly) {
    fly.round.position.copy(fly.to);
    fly.round.rotation.set(0, fly.spin, Math.PI / 2);
    state.pile.push(fly.round);
    sound('cade');
    // The bin shows the last few dozen: the count is in the page
    if (state.pile.length > 220) {
        state.scene.remove(state.pile.shift());
    }
}

function tick(state, now) {
    state.frame = 0;
    // The press keeps its pace on a slow PC too: only what flies is slowed with the picture
    const real = Math.min(1, (now - (state.last ?? now)) / 1000), dt = Math.min(0.05, real);
    state.last = now;
    const s = state.stroke;
    if (s) {
        s.t = Math.min(1, s.t + real / s.seconds);
        // Down in the first part, a short stop at the bottom of the pull, back up, and the plate turns on the way
        const pulled = s.t < 0.42 ? ease(s.t / 0.42) : s.t < 0.52 ? 1 : s.t < 0.9 ? 1 - ease((s.t - 0.52) / 0.38) : 0;
        setRam(state, pulled);
        if (!s.worked && s.t >= 0.42) {
            s.worked = true;
            work(state);
            sound('pressa');
        }
        if (!s.back && s.t >= 0.9 && s.seconds > 0.4) {
            s.back = true;
            sound('leva');
        }
        const seating = state.slots[STATIONS - 1];
        if (seating && s.t < 0.52) {
            seat(seating, Math.min(1, Math.max(0, (s.t - 0.25) / 0.17)));
        }
        if (s.t > 0.62) {
            state.plate.rotation.y = -STEP * ease(Math.min(1, (s.t - 0.62) / 0.33));
        }
        if (s.t >= 1) {
            state.stroke = null;
            index(state);
        }
    }
    for (let i = state.flying.length - 1; i >= 0; i--) {
        const fly = state.flying[i];
        fly.t = Math.min(1, fly.t + Math.min(0.12, real) / 0.45);
        fly.round.position.lerpVectors(fly.from, fly.to, fly.t);
        fly.round.position.y += Math.sin(fly.t * Math.PI) * 0.16;
        fly.round.rotation.z = fly.t * Math.PI / 2;
        if (fly.t >= 1) {
            state.flying.splice(i, 1);
            settle(state, fly);
        }
    }
    const busy = state.made < state.total;
    if (!state.stroke && state.rate > 0 && busy) {
        begin(state, 1 / state.rate);
    }
    draw(state);
    if (state.stroke || state.flying.length > 0) {
        state.frame = requestAnimationFrame(t => tick(state, t));
    } else {
        state.last = null;
        if (!busy && state.total > 0 && !state.told) {
            state.told = true;
            state.rate = 0;
            state.owner?.invokeMethodAsync('Idle');
        }
    }
}

const ease = t => t * t * (3 - 2 * t);

function begin(state, seconds) {
    if (state.stroke || state.made >= state.total) {
        return false;
    }
    feed(state);
    state.stroke = { t: 0, seconds, worked: false, back: false };
    state.frame ||= requestAnimationFrame(t => tick(state, t));
    return true;
}

window.pobratymPressa = {
    /** Reads the model and sets the press up: the page waits for it. */
    async start(canvas, owner) {
        const state = presses.get(canvas) ?? await create(canvas, owner);
        state.owner = owner;
    },

    /** Clears the press and the bin for a batch of so many rounds. */
    load(canvas, total) {
        const state = presses.get(canvas);
        if (!state?.model) {
            return;
        }
        state.rate = 0;
        state.stroke = null;
        for (const round of [...state.slots.filter(r => r), ...state.pile, ...state.flying.map(f => f.round)]) {
            round.removeFromParent();
        }
        state.slots.fill(null);
        state.pile.length = state.flying.length = 0;
        Object.assign(state, { total, fed: 0, made: 0, told: false });
        state.plate.rotation.y = 0;
        setRam(state, 0);
        feed(state);
        draw(state);
    },

    /** One pull by hand: false when the press is still moving or the batch is finished. */
    pull(canvas) {
        const state = presses.get(canvas);
        return state?.model ? begin(state, 0.8) : false;
    },

    /** Holds the lever at a point of the pull, 0 to 1, while nothing moves: for a still picture of the press at work. */
    pose(canvas, pulled) {
        const state = presses.get(canvas);
        if (state?.model && !state.stroke) {
            setRam(state, Math.max(0, Math.min(1, pulled)));
            draw(state);
        }
    },

    auto(canvas, perSecond) {
        const state = presses.get(canvas);
        if (state?.model) {
            state.rate = Math.max(0, Math.min(6, perSecond));
            state.frame ||= requestAnimationFrame(t => tick(state, t));
        }
    },

    dispose(canvas) {
        const state = presses.get(canvas);
        if (state) {
            state.rate = 0;
            state.stops.abort();
            state.watch?.disconnect();
            state.model?.dispose();
            cancelAnimationFrame(state.frame);
            state.renderer.dispose();
            presses.delete(canvas);
        }
    },
};
