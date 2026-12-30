// The reloading station: a progressive press of our own design, built here from plain shapes (the game has no such model to read).
// Five stations on a turning plate work at once, so every pull of the lever after the first four gives a finished round.
//
//   pobratymPressa.start(canvas, owner)       owner.invokeMethodAsync('Made', made, total) after each round, 'Idle' when a run ends
//   pobratymPressa.load(canvas, total)        a new batch of so many rounds
//   pobratymPressa.pull(canvas)               one pull of the lever, by hand
//   pobratymPressa.auto(canvas, perSecond)    keeps pulling; 0 stops
import * as T from './three.js';

const presses = new WeakMap();
const STATIONS = 5, STEP = Math.PI * 2 / STATIONS, RADIUS = 4, DOWN = 10, UP = 21.3;
const BRASS = '#b08d4a', COPPER = '#a5673f', STEEL = '#55534a', DARK = '#2b2a25', KHAKI = '#B8A374';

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
const cyl = (top, bottom, height, sides = 16) =>
    lathe([[0, height / 2], [top, height / 2], [top, height / 2], [bottom, -height / 2], [bottom, -height / 2], [0, -height / 2]], sides);

const ball = radius => lathe(Array.from({ length: 11 }, (_, i) => [Math.sin(i / 10 * Math.PI) * radius, Math.cos(i / 10 * Math.PI) * radius]), 20);

const metal = (color, rough = 0.45) => new T.MeshStandardMaterial({ color, metalness: 0.85, roughness: rough, side: T.DoubleSide });
const paint = (color, rough = 0.7) => new T.MeshStandardMaterial({ color, metalness: 0.2, roughness: rough, side: T.DoubleSide });

function part(geometry, material, x, y, z, parent) {
    const mesh = new T.Mesh(geometry, material);
    mesh.position.set(x, y, z);
    parent.add(mesh);
    return mesh;
}

/** A case, and its bullet once it has one: seated tells how deep, from 0 (resting on the mouth) to 1. */
function makeRound(materials) {
    const round = new T.Group();
    part(cyl(0.55, 0.58, 4.4, 14), materials.brass, 0, 2.2, 0, round);
    part(cyl(0.62, 0.62, 0.25, 14), materials.brass, 0, 0.12, 0, round);
    const bullet = new T.Group();
    part(cyl(0.5, 0.5, 1.1, 12), materials.copper, 0, 0.55, 0, bullet);
    part(cyl(0.001, 0.5, 1.5, 12), materials.copper, 0, 1.85, 0, bullet);
    bullet.visible = false;
    round.add(bullet);
    round.userData = { bullet, stage: 0 };
    seat(round, 0);
    return round;
}

function seat(round, depth) {
    round.userData.bullet.position.y = 4.4 - 0.9 * depth;
}

function build(scene) {
    const m = { brass: metal(BRASS, 0.3), copper: metal(COPPER, 0.35), steel: metal(STEEL), dark: paint(DARK), frame: paint('#3a4032', 0.55), khaki: paint(KHAKI, 0.5) };
    const press = new T.Group();
    scene.add(press);
    // The bench and the casting bolted to it
    part(new T.BoxGeometry(64, 2, 34), paint('#1c1b17', 0.9), 2, -1, 2, press);
    part(new T.BoxGeometry(17, 3, 15), m.frame, 0, 1.5, 0, press);
    part(cyl(2.6, 3.2, 7, 20), m.frame, 0, 6.5, 1, press);
    for (const x of [-6.5, 6.5]) {
        part(cyl(1, 1, 27, 16), m.steel, x, 16.5, -3.5, press);
    }
    // The tool head with its five dies
    part(new T.BoxGeometry(17, 2.6, 12), m.frame, 0, 30.3, 0, press);
    const dies = [];
    for (let i = 0; i < STATIONS; i++) {
        const a = at(i);
        dies.push(part(cyl(1.05, 1.05, 6.5, 16), i === 2 ? m.khaki : m.steel, a.x, 30.5, a.z, press));
        part(cyl(1.35, 1.35, 0.7, 6), m.dark, a.x, 31.9, a.z, press);
    }
    // Powder measure over the third station, primer tube by the second, case feed behind the first
    const glass = new T.MeshStandardMaterial({ color: '#8d8a78', transparent: true, opacity: 0.28, roughness: 0.2 });
    const third = at(2), second = at(1), first = at(0);
    part(cyl(2.3, 1.2, 2.2, 18), m.dark, third.x, 35, third.z, press);
    part(cyl(2.3, 2.3, 8.5, 18), glass, third.x, 40.3, third.z, press);
    const powder = part(cyl(2.1, 2.1, 6, 18), paint('#3b3a30', 1), third.x, 39.1, third.z, press);
    part(cyl(2.45, 2.45, 0.6, 18), m.dark, third.x, 44.8, third.z, press);
    part(cyl(0.45, 0.45, 16, 10), m.steel, second.x - 1.6, 39, second.z - 1.2, press);
    part(cyl(0.75, 0.75, 14, 14), glass, first.x, 40, first.z, press);
    const waiting = [];
    for (let i = 0; i < 3; i++) {
        waiting.push(part(cyl(0.55, 0.55, 4.2, 12), m.brass, first.x, 35.4 + i * 4.4, first.z, press));
    }
    // The ram and the plate that turns on it
    const ram = new T.Group();
    press.add(ram);
    part(cyl(1.7, 1.7, 14, 20), m.steel, 0, -7, 1, ram);
    const plate = new T.Group();
    plate.position.set(0, 0, 1);
    ram.add(plate);
    part(cyl(5.6, 5.6, 0.9, 40), m.dark, 0, 0.45, 0, plate);
    part(cyl(1.2, 1.2, 1.3, 6), m.steel, 0, 1, 0, plate);
    // The lever: at rest it stands up, pulled it comes down towards the player
    const lever = new T.Group();
    lever.position.set(4.5, 5.5, 8);
    press.add(lever);
    part(cyl(0.9, 0.9, 5, 14).rotateZ(Math.PI / 2), m.steel, -1.5, 0, 0, lever);
    part(cyl(0.55, 0.55, 24, 12), m.steel, 0, 12, 0, lever);
    part(ball(1.7), m.dark, 0, 24.5, 0, lever);
    // Bullets ready on the left, the bin for the finished rounds on the right
    part(new T.BoxGeometry(9, 1, 7), m.dark, -17, 0.5, 6, press);
    for (let i = 0; i < 12; i++) {
        const b = new T.Group();
        part(cyl(0.5, 0.5, 1.1, 10), m.copper, 0, 0.55, 0, b);
        part(cyl(0.001, 0.5, 1.5, 10), m.copper, 0, 1.85, 0, b);
        b.position.set(-20 + (i % 4) * 2, 1, 4 + Math.floor(i / 4) * 2);
        press.add(b);
    }
    const bin = new T.Group();
    bin.position.set(17, 0, 5);
    press.add(bin);
    part(new T.BoxGeometry(12, 0.5, 10), m.khaki, 0, 0.25, 0, bin);
    for (const [w, d, x, z] of [[12, 0.5, 0, 5], [12, 0.5, 0, -5], [0.5, 10, 6, 0], [0.5, 10, -6, 0]]) {
        part(new T.BoxGeometry(w, 4, d), m.khaki, x, 2, z, bin);
    }
    part(new T.BoxGeometry(7, 0.4, 3).rotateZ(-0.5), m.steel, 9.5, 8.5, 3.5, press);
    return { m, press, ram, plate, lever, bin, powder, waiting };
}

/** Where a station is around the plate's centre: the first is at the back left, they turn towards the bin. */
function at(station) {
    const angle = Math.PI * 0.9 - station * STEP;
    return { x: Math.cos(angle) * RADIUS, z: 1 - Math.sin(angle) * RADIUS, angle };
}

function onPlate(round, station) {
    const a = at(station);
    round.position.set(a.x, 0.9, a.z - 1);
}

function sound(name) {
    window.pobratymBanco?.play(name);
}

function create(canvas, owner) {
    const renderer = new T.WebGLRenderer({ canvas, antialias: true, alpha: true });
    renderer.toneMapping = T.NeutralToneMapping;
    const scene = new T.Scene(), camera = new T.PerspectiveCamera(30, 1, 0.5, 400);
    const sun = new T.DirectionalLight('#ffe9cf', 3.4);
    sun.position.set(30, 60, 50);
    const fill = new T.DirectionalLight('#b7c9dd', 1.2);
    fill.position.set(-40, 30, -20);
    // No sky light in this build: two more lamps lift the shadows, one from the front and one from below
    const front = new T.DirectionalLight('#fff4dd', 2.2);
    front.position.set(-10, 20, 70);
    const floor = new T.DirectionalLight('#8d8a78', 0.5);
    floor.position.set(0, -40, 10);
    scene.add(sun, fill, front, floor);
    const built = build(scene);
    const state = {
        ...built, renderer, scene, camera, owner, canvas, turn: 0.55, slots: Array(STATIONS).fill(null), flying: [], pile: [],
        total: 0, fed: 0, made: 0, stroke: null, rate: 0, frame: 0, down: null, stops: new AbortController(),
    };
    setRam(state, 0);
    canvas.addEventListener('pointerdown', e => { state.down = e.clientX; canvas.setPointerCapture(e.pointerId); }, { signal: state.stops.signal });
    canvas.addEventListener('pointermove', e => {
        if (state.down !== null) {
            state.turn = Math.max(-0.5, Math.min(1.4, state.turn + (e.clientX - state.down) * 0.006));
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
    // The lever comes down a little over a quarter turn; the ram follows it up
    state.lever.rotation.x = pulled * 1.75;
    state.ram.position.y = DOWN + (UP - DOWN) * pulled;
}

function draw(state) {
    const { canvas, renderer, camera } = state, w = canvas.clientWidth, h = canvas.clientHeight, ratio = Math.min(devicePixelRatio, 2);
    if (!w || !h) {
        return;
    }
    if (canvas.width !== Math.floor(w * ratio) || canvas.height !== Math.floor(h * ratio)) {
        renderer.setPixelRatio(ratio);
        renderer.setSize(w, h, false);
    }
    camera.aspect = w / h;
    // Far enough to hold the bench in a wide or a narrow view
    const distance = 112 * Math.max(1, 1.45 / camera.aspect);
    camera.position.set(3 + Math.sin(state.turn) * distance, 44, 2 + Math.cos(state.turn) * distance);
    camera.lookAt(3, 20, 2);
    camera.updateProjectionMatrix();
    renderer.render(state.scene, camera);
}

/** A case comes down the tube onto the first station, while there are still rounds to make. */
function feed(state) {
    if (state.fed < state.total && !state.slots[0]) {
        const round = makeRound(state.m);
        onPlate(round, 0);
        state.plate.add(round);
        state.slots[0] = round;
        state.fed++;
    }
    const left = state.total - state.fed;
    state.waiting.forEach((c, i) => { c.visible = i < left; });
}

/** The top of the stroke: every station does its work at once. */
function work(state) {
    state.slots.forEach((round, station) => {
        if (round) {
            round.userData.stage = station + 1;
        }
    });
    if (state.slots[2]) {
        state.powder.scale.y = Math.max(0.15, state.powder.scale.y - 0.6 / Math.max(60, state.total));
        state.powder.position.y = 36.1 + 3 * state.powder.scale.y;
    }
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
    // A bullet is set on the mouth of the case that has its powder
    const next = state.slots[3];
    if (next) {
        next.userData.bullet.visible = true;
        seat(next, 0);
    }
    if (done) {
        const from = done.getWorldPosition(new T.Vector3());
        state.plate.remove(done);
        state.scene.add(done);
        done.position.copy(from);
        const n = state.pile.length;
        const to = new T.Vector3(17 - 4.5 + (n % 6) * 1.8 + Math.random() * 0.5, 1.1 + Math.floor(n / 18) * 1.1, 5 - 3.5 + (Math.floor(n / 6) % 3) * 3 + Math.random() * 0.6);
        state.flying.push({ round: done, from, to, t: 0, spin: (Math.random() - 0.5) * 0.6 });
        state.made++;
        state.owner?.invokeMethodAsync('Made', state.made, state.total);
    }
    feed(state);
}

function settle(state, fly) {
    fly.round.position.copy(fly.to);
    fly.round.rotation.set(0, fly.spin * 6, Math.PI / 2);
    state.pile.push(fly.round);
    sound('cade');
    // The bin shows the last few dozen: the count is in the page
    if (state.pile.length > 54) {
        const old = state.pile.shift();
        state.scene.remove(old);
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
        const seating = state.slots[3];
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
        fly.t = Math.min(1, fly.t + dt / 0.45);
        fly.round.position.lerpVectors(fly.from, fly.to, fly.t);
        fly.round.position.y += Math.sin(fly.t * Math.PI) * 7;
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
    state.stroke = { t: 0, seconds, worked: false };
    state.frame ||= requestAnimationFrame(t => tick(state, t));
    return true;
}

window.pobratymPressa = {
    start(canvas, owner) {
        let state = presses.get(canvas);
        if (!state) {
            state = create(canvas, owner);
            presses.set(canvas, state);
        }
        state.owner = owner;
    },

    /** Clears the press and the bin for a batch of so many rounds. */
    load(canvas, total) {
        const state = presses.get(canvas);
        if (!state) {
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
        state.powder.scale.y = 1;
        state.powder.position.y = 39.1;
        state.plate.rotation.y = 0;
        setRam(state, 0);
        feed(state);
        draw(state);
    },

    /** One pull by hand: false when the press is still moving or the batch is finished. */
    pull(canvas) {
        const state = presses.get(canvas);
        return state ? begin(state, 0.8) : false;
    },

    auto(canvas, perSecond) {
        const state = presses.get(canvas);
        if (state) {
            state.rate = Math.max(0, Math.min(6, perSecond));
            state.frame ||= requestAnimationFrame(t => tick(state, t));
        }
    },

    dispose(canvas) {
        const state = presses.get(canvas);
        if (state) {
            state.rate = 0;
            state.stops.abort();
            state.watch.disconnect();
            cancelAnimationFrame(state.frame);
            state.renderer.dispose();
            presses.delete(canvas);
        }
    },
};
