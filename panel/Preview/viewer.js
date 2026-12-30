// The 3D preview: draws an item with its parts, or a dressed character, from the models that the panel reads on this PC.
//
//   const viewer = new Viewer(canvas);        // { bottom: 80 } keeps the lowest 80 pixels free for buttons
//   await viewer.show({ items: [{ id, parent, slot, model }], body: { skeleton, parts: [model, ...] }, folded: false });
// folded draws a weapon with its stock folded; without it the stock is open.
//   viewer.pick(event); viewer.slotsOf(id); viewer.look(turn, tilt, zoom); viewer.dispose();
//
// `model` is the item's Prefab.path. `parent` is the id of the item it is mounted on and `slot` the slot's name there, such as
// "mod_scope", or "Headwear" on the character. Without `body` the first item is drawn by itself.
import * as T from './three.js';

const HEAD = 'Base HumanHead', NONE = new T.Matrix4();
const ON_HEAD = ['Headwear', 'Earpiece', 'FaceCover', 'Eyewear'];
const IN_HAND = ['FirstPrimaryWeapon', 'SecondPrimaryWeapon', 'Holster'];
// Armour inserts, plates and the chambered round are inside something else: the game doesn't show them either
const INSIDE = /^((helmet|soft_armor)_\w+|\w+_plate|collar|groin(_back)?|shoulder_[lr]|patron_in_weapon\w*)$/i;

// Items are drawn standing up, while weapons have their top along Z and the head bone lies on its side
const ON_SLOT = new T.Quaternion(Math.SQRT1_2, 0, 0, Math.SQRT1_2), ON_BONE = new T.Quaternion(-0.5, -0.5, -0.5, 0.5);

const models = new Map(), textures = new Map(), onScreen = new Map();

// Pictures of items are small: they use small textures, kept apart, and only the last models drawn stay in memory
const SMALL = 256, KEPT = 150;

function once(cache, key, make) {
    if (!cache.has(key)) {
        cache.set(key, make().catch(e => { cache.delete(key); throw e; }));
    }
    return cache.get(key);
}

// About two dressed characters with rich weapons
const ROOM = 600e6;

/** Frees the graphics memory of what is not on screen, once someone browsing the lists has filled it. */
async function makeRoom() {
    const inUse = [...onScreen.values()].flat();
    const small = [...models].filter(([key]) => key.endsWith('|small'));
    for (const [key, promise] of small.slice(0, Math.max(0, small.length - KEPT))) {
        const model = await promise.catch(() => null);
        if (model && !inUse.includes(model)) {
            forget(key, model);
            for (const t of model.paints.flatMap(p => p.userData.textures)) {
                t.dispose();
                textures.delete(t.userData.key);
            }
        }
    }
    const loaded = await Promise.all([...textures].map(async ([key, t]) => [key, await t.catch(() => null)]));
    const size = t => t?.mipmaps.length ? t.mipmaps.reduce((n, m) => n + m.data.length, 0) : 0;
    if (loaded.reduce((n, [, t]) => n + size(t), 0) < ROOM) {
        return;
    }
    const kept = new Set(inUse.flatMap(m => m.paints).flatMap(p => p.userData.textures));
    for (const [key, texture] of loaded) {
        if (texture && !kept.has(texture)) {
            texture.dispose();
            textures.delete(key);
        }
    }
    for (const [key, promise] of [...models]) {
        const model = await promise.catch(() => null);
        if (model && !inUse.includes(model)) {
            forget(key, model);
        }
    }
}

function forget(key, model) {
    model.shapes.forEach(s => s.geometry.dispose());
    model.paints.forEach(p => p.dispose());
    models.delete(key);
}

async function get(url) {
    const answer = await fetch(url);
    if (!answer.ok) {
        throw new Error(`${url}: ${answer.status} ${await answer.text()}`);
    }
    return answer.arrayBuffer();
}

const loadModel = (key, small = false) => once(models, small ? key + '|small' : key, async () => {
    const file = await get('/3d/modello?chiave=' + encodeURIComponent(key));
    const length = new DataView(file).getInt32(0, true);
    const model = JSON.parse(new TextDecoder().decode(new Uint8Array(file, 4, length)));
    const at = 4 + length;
    model.shapes = model.shapes.map(shape => {
        const geometry = new T.BufferGeometry();
        const add = (name, start, type, size) => start !== undefined
            && geometry.setAttribute(name, new T.BufferAttribute(new type(file, at + start, shape.vertices * size), size));
        add('position', shape.position, Float32Array, 3);
        add('normal', shape.normal, Float32Array, 3);
        add('tangent', shape.tangent, Float32Array, 4);
        add('uv', shape.uv, Float32Array, 2);
        add('skinWeight', shape.weights, Float32Array, 4);
        add('skinIndex', shape.joints, Uint16Array, 4);
        geometry.setIndex(new T.BufferAttribute(new (shape.wide ? Uint32Array : Uint16Array)(file, at + shape.index, shape.indices), 1));
        shape.groups.forEach((g, i) => geometry.addGroup(g.start, g.count, i));
        if (!geometry.attributes.normal) {
            geometry.computeVertexNormals();
        }
        return { geometry, inverses: shape.bindPoses?.map(m => new T.Matrix4().fromArray(m)) };
    });
    model.paints = model.paints.map(p => makePaint(p, model.pictures, small));
    return model;
});

// Unity's texture formats that the graphics card reads as they are: format and bytes for each 4x4 block
const BLOCKS = {
    10: [T.RGBA_S3TC_DXT1_Format, 8], 12: [T.RGBA_S3TC_DXT5_Format, 16], 25: [T.RGBA_BPTC_Format, 16],
    26: [T.RED_RGTC1_Format, 8], 27: [T.RED_GREEN_RGTC2_Format, 16],
};

const loadTexture = (picture, color, small) => {
    const key = `${picture.file}/${picture.id}/${color}${small ? '/small' : ''}`;
    return once(textures, key, () => readTexture(small ? shrink(picture) : picture, color).then(t => { t.userData.key = key; return t; }));
};

/** The same picture without its largest sizes, which come first in the file. */
function shrink(picture) {
    let { width, height, sizes } = picture, skip = 0;
    const block = BLOCKS[picture.format]?.[1], pixel = PLAIN[picture.format]?.[0];
    while (sizes > 1 && Math.max(width, height) > SMALL && (block || pixel)) {
        skip += block ? Math.ceil(width / 4) * Math.ceil(height / 4) * block : width * height * pixel;
        width = Math.max(1, width >> 1);
        height = Math.max(1, height >> 1);
        sizes--;
    }
    return { ...picture, width, height, sizes, skip };
}

async function readTexture(picture, color) {
    const data = new Uint8Array(await get(`/3d/texture?chiave=${encodeURIComponent(picture.bundle)}&file=${encodeURIComponent(picture.file)}&id=${picture.id}&salta=${picture.skip ?? 0}`));
    let { width, height } = picture, at = 0, texture;
    if (BLOCKS[picture.format]) {
        const [format, size] = BLOCKS[picture.format], levels = [];
        for (let i = 0; i < picture.sizes; i++) {
            const length = Math.ceil(width / 4) * Math.ceil(height / 4) * size;
            levels.push({ data: data.subarray(at, at += length), width, height });
            width = Math.max(1, width >> 1);
            height = Math.max(1, height >> 1);
        }
        texture = new T.CompressedTexture(levels, picture.width, picture.height, format);
        texture.minFilter = levels.length > 1 ? T.LinearMipmapLinearFilter : T.LinearFilter;
    } else {
        texture = new T.DataTexture(plainPixels(data, picture), width, height, T.RGBAFormat);
        texture.generateMipmaps = true;
        texture.minFilter = T.LinearMipmapLinearFilter;
    }
    texture.magFilter = T.LinearFilter;
    texture.wrapS = texture.wrapT = T.RepeatWrapping;
    texture.anisotropy = 8;
    texture.colorSpace = color ? T.SRGBColorSpace : T.NoColorSpace;
    texture.needsUpdate = true;
    return texture;
}

// Uncompressed formats, by where red, green, blue and alpha sit in each pixel
const PLAIN = { 1: [1, -1, -1, -1, 0], 3: [3, 0, 1, 2, -1], 4: [4, 0, 1, 2, 3], 5: [4, 1, 2, 3, 0], 14: [4, 2, 1, 0, 3], 63: [1, 0, 0, 0, -1] };

function plainPixels(data, { format, width, height, name }) {
    const layout = PLAIN[format];
    if (!layout) {
        throw new Error(`Formato ${format} della texture ${name} non supportato`);
    }
    const [size, ...from] = layout, pixels = new Uint8Array(width * height * 4);
    for (let i = 0; i < width * height; i++) {
        from.forEach((f, c) => pixels[i * 4 + c] = f < 0 ? 255 : data[i * size + f]);
    }
    return pixels;
}

// The game's materials keep the strength of the reflection in the color's alpha and its sharpness in a texture of its own
function makePaint(paint, pictures, small) {
    const [r, g, b, a] = paint.color, name = paint.shader.toLowerCase(), values = paint.values, mode = name.includes('standard') ? values._Mode : 0;
    const glass = /glass|transparent|collimator|optic/.test(name) || mode >= 2, cut = /cutout/.test(name) || mode === 1;
    const material = new T.MeshStandardMaterial({
        name: paint.name, color: new T.Color().setRGB(r, g, b, T.SRGBColorSpace), roughness: 0.75, metalness: 0,
        transparent: glass, opacity: glass ? Math.max(0.15, Math.min(a, 0.6)) : 1, depthWrite: !glass, alphaTest: cut ? values._Cutoff ?? 0.5 : 0,
    });
    const own = { gloss: { value: null }, strength: { value: values._Specularness ?? 1 }, sharpness: { value: values._Glossness ?? 1 }, most: { value: 0.6 } };
    // Only textures without a second color channel use the packed form of the normals
    const packed = paint.normal !== undefined && [12, 25].includes(pictures[paint.normal].format);
    material.customProgramCacheKey = () => `${packed}${!!own.gloss.value}${glass || cut}`;
    material.onBeforeCompile = shader => {
        Object.assign(shader.uniforms, own);
        const has = own.gloss.value && material.map;
        shader.fragmentShader = shader.fragmentShader
            .replace('#include <common>', '#include <common>\nuniform sampler2D gloss; uniform float strength, sharpness, most; float shine = 0.2;')
            .replace('#include <map_fragment>', `#include <map_fragment>
                #ifdef USE_MAP
                    shine = texture2D(map, vMapUv).a;
                #endif
                // The game's own picture is less vivid than its textures
                diffuseColor.rgb = mix(vec3(dot(diffuseColor.rgb, vec3(0.2126, 0.7152, 0.0722))), diffuseColor.rgb, 0.72);
                ${glass || cut ? '' : 'diffuseColor.a = 1.0;'}`)
            .replace('#include <roughnessmap_fragment>', `float roughnessFactor = roughness;
                ${has ? 'roughnessFactor = 1.0 - clamp(texture2D(gloss, vMapUv).r * (0.35 + 0.3 * min(sharpness, 2.0)), 0.0, 0.85);' : ''}`)
            .replace('#include <lights_physical_fragment>', `#include <lights_physical_fragment>
                ${has ? 'material.specularColor = vec3(clamp(shine * shine * strength * 0.6, 0.01, most)); material.specularColorBlended = material.specularColor;' : ''}`);
        if (packed) {
            shader.fragmentShader = shader.fragmentShader.replace('#include <normal_fragment_maps>', `
                vec4 bump = texture2D(normalMap, vNormalMapUv);
                vec3 mapN = vec3(vec2(bump.r * bump.a, bump.g) * 2.0 - 1.0, 0.0);
                mapN.z = sqrt(max(0.0, 1.0 - dot(mapN.xy, mapN.xy)));
                normal = normalize(tbn * mapN);`);
        }
    };
    material.userData.textures = [];
    material.userData.most = own.most;
    const load = (index, color, put) => index === undefined ? null
        : loadTexture(pictures[index], color, small).then(t => { put(t); material.userData.textures.push(t); material.needsUpdate = true; }, e => console.warn(e.message));
    // Without its picture a piece would come out white
    const plain = () => material.map || material.color.set('#4a4843');
    material.userData.ready = Promise.all([
        load(paint.map, true, t => material.map = t)?.then(plain) ?? plain(), load(paint.normal, false, t => material.normalMap = t), load(paint.gloss, false, t => own.gloss.value = t),
    ]);
    return material;
}

/** One copy of a model, ready to be mounted: its parts as a tree, and the pieces to draw. */
function build(model, worn) {
    const nodes = model.parts.map(p => {
        const node = new T.Object3D();
        node.name = p.name;
        node.position.fromArray(p.position);
        node.quaternion.fromArray(p.rotation);
        node.scale.fromArray(p.scale);
        node.visible = !p.hidden;
        return node;
    });
    model.parts.forEach((p, i) => p.parent >= 0 && nodes[p.parent].add(nodes[i]));
    const hasWorn = model.drawn.some(d => d.worn === true);
    const drawn = model.drawn.filter(d => d.worn === undefined || d.worn === (worn && hasWorn));
    return { root: nodes[0], nodes, drawn, model };
}

/** Puts what moves with the stock where the game has it, open or folded, whatever pose the file came in. */
function fold({ nodes, model }, folded) {
    for (const f of model.folds) {
        nodes[f.part].position.fromArray(folded ? f.foldedPosition : f.openPosition);
        nodes[f.part].quaternion.fromArray(folded ? f.foldedRotation : f.openRotation);
    }
}

const find = (copy, name) => copy.nodes.find(n => n.name.toLowerCase() === name.toLowerCase());

export class Viewer {
    #moving = 0; #folded = false; #open = 0; #rooms = null;
    #renderer; #scene = new T.Scene(); #camera = new T.PerspectiveCamera(28, 1, 0.01, 50); #content = new T.Group();
    #turn = 0.5; #tilt = 0.08; #distance = 3; #center = new T.Vector3(); #near = 0.2; #far = 8; #asked = 0; #frame = 0; #floor; #sun; #head = null; #copies = new Map(); #small; #bottom; #size = null; #icon = null; #stops = new AbortController();

    constructor(canvas, { background = null, small = false, bottom = 0 } = {}) {
        this.#small = small;
        this.#bottom = bottom;
        const renderer = this.#renderer = new T.WebGLRenderer({ canvas, antialias: true, alpha: true, powerPreference: 'high-performance' });
        renderer.toneMapping = T.NeutralToneMapping;
        renderer.toneMappingExposure = 0.8;
        renderer.shadowMap.enabled = true;
        renderer.shadowMap.type = T.PCFShadowMap;
        const scene = this.#scene;
        scene.background = background ? new T.Color(background) : null;
        scene.environment = studio(renderer);
        const light = (color, power, x, y, z) => {
            const l = new T.DirectionalLight(color, power);
            l.position.set(x, y, z);
            scene.add(l, l.target);
            return l;
        };
        const sun = this.#sun = light('#ffe9cf', 2.6, 2.5, 4, 3);
        sun.castShadow = true;
        sun.shadow.mapSize.set(2048, 2048);
        sun.shadow.bias = -0.0004;
        sun.shadow.normalBias = 0.01;
        light('#b7c9dd', 1.8, -3, 2.5, -3);
        this.#floor = new T.Mesh(new T.PlaneGeometry(6, 6).rotateX(-Math.PI / 2), new T.ShadowMaterial({ opacity: 0.35 }));
        this.#floor.receiveShadow = true;
        scene.add(this.#floor, this.#content);
        this.#listen(canvas);
        new ResizeObserver(() => {
            // A menu that opens beside the model makes the canvas narrower: the model stays whole and as near as it was
            const before = this.#far;
            this.#fit();
            this.#distance *= this.#far / before;
            this.draw();
        }).observe(canvas);
    }

    /** Shows a new scene. Pieces that can't be read are left out and returned with the reason. */
    async show({ items = [], body = null, folded = false }) {
        const asked = ++this.#asked, problems = [];
        // The knife is not seen on the body, neither here nor in the game
        items = items.filter(i => !INSIDE.test(i.slot ?? '') && !(body && i.slot === 'Scabbard'));
        const load = async key => {
            try {
                return await loadModel(key, this.#small);
            } catch (e) {
                problems.push({ model: key, reason: e.message });
                return null;
            }
        };
        const [skeleton, bodyParts, gear] = await Promise.all([
            body ? load(body.skeleton) : null, Promise.all((body?.parts ?? []).map(load)), Promise.all(items.map(i => load(i.model)))]);
        const used = [...bodyParts, ...gear].filter(m => m).flatMap(m => m.paints);
        await Promise.all(used.map(p => p.userData.ready));
        // A newer request came in while this one was loading
        if (asked !== this.#asked) {
            return problems;
        }

        // Skin and eyes never shine like metal: without this limit some eyes come out white
        bodyParts.forEach((m, i) => /head/i.test(body.parts[i]) && m?.paints.forEach(p => p.userData.most.value = 0.06));

        this.#folded = folded;
        const group = new T.Group(), copies = this.#copies = new Map();
        const person = skeleton && build(skeleton, false);
        if (person) {
            group.add(person.root);
        }
        const slots = new Set(items.map((i, n) => gear[n] && i.slot));
        items.forEach((item, i) => gear[i] && copies.set(item.id, { ...build(gear[i], !!person), item }));
        const folds = [...copies.values()].filter(c => c.model.folds);
        folds.forEach(c => fold(c, folded));
        for (const copy of copies.values()) {
            const { parent, slot } = copy.item, holder = copies.get(parent);
            if (!holder && items.some(i => i.id === parent)) {
                // What it is mounted on couldn't be read, so there is no place for it nor for what it carries
                copies.delete(copy.item.id);
                continue;
            }
            const place = holder ? find(holder, slot) : null;
            if (place) {
                place.add(copy.root);
                copy.root.position.set(0, 0, 0);
                copy.root.quaternion.copy(ON_SLOT);
            } else if (holder) {
                problems.push({ model: copy.item.model, reason: `Manca il punto di aggancio ${slot}` });
            } else if (!person) {
                group.add(copy.root);
            } else if (ON_HEAD.includes(slot)) {
                find(person, HEAD).add(copy.root);
                copy.root.position.set(0, 0, 0);
                copy.root.quaternion.copy(ON_BONE);
            } else if (!IN_HAND.includes(slot)) {
                group.add(copy.root);
            }
        }
        if (person) {
            const arms = [...copies.values()].filter(c => IN_HAND.includes(c.item.slot) && !copies.has(c.item.parent));
            pose(person, group, arms, slots.has('Backpack'));
        }
        group.updateMatrixWorld(true);
        for (const model of bodyParts.filter(m => m)) {
            const copy = build(model, true);
            for (const d of copy.drawn) {
                group.add(this.#piece(copy, d, person, slots.has('FaceCover') && d.variants?.FaceCover));
            }
        }
        for (const copy of copies.values()) {
            for (const d of copy.drawn) {
                const mesh = this.#piece(copy, d, person, variant(d, copy.item.slot, slots));
                mesh.userData.item = copy.item.id;
                (mesh.isSkinnedMesh ? group : copy.nodes[d.part]).add(mesh);
            }
        }

        this.#content.removeFromParent();
        this.#content = group;
        this.#head = person ? find(person, HEAD) : null;
        this.#scene.add(group);
        this.#frameAll(!!person);
        this.draw();
        this.#icon = gear[0]?.icon ?? null;
        onScreen.set(this, [skeleton, ...bodyParts, ...gear].filter(m => m));
        makeRoom();
        return problems;
    }

    /** Whether what is shown has a folded pose. False when the game's files don't say how the stock folds: then it is always drawn open. */
    get folds() {
        return [...this.#copies.values()].some(c => c.model.folds);
    }

    /** The id of the item under the pointer, or null. */
    pick(event) {
        const box = this.#renderer.domElement.getBoundingClientRect(), ray = new T.Raycaster();
        ray.setFromCamera(new T.Vector2((event.clientX - box.left) / box.width * 2 - 1, 1 - (event.clientY - box.top) / box.height * 2), this.#camera);
        return ray.intersectObject(this.#content, true).find(h => h.object.userData.item !== undefined)?.object.userData.item ?? null;
    }

    /** Where on the canvas the slots of an item are, to put buttons on them: [{ slot, x, y }] in CSS pixels. */
    slotsOf(id) {
        const copy = this.#copies.get(id), { clientWidth, clientHeight } = this.#renderer.domElement;
        this.#aim();
        return (copy?.nodes ?? []).filter(n => /^(mod_|cartridges|patron)/i.test(n.name)).map(n => {
            const at = n.getWorldPosition(new T.Vector3()).project(this.#camera);
            return { slot: n.name, x: (at.x + 1) / 2 * clientWidth, y: (1 - at.y) / 2 * clientHeight };
        });
    }

    /** Turns to an angle, in degrees, with the tilt and how close: 1 shows everything, 2 is twice as near. */
    look(turn, tilt = 5, zoom = 1) {
        this.#turn = turn * Math.PI / 180;
        this.#tilt = tilt * Math.PI / 180;
        this.#distance = this.#far / 1.6 / zoom;
        this.draw();
    }

    /** Turns and zooms from where the view is now, also after the mouse has moved it. */
    step(turn, zoom = 1) {
        this.#turn += turn * Math.PI / 180;
        this.#distance = Math.max(this.#near, Math.min(this.#far, this.#distance / zoom));
        this.draw();
    }

    /**
     * The workbench: takes parts off their mounts without removing them. amounts is { id: 0..1 }, 1 is fully out,
     * and the ids left out go back in. Each part leaves the way it really comes off, as far as it needs to be seen whole,
     * and what is mounted on it follows. With more than one part out the view steps back to hold them all.
     * Resolves when everything is still.
     */
    apart(amounts = {}, ms = 320) {
        const copies = [...this.#copies].filter(([, c]) => c.root?.parent && this.#copies.has(c.item.parent));
        if (!copies.length) {
            return Promise.resolve();
        }
        if (copies.some(([, c]) => !c.out)) {
            this.#measureParts(copies);
        }
        const run = ++this.#moving, start = performance.now(), from = new Map();
        for (const [id, c] of copies) {
            from.set(c, c.away);
            c.to = Math.max(0, Math.min(1, Number(amounts[id]) || 0));
        }
        const wide = copies.filter(([, c]) => c.to > 0).length > 1 ? 1 : 0, was = this.#open;
        return new Promise(done => {
            const tick = now => {
                if (run !== this.#moving) {
                    return done();
                }
                const t = ms > 0 ? Math.max(0, Math.min(1, (now - start) / ms)) : 1, slow = 1 - (1 - t) ** 3;
                for (const [c, was] of from) {
                    // Going back in it overshoots a little, as a part that snaps into its seat
                    const eased = c.to < was ? 1 + 2.70158 * (t - 1) ** 3 + 1.70158 * (t - 1) ** 2 : slow;
                    c.away = was + (c.to - was) * eased;
                    c.root.position.copy(c.out).multiplyScalar(c.away);
                }
                this.#openTo(was + (wide - was) * slow);
                this.draw();
                t < 1 ? requestAnimationFrame(tick) : done();
            };
            tick(start);
        });
    }

    /** Once for each weapon shown, while everything is in its place: where each part goes when it is out, and the room that all of them take. */
    #measureParts(copies) {
        this.#content.updateMatrixWorld(true);
        const boxes = new Map();
        this.#content.traverse(mesh => {
            const id = mesh.isMesh ? mesh.userData.item : undefined;
            if (id !== undefined) {
                const box = boxes.get(id) ?? new T.Box3(), points = mesh.geometry.attributes.position, at = new T.Vector3();
                for (let i = 0; i < points.count; i++) {
                    box.expandByPoint(at.fromBufferAttribute(points, i).applyMatrix4(mesh.matrixWorld));
                }
                boxes.set(id, box);
            }
        });
        const middleOf = id => boxes.get(id)?.getCenter(new T.Vector3());
        const whole = new T.Box3().setFromObject(this.#content, true), gap = whole.getSize(new T.Vector3()).length() * 0.025, middle = whole.getCenter(new T.Vector3());
        // The barrel lies along Z. Its front end is where the muzzle is, or away from the stock
        const place = slots => copies.filter(([, c]) => slots.test(c.item.slot)).map(([id]) => middleOf(id)).find(at => at);
        const muzzle = place(/muzzle/i) ?? place(/barrel/i), barrel = place(/barrel/i);
        // A folded stock lies along the weapon, but its hinge is always at the back
        const hinge = this.#folded && copies.find(([, c]) => /stock/i.test(c.item.slot))?.[1].root.getWorldPosition(new T.Vector3());
        const stock = hinge || place(/stock/i);
        const front = (muzzle ? muzzle.z - (stock ?? middle).z : stock ? middle.z - stock.z : 1) < 0 ? -1 : 1;
        const wayOf = (id, { slot, parent }) => {
            if (/barrel|muzzle|silencer/i.test(slot)) {
                return [front, 0];
            }
            if (/stock/i.test(slot)) {
                return [-front, 0];
            }
            if (/magazine|grip|bipod|launcher|trigger/i.test(slot)) {
                return [0, -1];
            }
            const level = (/handguard/i.test(slot) && barrel) || middleOf(parent) || middle;
            return [0, (middleOf(id) ?? middle).y < level.y ? -1 : 1];
        };
        // Seen from the side, each part moves on until it covers none of those already placed; the ones it carries come after it
        const moved = new Map(), placed = [], root = [...this.#copies.keys()].find(id => !copies.some(([other]) => other === id));
        const order = [], left = [...copies];
        for (let ready = new Set([root]); left.length && ready.size;) {
            const next = left.filter(([, c]) => ready.has(c.item.parent));
            order.push(...next);
            next.forEach(one => left.splice(left.indexOf(one), 1));
            ready = new Set(next.map(([id]) => id));
        }
        moved.set(root, new T.Vector3());
        if (boxes.has(root)) {
            placed.push(boxes.get(root));
        }
        const all = new T.Box3().copy(boxes.get(root) ?? whole);
        for (const [id, c] of order) {
            const carried = moved.get(c.item.parent), box = boxes.get(id)?.clone().translate(carried), way = wayOf(id, c.item), move = new T.Vector3();
            // Room is left along the way it goes: parts that pass side by side may be close
            const [aside, over] = way[0] ? [gap, -gap * 0.2] : [-gap * 0.2, gap];
            for (let tries = 0; box && tries < 60; tries++) {
                const hit = placed.find(b => b.min.z < box.max.z + aside && b.max.z > box.min.z - aside && b.min.y < box.max.y + over && b.max.y > box.min.y - over);
                if (!hit) {
                    break;
                }
                const step = new T.Vector3(0,
                    way[1] > 0 ? hit.max.y - box.min.y + gap * 1.01 : way[1] < 0 ? hit.min.y - box.max.y - gap * 1.01 : 0,
                    way[0] > 0 ? hit.max.z - box.min.z + gap * 1.01 : way[0] < 0 ? hit.min.z - box.max.z - gap * 1.01 : 0);
                move.add(step);
                box.translate(step);
            }
            if (box) {
                placed.push(box);
                all.union(box);
            }
            moved.set(id, carried.clone().add(move));
            const at = c.root.getWorldPosition(new T.Vector3());
            c.out = c.root.parent.worldToLocal(at.add(move));
            c.away = 0;
        }
        for (const [, c] of left) {
            c.out = new T.Vector3();
            c.away = 0;
        }
        const size = all.getSize(new T.Vector3());
        this.#rooms = [
            { size: { ...this.#size }, center: middle },
            // A little margin: the buttons of the workbench are over the picture
            { size: { person: false, high: size.y * 1.15, wide: Math.hypot(size.x, size.z) }, center: all.getCenter(new T.Vector3()) },
        ];
    }

    /** From the closed weapon, 0, to all its parts, 1. The person's own zoom and shift are kept. */
    #openTo(open) {
        if (open === this.#open) {
            return;
        }
        const [closed, wide] = this.#rooms, mix = (a, b) => a + (b - a) * open, before = this.#far;
        this.#center.addScaledVector(wide.center.clone().sub(closed.center), open - this.#open);
        this.#size = { person: false, high: mix(closed.size.high, wide.size.high), wide: mix(closed.size.wide, wide.size.wide) };
        this.#fit();
        this.#distance *= this.#far / before;
        this.#open = open;
    }

    /** A short knock, as when a part snaps in or the bolt goes home. */
    shake(ms = 160, by = 0.004) {
        const group = this.#content, rest = group.position.clone(), start = performance.now();
        const tick = now => {
            const left = 1 - (now - start) / ms;
            if (left <= 0 || group !== this.#content) {
                group.position.copy(rest);
            } else {
                group.position.set(rest.x + (Math.random() - 0.5) * by * left, rest.y + (Math.random() - 0.5) * by * left, rest.z);
                requestAnimationFrame(tick);
            }
            this.draw();
        };
        tick(start);
    }

    /** Where a piece is on the canvas, in CSS pixels, or null. */
    whereIs(id) {
        const copy = this.#copies.get(id), { clientWidth, clientHeight } = this.#renderer.domElement;
        if (!copy?.root) {
            return null;
        }
        this.#aim();
        const at = copy.root.getWorldPosition(new T.Vector3()).project(this.#camera);
        return { x: (at.x + 1) / 2 * clientWidth, y: (1 - at.y) / 2 * clientHeight };
    }

    /** Head and shoulders from the front as a JPEG data URL, whatever the view shows, or null when there is no person. */
    photo(width = 400, height = 500, background = '#1A1A17') {
        if (!this.#head) {
            return null;
        }
        const head = spot(this.#head), camera = new T.PerspectiveCamera(20, width / height, 0.05, 50), scene = this.#scene, before = scene.background;
        // 60 cm from top to bottom: room for a big helmet above, the shoulders below
        camera.position.set(head.x, head.y + 0.05, head.z + 0.3 / Math.tan(10 * Math.PI / 180));
        camera.lookAt(head.x, head.y + 0.02, head.z);
        scene.background = new T.Color(background);
        this.#renderer.setPixelRatio(1);
        this.#renderer.setSize(width, height, false);
        this.#renderer.render(scene, camera);
        // Read at once: the picture is gone after this turn of the event loop
        const picture = this.#renderer.domElement.toDataURL('image/jpeg', 0.9);
        scene.background = before;
        this.draw();
        return picture;
    }

    /** Loads what a picture of these items needs, without drawing it. */
    async prepare(items) {
        const loaded = await Promise.all(items.filter(i => !INSIDE.test(i.slot ?? '')).map(i => loadModel(i.model, this.#small).catch(() => null)));
        await Promise.all(loaded.filter(m => m).flatMap(m => m.paints).map(p => p.userData.ready));
        return !!loaded[0] && (items[0].slot !== 'scheletro' || !!loaded[1]);
    }

    /** The item shown, turned as in the game's own icon and as big as fits, on a transparent background: a WebP file. */
    async picture(width, height) {
        const spin = new T.Quaternion(0, 1, 0, 0), content = this.#content, lens = this.#icon?.lens || 15;
        // The game looks at it from behind our lights: half a turn brings them in front
        content.quaternion.copy(this.#icon ? spin.multiply(new T.Quaternion().fromArray(this.#icon.rotation).normalize()) : spin.identity());
        content.updateMatrixWorld(true);
        const box = new T.Box3().setFromObject(content, true), size = box.getSize(new T.Vector3()), center = box.getCenter(new T.Vector3());
        const away = Math.max(size.y, size.x / width * height) * 0.53 / Math.tan(lens * Math.PI / 360) + size.z / 2;
        const camera = new T.PerspectiveCamera(lens, width / height, Math.max(0.001, away - size.z), away + size.z);
        camera.position.copy(center).z += away;
        // Black guns on a dark page need more light than when they fill the view
        return this.#shoot(camera, center, 2.4, width, height);
    }

    /** A garment or a head on its own, seen a little from the side, as big as fits: a WebP file like `picture`. `kind` is "busto", "gambe" or "testa". */
    async portrait(width, height, kind) {
        const turn = kind === 'testa' ? 0.45 : 0.35, lens = 15, slope = Math.tan(lens * Math.PI / 360);
        const front = new T.Vector3(Math.sin(turn), 0.06, Math.cos(turn)).normalize(), side = new T.Vector3(front.z, 0, -front.x).normalize(), up = new T.Vector3().crossVectors(front, side);
        // Measured as the camera sees it: a box around the body would leave a wide margin
        const low = new T.Vector3(1, 1, 1).multiplyScalar(Infinity), high = low.clone().negate(), at = new T.Vector3(), seen = new T.Vector3();
        this.#content.updateMatrixWorld(true);
        this.#content.traverse(mesh => {
            const count = mesh.isMesh ? mesh.geometry.attributes.position.count : 0;
            for (let i = 0; i < count; i += 3) {
                mesh.getVertexPosition(i, at).applyMatrix4(mesh.matrixWorld);
                seen.set(at.dot(side), at.dot(up), at.dot(front));
                low.min(seen);
                high.max(seen);
            }
        });
        const size = high.clone().sub(low), middle = high.clone().add(low).multiplyScalar(0.5);
        const center = side.clone().multiplyScalar(middle.x).addScaledVector(up, middle.y).addScaledVector(front, middle.z);
        const away = Math.max(size.y, size.x / width * height) * 0.53 / slope + size.z / 2;
        const camera = new T.PerspectiveCamera(lens, width / height, Math.max(0.001, away - size.z), away + size.z);
        camera.position.copy(center).addScaledVector(front, away);
        camera.lookAt(center);
        this.#floor.visible = false;
        return this.#shoot(camera, center, kind === 'testa' ? 1.1 : 1.5, width, height);
    }

    #shoot(camera, center, exposure, width, height) {
        this.#sun.castShadow = false;
        this.#sun.target.position.copy(center);
        this.#sun.position.copy(center).add(new T.Vector3(0.45, 0.75, 0.9));
        this.#renderer.toneMappingExposure = exposure;
        this.#renderer.setPixelRatio(1);
        this.#renderer.setSize(width, height, false);
        this.#renderer.render(this.#scene, camera);
        return new Promise((done, failed) => this.#renderer.domElement.toBlob(b => b ? done(b) : failed(new Error('Immagine vuota')), 'image/webp', 0.9));
    }

    draw() {
        this.#frame ||= requestAnimationFrame(() => {
            this.#frame = 0;
            const canvas = this.#renderer.domElement, { clientWidth: w, clientHeight: h } = canvas, ratio = Math.min(devicePixelRatio, 2);
            if (!w || !h) {
                return;
            }
            if (canvas.width !== Math.floor(w * ratio) || canvas.height !== Math.floor(h * ratio)) {
                this.#renderer.setPixelRatio(ratio);
                this.#renderer.setSize(w, h, false);
            }
            this.#aim();
            this.#renderer.render(this.#scene, this.#camera);
        });
    }

    dispose() {
        onScreen.delete(this);
        this.#stops.abort();
        cancelAnimationFrame(this.#frame);
        this.#renderer.dispose();
    }

    #aim() {
        const { clientWidth: w, clientHeight: h } = this.#renderer.domElement, flat = Math.cos(this.#tilt) * this.#distance;
        this.#camera.aspect = w / h;
        this.#camera.setViewOffset(w, h, 0, this.#bottom / 2, w, h);
        this.#camera.position.set(Math.sin(this.#turn) * flat, Math.sin(this.#tilt) * this.#distance, Math.cos(this.#turn) * flat).add(this.#center);
        this.#camera.lookAt(this.#center);
        this.#camera.updateProjectionMatrix();
        this.#camera.updateMatrixWorld();
    }

    #piece(copy, d, person, other) {
        const shape = copy.model.shapes[other === undefined || other === false ? d.mesh : other];
        const paints = d.materials.map(i => copy.model.paints[i] ?? new T.MeshStandardMaterial({ color: '#555' }));
        const material = paints.length === 1 ? paints[0] : paints;
        let mesh;
        if (person && d.bones && shape.inverses) {
            mesh = new T.SkinnedMesh(shape.geometry, material);
            mesh.bindMode = T.DetachedBindMode;
            const bones = d.bones.map(path => find(person, path.split('/').pop()) ?? person.root);
            mesh.bind(new T.Skeleton(bones, shape.inverses), NONE);
            mesh.frustumCulled = false;
        } else {
            mesh = new T.Mesh(shape.geometry, material);
        }
        mesh.castShadow = !paints[0].transparent;
        mesh.receiveShadow = true;
        return mesh;
    }

    /** How far to stand for everything to fit in the canvas as it is now. */
    #fit() {
        const { clientWidth: w, clientHeight: h } = this.#renderer.domElement;
        if (!this.#size || !w || !h) {
            return;
        }
        const { person, high, wide } = this.#size, free = Math.max(h / 2, h - this.#bottom * (person ? 1 : 2.2));
        // A short weapon fills the height: the row of buttons above it needs its room too
        // The end that turns towards the camera looks bigger, so a long weapon needs some more room
        const fit = Math.max(high * h / free, wide * h / w) / 2 / Math.tan(this.#camera.fov * Math.PI / 360) + (person ? 0 : wide * 0.2);
        this.#far = fit * (person ? 1.12 : 1.08) * 1.6;
    }

    #frameAll(person) {
        this.#content.updateMatrixWorld(true);
        const box = new T.Box3().setFromObject(this.#content, true), size = box.getSize(new T.Vector3()), radius = size.length() / 2;
        box.getCenter(this.#center);
        if (!this.#size && !person) {
            // A weapon is seen from its side, as in the game: from the front its length would be lost
            this.#turn = 1.15;
        }
        this.#size = { person, high: size.y, wide: person ? Math.max(size.x, size.z) : Math.hypot(size.x, size.z) };
        this.#renderer.toneMappingExposure = person ? 0.85 : 1.9;
        this.#fit();
        this.#near = radius * 0.25;
        // A new scene starts closed, and stops what was moving in the old one
        this.#open = 0;
        this.#moving++;
        this.#distance = this.#far / 1.6;
        this.#floor.visible = person;
        this.#floor.position.y = box.min.y;
        const cam = this.#sun.shadow.camera;
        this.#sun.target.position.copy(this.#center);
        this.#sun.position.copy(this.#center).add(new T.Vector3(0.45, 0.75, 0.6).multiplyScalar(radius * 3));
        Object.assign(cam, { left: -radius, right: radius, top: radius, bottom: -radius, near: radius, far: radius * 6 });
        cam.updateProjectionMatrix();
    }

    #listen(canvas) {
        const signal = { signal: this.#stops.signal };
        canvas.style.touchAction = 'none';
        canvas.addEventListener('pointerdown', e => canvas.setPointerCapture(e.pointerId), signal);
        canvas.addEventListener('contextmenu', e => e.preventDefault(), signal);
        canvas.addEventListener('pointermove', e => {
            if (e.buttons & 1) {
                this.#turn -= e.movementX * 0.008;
                this.#tilt = Math.max(-1.4, Math.min(1.4, this.#tilt + e.movementY * 0.006));
            } else if (e.buttons) {
                // Right or middle button: moves instead of turning
                const step = this.#distance * 2 * Math.tan(this.#camera.fov * Math.PI / 360) / canvas.clientHeight;
                const side = new T.Vector3().setFromMatrixColumn(this.#camera.matrixWorld, 0), up = new T.Vector3().setFromMatrixColumn(this.#camera.matrixWorld, 1);
                this.#center.addScaledVector(side, -e.movementX * step).addScaledVector(up, e.movementY * step);
            } else {
                return;
            }
            this.draw();
        }, signal);
        canvas.addEventListener('wheel', e => {
            e.preventDefault();
            this.#distance = Math.max(this.#near, Math.min(this.#far, this.#distance * Math.exp(e.deltaY * 0.001)));
            this.draw();
        }, { ...signal, passive: false });
    }
}

/** The shape that the game uses when other things are worn, so that they don't go through each other. */
function variant(d, slot, slots) {
    const v = d.variants;
    if (!v) {
        return undefined;
    }
    const armor = slots.has('ArmorVest') && slot !== 'ArmorVest', vest = slots.has('TacticalVest') && slot !== 'TacticalVest';
    return armor && vest && v.ArmorVest !== undefined ? v.ArmorVest : armor && v.Armor !== undefined ? v.Armor : vest && v.Vest !== undefined ? v.Vest
        : slot === 'Headwear' && slots.has('Earpiece') || slot === 'Earpiece' && slots.has('Headwear') ? v.Custom ?? v.Base : v.Body ?? v.Base;
}

/** A plain photo studio: a dark room with soft lights, for the reflections. */
function studio(renderer) {
    const room = new T.Scene(), box = new T.BoxGeometry();
    room.add(new T.Mesh(box, new T.MeshBasicMaterial({ color: '#2b2a27', side: T.BackSide })));
    room.children[0].scale.setScalar(12);
    for (const [power, x, y, z, w, h, d] of [[9, 0, 5.5, 0, 6, 0.1, 4], [7, 5.5, 1.5, 2, 0.1, 4, 3], [5, -5.5, 1, -2, 0.1, 5, 3], [3, 0, 1, 5.8, 5, 2, 0.1]]) {
        const lamp = new T.Mesh(box, new T.MeshBasicMaterial({ color: new T.Color(power, power * 0.97, power * 0.92) }));
        lamp.position.set(x, y, z);
        lamp.scale.set(w, h, d);
        room.add(lamp);
    }
    const maker = new T.PMREMGenerator(renderer), map = maker.fromScene(room, 0.04).texture;
    maker.dispose();
    return map;
}

// ---- Pose ----

const V = (x = 0, y = 0, z = 0) => new T.Vector3(x, y, z);
const spot = node => node.getWorldPosition(V());

/** Turns a bone so that what is now towards `from` points towards `to`, both in the scene. */
function swing(bone, from, to) {
    const turn = new T.Quaternion().setFromUnitVectors(from.clone().normalize(), to.clone().normalize());
    setTurn(bone, turn.multiply(bone.getWorldQuaternion(new T.Quaternion())));
}

function setTurn(bone, world) {
    bone.quaternion.copy(bone.parent.getWorldQuaternion(new T.Quaternion()).invert().multiply(world));
    bone.updateWorldMatrix(false, true);
}

/** Brings a hand to a place by bending the elbow towards `out`. */
function reach(person, side, target, out) {
    const bone = n => find(person, `Base Human${side}${n}`);
    const upper = bone('Upperarm'), fore = bone('Forearm1'), palm = bone('Palm');
    const shoulder = spot(upper), a = shoulder.distanceTo(spot(fore)), b = spot(fore).distanceTo(spot(palm));
    const line = target.clone().sub(shoulder), length = Math.min(line.length(), (a + b) * 0.995);
    line.normalize();
    const along = (a * a - b * b + length * length) / (2 * length), aside = Math.sqrt(Math.max(0, a * a - along * along));
    const bend = out.clone().addScaledVector(line, -out.dot(line)).normalize();
    const elbow = shoulder.clone().addScaledVector(line, along).addScaledVector(bend, aside);
    swing(upper, spot(fore).sub(shoulder), elbow.clone().sub(shoulder));
    swing(fore, spot(palm).sub(spot(fore)), shoulder.clone().addScaledVector(line, length).sub(spot(fore)));
}

/** The first weapon is held in the hands as its own model says, the second hangs on the back. */
function pose(person, group, arms, backpack) {
    group.updateMatrixWorld(true);
    const [first, second] = ['FirstPrimaryWeapon', 'SecondPrimaryWeapon', 'Holster'].map(s => arms.find(c => c.item.slot === s)).filter(c => c);
    if (!first) {
        for (const [side, x] of [['L', -1], ['R', 1]]) {
            const hip = spot(find(person, `Base Human${side}Upperarm`));
            const outwards = Math.sign(hip.x) || x;
            reach(person, side, hip.add(V(outwards * 0.13, -0.52, 0.06)), V(outwards * 0.3, 0, -1));
        }
        return;
    }
    hold(person, group, first);
    if (second) {
        sling(person, group, second, backpack);
    }
}

const FINGERS = [1, 2, 3, 4, 5].flatMap(f => [1, 2, 3].map(j => `Digit${f}${j}`));

function hold(person, group, copy) {
    const gun = find(copy, 'weapon');
    if (!gun) {
        return;
    }
    group.add(copy.root);
    copy.root.updateMatrixWorld(true);
    // Where the hands are on the weapon, in the weapon's own space
    const inverse = gun.matrixWorld.clone().invert();
    const grips = Object.fromEntries(['L', 'R'].map(side => {
        const palm = find(copy, `Base Human${side}Palm`), mark = find(copy, `weapon_${side}_IK_marker`) ?? palm;
        return [side, palm && { palm: inverse.clone().multiply(palm.matrixWorld), mark: inverse.clone().multiply(mark.matrixWorld) }];
    }));
    // The barrel points along -Y of the weapon, its top is +Z and its start is at the stock. Low ready: stock at the shoulder, muzzle down.
    const shoulder = spot(find(person, 'Base HumanRUpperarm')), right = Math.sign(shoulder.x);
    const barrel = V(-right * 0.38, -0.62, 0.68).normalize();
    const top = V(-right * 0.1, 1, 0.35).addScaledVector(barrel, -V(-right * 0.1, 1, 0.35).dot(barrel)).normalize();
    const back = barrel.clone().negate(), turn = new T.Matrix4().makeBasis(back.clone().cross(top), back, top);
    const place = turn.setPosition(shoulder.x - right * 0.05, shoulder.y - 0.09, shoulder.z + 0.13);
    copy.root.applyMatrix4(place.clone().multiply(inverse));
    copy.root.updateMatrixWorld(true);

    for (const [side, grip] of Object.entries(grips)) {
        if (!grip) {
            continue;
        }
        const hand = gun.matrixWorld.clone().multiply(grip.palm), sign = side === 'R' ? right : -right;
        reach(person, side, V().setFromMatrixPosition(hand), V(sign * 0.5, -1, -0.25));
        setTurn(find(person, `Base Human${side}Palm`), new T.Quaternion().setFromRotationMatrix(hand));
        for (const name of FINGERS) {
            const from = find(copy, `Base Human${side}${name}`), to = find(person, `Base Human${side}${name}`);
            if (from && to) {
                to.quaternion.copy(from.quaternion);
            }
        }
    }
}

/** Muzzle down along the right side of the back, further out when there is a backpack. */
function sling(person, group, copy, backpack) {
    const gun = find(copy, 'weapon');
    if (!gun) {
        return;
    }
    copy.root.updateMatrixWorld(true);
    const inverse = gun.matrixWorld.clone().invert();
    const shoulder = spot(find(person, 'Base HumanRUpperarm')), right = Math.sign(shoulder.x);
    const barrel = V(right * 0.12, -1, 0.05).normalize(), side = V(right, 0, 0), top = side.addScaledVector(barrel, -side.dot(barrel)).normalize();
    const back = barrel.negate(), place = new T.Matrix4().makeBasis(back.clone().cross(top), back, top);
    place.setPosition(right * (backpack ? 0.27 : 0.08), shoulder.y + 0.12, shoulder.z - (backpack ? 0.2 : 0.17));
    group.add(copy.root);
    copy.root.applyMatrix4(place.multiply(inverse));
}
