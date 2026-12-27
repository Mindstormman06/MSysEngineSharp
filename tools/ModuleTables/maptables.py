# Asks the TotK 1.2.1 exe for its own numbers of each way into the depths and each island (the small functions that BancLoadMgr uses), for tools/MSysEngineSharp.Verify --maps.
# usage: maptables.py <main121> <output .txt.gz>
import gzip, math, os, random, struct, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema'))
import ppexe as P
from unicorn.arm64_const import *
PLAIN = (('Slope', 0x710195c0d0), ('View', 0x710195c150), ('Width', 0x7101956330)); HEIGHT = (('Floor', 0x71019563c0), ('MistHeight', 0x7101956480)); MARGIN = 0x7101958470
# for the islands whose number depends on the place: the middle of each part and how far it reaches, squared
PARTS = {0x1e: [(600, 3500, 360000)], 0x31: [(1850, 2890, 160000), (3350, 2500, 4900), (2950, 2300, 90000), (2855, 3425, 48400)], 0x36: [(3760, -1700, 122500)], 0x38: [(3315, -495, 62500), (3000, -1150, 360000)]}
P.load_image(sys.argv[1]); e = P.Exe(); g = random.Random(1); out = []; S = (UC_ARM64_REG_S0, UC_ARM64_REG_S1); bits = lambda v: struct.unpack('<I', struct.pack('<f', v))[0]
def ask(name, f, i, *v):
    v = [bits(x) for x in v]; [e.u.reg_write(r, x) for r, x in zip(S, v)]; e.call(f, i); out.append(' '.join([name, str(i - (i >> 31 << 32)), *['%08x' % x for x in v], '%08x' % (e.u.reg_read(UC_ARM64_REG_S0) & 0xffffffff)]))
for i in range(-1, 64): [ask(n, f, i & 0xffffffff) for n, f in PLAIN]; [ask(n, f, i & 0xffffffff, x) for n, f in HEIGHT for x in (0, -123.45, g.uniform(-900, 900))]
for i in range(-1, 80):
    P0 = [(0, 0)] + [(g.uniform(-5000, 5000), g.uniform(-4000, 4000)) for _ in range(3)]
    for x, z, r2 in PARTS.get(i, ()):
        for k in range(400): a = k * math.pi / 200; r = math.sqrt(r2) + g.choice((-1, 1)) * g.choice((0.01, 0.3, 1, 20)); P0.append((x + r * math.cos(a), z + r * math.sin(a)))
    for x, z in P0: ask('Margin', MARGIN, i & 0xffffffff, x, z)
with gzip.GzipFile(sys.argv[2], 'wb', 9, mtime=0) as f: f.write('\n'.join(out).encode() + b'\n')
print(len(out), 'answers')
