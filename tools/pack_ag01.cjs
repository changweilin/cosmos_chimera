// Run after sync_objects_release_glbs.py --tracks AG-01 --ag01-v13.
// npm install --prefix Logs/AG01/Lite meshoptimizer@0.22.0
// node tools/pack_ag01.cjs <flora_rocks> Logs/AG01/Lite/packed
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { MeshoptEncoder: encoder, MeshoptDecoder: decoder } =
    require(require.resolve('meshoptimizer', { paths: [__dirname, path.resolve(process.argv[3])] }));
const ext = 'EXT_meshopt_compression';

function u32(value) {
    const bytes = Buffer.alloc(4);
    bytes.writeUInt32LE(value);
    return bytes;
}

function pack(file) {
    assert.equal(file.toString('ascii', 0, 4), 'glTF');
    assert.equal(file.readUInt32LE(8), file.length);
    const end = 20 + file.readUInt32LE(12);
    const doc = JSON.parse(file.subarray(20, end));
    assert(doc.asset.generator.endsWith('AG-01 v13') && !doc.textures);
    const alreadyPacked = Array.isArray(doc.extensionsRequired) &&
        doc.extensionsRequired.length === 1 && doc.extensionsRequired[0] === ext;
    assert(!doc.extensionsRequired || alreadyPacked);
    assert(alreadyPacked ? doc.buffers.length === 2 : doc.buffers.length === 1);
    const bin = file.subarray(end + 8);
    const chunks = [];
    let offset = 0, decoded = 0;
    const views = [], accessors = [];
    function read(index) {
        const a = doc.accessors[index];
        const v = doc.bufferViews[a.bufferView];
        assert(!a.byteOffset && !v.byteStride && !a.sparse);
        const compressed = v.extensions && v.extensions[ext];
        if (compressed) {
            assert.equal(compressed.buffer, 0);
            const raw = Buffer.alloc(v.byteLength);
            decoder.decodeGltfBuffer(raw, compressed.count, compressed.byteStride,
                bin.subarray(compressed.byteOffset, compressed.byteOffset + compressed.byteLength),
                compressed.mode);
            return raw;
        }
        assert(!v.buffer);
        return bin.subarray(v.byteOffset, v.byteOffset + v.byteLength);
    }
    function encode(index, indices = false) {
        const a = doc.accessors[index];
        const raw = read(index);
        const stride = raw.length / a.count;
        assert(Number.isInteger(stride) && (indices ? stride === 2 || stride === 4 : stride % 4 === 0));
        // TRIANGLES can cyclically rotate corners. Accept it only on a byte-exact round trip.
        let best;
        for (const mode of indices ? ['TRIANGLES', 'INDICES'] : ['ATTRIBUTES']) {
            const data = encoder.encodeGltfBuffer(raw, a.count, stride, mode);
            const check = Buffer.alloc(raw.length);
            decoder.decodeGltfBuffer(check, a.count, stride, data, mode);
            if (check.equals(raw) && (!best || data.length < best.data.length)) best = { mode, data };
        }
        assert(best, 'meshopt round trip failed');
        const { mode, data } = best;
        const compressed = { buffer: 0, byteOffset: offset, byteLength: data.length,
            byteStride: stride, count: a.count, mode };
        views.push({ buffer: 1, byteOffset: decoded, byteLength: raw.length,
            target: indices ? 34963 : 34962, extensions: { [ext]: compressed } });
        decoded += Math.ceil(raw.length / 4) * 4;
        const padding = Buffer.alloc((-data.length) & 3);
        chunks.push(data, padding);
        offset += data.length + padding.length;
        return accessors.push({ ...a, bufferView: views.length - 1 }) - 1;
    }
    for (const mesh of doc.meshes) for (const p of mesh.primitives) {
        const attrs = p.attributes;
        if (attrs.TEXCOORD_3 != null && !read(attrs.TEXCOORD_3).some(Boolean)
            && !read(attrs.TEXCOORD_2).some(Boolean)) {
            delete attrs.TEXCOORD_2;
            delete attrs.TEXCOORD_3;
        }
        if (attrs.TEXCOORD_3 != null) {
            // The untextured crown's UV0 is a quantized copy of the blade profile.
            assert.equal(doc.materials[p.material].name, 'ToonScenery_Canopy');
            assert(!read(attrs.TEXCOORD_2).some(Boolean));
            const uv = read(attrs.TEXCOORD_0), leaf = read(attrs.TEXCOORD_3);
            assert.equal(uv.length * 2, leaf.length);
            for (let i = 0; i < leaf.length / 8; ++i) {
                assert.equal(uv.readUInt16LE(i * 4), Math.round((leaf.readFloatLE(i * 8) + 0.5) * 65535));
                assert.equal(uv.readUInt16LE(i * 4 + 2), Math.round((leaf.readFloatLE(i * 8 + 4) - 1) * 65535));
            }
            attrs.TEXCOORD_0 = attrs.TEXCOORD_3;
            delete attrs.TEXCOORD_2;
            delete attrs.TEXCOORD_3;
        }
        // Non-crown AG-01 primitives: rocks never use UVs; trunks/crops store wind in TEXCOORD_0 so glTFast keeps it sequential.
        const matName = doc.materials[p.material].name;
        if (matName === 'ToonScenery_Rock_Triplanar') {
            delete attrs.TEXCOORD_0;
            delete attrs.TEXCOORD_1;
        } else if (matName !== 'ToonScenery_Canopy' && attrs.TEXCOORD_1 != null) {
            attrs.TEXCOORD_0 = attrs.TEXCOORD_1;
            delete attrs.TEXCOORD_1;
        }
        for (const key of Object.keys(attrs)) attrs[key] = encode(attrs[key]);
        p.indices = encode(p.indices, true);
    }
    doc.bufferViews = views;
    doc.accessors = accessors;
    doc.extensionsUsed = doc.extensionsRequired = [ext];
    doc.buffers = [{ byteLength: offset }, { byteLength: decoded, extensions: { [ext]: { fallback: true } } }];
    const json = Buffer.from(JSON.stringify(doc));
    const header = Buffer.concat([json, Buffer.alloc((-json.length) & 3, 32)]);
    return Buffer.concat([file.subarray(0, 8), u32(28 + header.length + offset),
        u32(header.length), Buffer.from('JSON'), header, u32(offset), Buffer.from('BIN\0'), ...chunks]);
}

async function main(source, output) {
    await Promise.all([encoder.ready, decoder.ready]);
    const files = ['modules', 'samples'].flatMap(dir => fs.readdirSync(path.join(source, dir))
        .filter(name => name.endsWith('.glb')).map(name => path.join(dir, name)));
    assert.equal(files.length, 34);
    assert(!fs.existsSync(output), 'Choose a new output directory to preserve earlier builds');
    for (const name of files) {
        const original = fs.readFileSync(path.join(source, name));
        const packed = pack(original);
        const dest = path.join(output, name);
        fs.mkdirSync(path.dirname(dest), { recursive: true });
        fs.writeFileSync(dest, packed, { flag: 'wx' });
        console.log(name, original.length, packed.length);
    }
}
main(...process.argv.slice(2));
