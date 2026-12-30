// A small reader of .glb models for the panel, whose three.js is a short build without the usual loader.
// It reads what the panel's own models use: parts with their place, triangles, one picture set per material, bones and skins.
//
//   const model = await readGlb('/modelli/banco-ricarica.glb', renderer);
//   scene.add(model.scene); model.named('Lever_03'); model.asset.extras   // author and license, as written in the file
import * as T from './three.js';

const ARRAYS = { 5120: Int8Array, 5121: Uint8Array, 5122: Int16Array, 5123: Uint16Array, 5125: Uint32Array, 5126: Float32Array };
const COUNTS = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT4: 16 };
const NAMES = { POSITION: 'position', NORMAL: 'normal', TEXCOORD_0: 'uv', JOINTS_0: 'skinIndex', WEIGHTS_0: 'skinWeight' };

export async function readGlb(address, renderer) {
    const answer = await fetch(address);
    if (!answer.ok) {
        throw new Error(`${address}: ${answer.status}`);
    }
    const file = await answer.arrayBuffer(), view = new DataView(file);
    if (view.getUint32(0, true) !== 0x46546C67) {
        throw new Error(`${address} is not a glb file`);
    }
    const length = view.getUint32(12, true), gltf = JSON.parse(new TextDecoder().decode(new Uint8Array(file, 20, length)));
    const bin = file.slice(20 + length + 8, 20 + length + 8 + view.getUint32(20 + length, true));

    const piece = index => {
        const part = gltf.bufferViews[index];
        return new Uint8Array(bin, part.byteOffset ?? 0, part.byteLength);
    };
    const values = index => {
        const a = gltf.accessors[index], part = gltf.bufferViews[a.bufferView], size = COUNTS[a.type], kind = ARRAYS[a.componentType];
        const start = (part.byteOffset ?? 0) + (a.byteOffset ?? 0), step = part.byteStride ?? size * kind.BYTES_PER_ELEMENT;
        if (step === size * kind.BYTES_PER_ELEMENT && start % kind.BYTES_PER_ELEMENT === 0) {
            return { array: new kind(bin, start, a.count * size), size };
        }
        // Values woven with others, or not on a boundary: copied out one by one
        const array = new kind(a.count * size), from = new DataView(bin), read = { 5120: 'getInt8', 5121: 'getUint8', 5122: 'getInt16', 5123: 'getUint16', 5125: 'getUint32', 5126: 'getFloat32' }[a.componentType];
        for (let i = 0; i < a.count; i++) {
            for (let j = 0; j < size; j++) {
                array[i * size + j] = from[read](start + i * step + j * kind.BYTES_PER_ELEMENT, true);
            }
        }
        return { array, size };
    };

    // Pictures: decoded by the browser, then handed over as plain pixels
    const most = renderer?.capabilities.getMaxAnisotropy?.() ?? 1;
    const pictures = await Promise.all((gltf.images ?? []).map(async image => {
        const bitmap = await createImageBitmap(new Blob([piece(image.bufferView)], { type: image.mimeType }));
        const canvas = new OffscreenCanvas(bitmap.width, bitmap.height), pen = canvas.getContext('2d', { willReadFrequently: true });
        pen.drawImage(bitmap, 0, 0);
        bitmap.close();
        return { pixels: new Uint8Array(pen.getImageData(0, 0, canvas.width, canvas.height).data.buffer), width: canvas.width, height: canvas.height };
    }));
    const made = new Map();
    const texture = (use, colour) => {
        if (!use) {
            return null;
        }
        const key = use.index + (colour ? 'c' : 'd');
        if (!made.has(key)) {
            const picture = pictures[gltf.textures[use.index].source], t = new T.DataTexture(picture.pixels, picture.width, picture.height, T.RGBAFormat);
            t.colorSpace = colour ? T.SRGBColorSpace : T.NoColorSpace;
            t.wrapS = t.wrapT = T.RepeatWrapping;
            t.magFilter = T.LinearFilter;
            t.minFilter = T.LinearMipmapLinearFilter;
            t.generateMipmaps = true;
            t.anisotropy = Math.min(8, most);
            t.needsUpdate = true;
            made.set(key, t);
        }
        return made.get(key);
    };

    const materials = (gltf.materials ?? []).map(m => {
        const pbr = m.pbrMetallicRoughness ?? {}, rough = texture(pbr.metallicRoughnessTexture, false);
        const material = new T.MeshStandardMaterial({
            name: m.name, side: m.doubleSided ? T.DoubleSide : T.FrontSide,
            color: new T.Color(...(pbr.baseColorFactor ?? [1, 1, 1]).slice(0, 3)),
            metalness: pbr.metallicFactor ?? 1, roughness: pbr.roughnessFactor ?? 1,
            map: texture(pbr.baseColorTexture, true), normalMap: texture(m.normalTexture, false),
            roughnessMap: rough, metalnessMap: rough, aoMap: texture(m.occlusionTexture, false),
        });
        return material;
    });

    const shapes = (gltf.meshes ?? []).map(mesh => mesh.primitives.map(primitive => {
        const shape = new T.BufferGeometry();
        for (const [name, index] of Object.entries(primitive.attributes)) {
            if (NAMES[name]) {
                const { array, size } = values(index);
                shape.setAttribute(NAMES[name], new T.BufferAttribute(array, size));
            }
        }
        if (primitive.indices !== undefined) {
            shape.setIndex(new T.BufferAttribute(values(primitive.indices).array, 1));
        }
        shape.computeBoundingSphere();
        shape.computeBoundingBox();
        return { shape, material: materials[primitive.material] ?? new T.MeshStandardMaterial() };
    }));

    const joints = new Set((gltf.skins ?? []).flatMap(skin => skin.joints));
    const nodes = gltf.nodes.map((n, index) => {
        let node;
        if (n.mesh !== undefined) {
            const parts = shapes[n.mesh].map(({ shape, material }) => n.skin !== undefined ? new T.SkinnedMesh(shape, material) : new T.Mesh(shape, material));
            node = parts.length === 1 ? parts[0] : new T.Group().add(...parts);
        } else {
            node = joints.has(index) ? new T.Bone() : new T.Object3D();
        }
        node.name = n.name ?? '';
        if (n.matrix) {
            new T.Matrix4().fromArray(n.matrix).decompose(node.position, node.quaternion, node.scale);
        } else {
            node.position.fromArray(n.translation ?? [0, 0, 0]);
            node.quaternion.fromArray(n.rotation ?? [0, 0, 0, 1]);
            node.scale.fromArray(n.scale ?? [1, 1, 1]);
        }
        return node;
    });
    gltf.nodes.forEach((n, index) => (n.children ?? []).forEach(child => nodes[index].add(nodes[child])));
    const scene = new T.Group();
    for (const root of gltf.scenes[gltf.scene ?? 0].nodes) {
        scene.add(nodes[root]);
    }
    scene.updateMatrixWorld(true);

    gltf.nodes.forEach((n, index) => {
        if (n.skin === undefined || n.mesh === undefined) {
            return;
        }
        const skin = gltf.skins[n.skin], inverse = values(skin.inverseBindMatrices).array;
        const skeleton = new T.Skeleton(skin.joints.map(joint => nodes[joint]), skin.joints.map((_, i) => new T.Matrix4().fromArray(inverse, i * 16)));
        nodes[index].traverse(part => {
            if (part.isSkinnedMesh) {
                // The bones alone say where the points go: the part's own place doesn't count
                part.bind(skeleton, new T.Matrix4());
                // Its box is where the bones were when it was made
                part.frustumCulled = false;
            }
        });
    });

    return {
        scene, asset: gltf.asset ?? {},
        named: name => nodes.find(node => node.name === name) ?? null,
        dispose() {
            made.forEach(t => t.dispose());
            materials.forEach(m => m.dispose());
            shapes.flat().forEach(s => s.shape.dispose());
        },
    };
}

/** A plain room with soft lamps, for the reflections of metal. */
export function studio(renderer) {
    const room = new T.Scene(), box = new T.BoxGeometry();
    room.add(new T.Mesh(box, new T.MeshBasicMaterial({ color: '#34322c', side: T.BackSide })));
    room.children[0].scale.setScalar(12);
    for (const [power, x, y, z, w, h, d] of [[10, 0, 5.5, 0, 6, 0.1, 4], [7, 5.5, 1.5, 2, 0.1, 4, 3], [5, -5.5, 1, -2, 0.1, 5, 3], [4, 0, 1, 5.8, 5, 2, 0.1]]) {
        const lamp = new T.Mesh(box, new T.MeshBasicMaterial({ color: new T.Color(power, power * 0.95, power * 0.86) }));
        lamp.position.set(x, y, z);
        lamp.scale.set(w, h, d);
        room.add(lamp);
    }
    const maker = new T.PMREMGenerator(renderer), map = maker.fromScene(room, 0.04).texture;
    maker.dispose();
    return map;
}
