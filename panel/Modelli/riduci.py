"""Makes the panel's copy of the reloading workbench from the author's file.

The original ("Ammo Reloading Workbench" by HippoStance, CC BY 4.0) is 38 MB, nearly all pictures: this keeps every part and
bone, drops what the panel doesn't draw (tangents, second and third texture coordinates) and saves the pictures smaller, as JPEG.

    python3 riduci.py ammo_reloading_workbench.glb banco-ricarica.glb
"""
import io, json, struct, sys
from PIL import Image

SIDE = 2048
SIZES = {5120: 1, 5121: 1, 5122: 2, 5123: 2, 5125: 4, 5126: 4}
COUNTS = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}
KEPT = ('POSITION', 'NORMAL', 'TEXCOORD_0', 'JOINTS_0', 'WEIGHTS_0')

source, target = sys.argv[1], sys.argv[2]
with open(source, 'rb') as file:
    file.read(12)
    length, _ = struct.unpack('<I4s', file.read(8))
    gltf = json.loads(file.read(length))
    length, _ = struct.unpack('<I4s', file.read(8))
    data = file.read(length)

out, views = bytearray(), []

def add(piece):
    while len(out) % 4:
        out.append(0)
    views.append({'buffer': 0, 'byteOffset': len(out), 'byteLength': len(piece)})
    out.extend(piece)
    return len(views) - 1

def packed(accessor):
    """The accessor's values, one after the other with nothing between."""
    view = gltf['bufferViews'][accessor['bufferView']]
    size = SIZES[accessor['componentType']] * COUNTS[accessor['type']]
    start = view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
    stride = view.get('byteStride', size)
    if stride == size:
        return data[start:start + size * accessor['count']]
    return b''.join(data[start + i * stride:start + i * stride + size] for i in range(accessor['count']))

for mesh in gltf['meshes']:
    for primitive in mesh['primitives']:
        primitive['attributes'] = {name: index for name, index in primitive['attributes'].items() if name in KEPT}

used = sorted({index for mesh in gltf['meshes'] for primitive in mesh['primitives'] for index in [*primitive['attributes'].values(), primitive['indices']]}
              | {skin['inverseBindMatrices'] for skin in gltf.get('skins', [])})
moved = {}
accessors = []
for index in used:
    accessor = dict(gltf['accessors'][index])
    accessor['bufferView'] = add(packed(accessor))
    accessor.pop('byteOffset', None)
    moved[index] = len(accessors)
    accessors.append(accessor)

for mesh in gltf['meshes']:
    for primitive in mesh['primitives']:
        primitive['attributes'] = {name: moved[index] for name, index in primitive['attributes'].items()}
        primitive['indices'] = moved[primitive['indices']]
for skin in gltf.get('skins', []):
    skin['inverseBindMatrices'] = moved[skin['inverseBindMatrices']]

normals = {material['normalTexture']['index'] for material in gltf['materials'] if 'normalTexture' in material}
for number, image in enumerate(gltf['images']):
    view = gltf['bufferViews'][image['bufferView']]
    picture = Image.open(io.BytesIO(data[view.get('byteOffset', 0):view.get('byteOffset', 0) + view['byteLength']])).convert('RGB')
    if max(picture.size) > SIDE:
        picture = picture.resize((SIDE, SIDE), Image.LANCZOS)
    saved = io.BytesIO()
    texture = next(i for i, t in enumerate(gltf['textures']) if t['source'] == number)
    picture.save(saved, 'JPEG', quality=92 if texture in normals else 86, subsampling=0 if texture in normals else 2)
    image['bufferView'] = add(saved.getvalue())
    image['mimeType'] = 'image/jpeg'

gltf['accessors'], gltf['bufferViews'] = accessors, views
gltf['buffers'] = [{'byteLength': len(out)}]
gltf['asset']['extras']['changes'] = 'Pictures made smaller and saved as JPEG, unused vertex data removed, for the Pobratym panel.'
text = json.dumps(gltf, separators=(',', ':')).encode()
text += b' ' * (-len(text) % 4)
out.extend(b'\0' * (-len(out) % 4))
with open(target, 'wb') as file:
    file.write(struct.pack('<4sII', b'glTF', 2, 28 + len(text) + len(out)))
    file.write(struct.pack('<I4s', len(text), b'JSON') + text)
    file.write(struct.pack('<I4s', len(out), b'BIN\0') + out)
