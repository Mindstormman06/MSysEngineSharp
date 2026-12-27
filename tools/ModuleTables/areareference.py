# Makes the reference for the check of the places that the game data knows of: made-up entries of a staticgamedataarea file, and which points the TotK 1.2.1 exe takes as inside of them (BancBasedResourceMgr::checkValidPos).
# Usage: python areareference.py <image prefix> <documents.pkl of ../../../MSysROMSharp/tools/ParamSchema/collect.py> <romfs> <out.gz> [cases] [seed]
import sys, gzip, random, struct, math
import mapreference as R, mapexe as M
fb = M.fb
def entry(g):      # one dictionary, as a file of its own
    keys = [b'FlagName', b'Rot', b'Scale', b'Shape', b'Trans']; b = bytearray(16); shape = g.choice((0, 0, 1, 1, 2, 2, 2, 3, -1)); at = [g.uniform(-5000, 5000) for _ in range(3)]; size = [g.choice((g.uniform(0, 3), g.uniform(1, 800), -5.0)) if g.random() < 0.1 else g.uniform(1, 800) for _ in range(3)]
    rot = [g.choice((0, 0, g.uniform(-3.2, 3.2), g.uniform(-3.2, 3.2), math.pi / 2)) for _ in range(3)]; gone = {g.choice(keys)} if g.random() < 0.15 else set(); odd = g.random() < 0.05
    def table(names):
        o = len(b); b.extend(struct.pack('<I', 0xc2 | len(names) << 8)); p = 4 * len(names) + 8; t = b''
        for n in names: b.extend(struct.pack('<I', p + len(t))); t += n + b'\0'
        b.extend(struct.pack('<I', p + len(t)) + t); b.extend(b'\0' * (-len(b) % 4)); return o
    ko, so = table(keys), table([b'Some']); fields = [(k, i) for i, k in enumerate(keys) if k not in gone]; root = len(b); b.extend(struct.pack('<I', 0xc1 | len(fields) << 8) + b'\0' * 8 * len(fields))
    def floats(v):
        o = len(b); n = 3 if not odd or g.random() < 0.5 else 2; ty = [0xd2 if not odd or g.random() < 0.8 else 0xd1 for _ in range(n)]; b.extend(struct.pack('<I', 0xc0 | n << 8) + bytes(ty)); b.extend(b'\0' * (-len(b) % 4)); b.extend(struct.pack('<%df' % n, *v[:n])); return o
    for j, (k, i) in enumerate(fields):
        ty, v = (0xa0, 0) if k == b'FlagName' else (0xd1 if g.random() < 0.97 else 0xd9, shape & 0xffffffff) if k == b'Shape' else (0xc0, floats({b'Rot': rot, b'Scale': size, b'Trans': at}[k])); struct.pack_into('<II', b, root + 4 + 8 * j, i | ty << 24, v)
    struct.pack_into('<2sHIII', b, 0, b'YB', 7, ko, so, root); return bytes(b), shape, at, size, rot
def point(g, shape, at, size, rot):       # mostly near the edge
    near = lambda v: v * g.choice((1, 1, 1 + g.gauss(0, 1e-6), 1 + g.gauss(0, 1e-3), g.uniform(-1.5, 1.5)))
    if shape == 1: v = [g.gauss(0, 1) for _ in range(3)]; k = near(size[0]) / math.hypot(*v); q = [x * k for x in v]
    elif shape == 2: a = g.uniform(0, 6.2832); k = g.choice((near(size[0]), g.uniform(0, size[0]))); q = [k * math.cos(a), g.choice((near(0.001), near(2 * size[1]), g.uniform(-0.2, 2.2) * size[1])), k * math.sin(a)]
    else: q = [x / 2 * g.uniform(-1, 1) for x in size]; j = g.randrange(3); q[j] = near(size[j] / 2) * g.choice((-1, 1))
    x, y, z = q; sx, cx, sy, cy, sz, cz = (f(v) for v in rot for f in (math.sin, math.cos)); y, z = y * cx - z * sx, y * sx + z * cx; x, z = x * cy + z * sy, z * cy - x * sy; x, y = x * cz - y * sz, x * sz + y * cz
    return [p + q for p, q in zip(at, (x, y, z))] if g.random() < 0.97 else [g.choice((math.nan, math.inf, 1e-41, 0.0)) for _ in range(3)]
if __name__ == '__main__':
    prefix, docs, romfs, out = sys.argv[1:5]; n, seed = (int(sys.argv[k]) if len(sys.argv) > k else d for k, d in ((5, 4000), (6, 1))); g = random.Random(seed); R.begin(prefix, docs, romfs); r = R.E.r; hits = 0
    with gzip.GzipFile(out, 'wb', 9, mtime=0) as f:
        for _ in range(n):
            if not r.room(): r.reset()
            b, *how = entry(g); root = struct.unpack_from('<I', b, 12)[0]; it = r.put(struct.pack('<QIB', r.put(b), root, b[root])); a = r.put(b'\0' * 16); said = []
            for _ in range(8): p = [struct.unpack('<f', struct.pack('<f', x))[0] for x in point(g, *how)]; r.u.mem_write(a, struct.pack('<3f', *p)); v = r.call(M.A(0xb20b58), a, it, a) & 1; hits += v; said.append('%s=%d' % (M.hx(*p), v))
            f.write(('%s\t%s\n' % (b.hex(), ','.join(said))).encode())
    print(n, 'places,', hits, 'of', 8 * n, 'inside')
