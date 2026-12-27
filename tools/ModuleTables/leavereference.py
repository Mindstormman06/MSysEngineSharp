# What the TotK 1.2.1 exe does with one actor when the player goes from the ground into the depths or back (0x710195d2d4 and scene::GetActorUnloadAction, 0x7101958704), for tools/MSysEngineSharp.Verify --maps.
# What components and managers say about the actor is made up. Also writes which tag the exe means where the library has its name.
# usage: leavereference.py <main121> <romfs> <output .txt.gz> <cases> <seed>
import gzip, math, os, random, struct, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'BancFiles'))
import infoexe as I
from infoexe import P
from unicorn import UC_HOOK_CODE
from unicorn.arm64_const import *
LEAVE, TAGS = 0x710195d2d4, 0x710462ec28
# the tags whose names the library uses, by their place in the exe's table of numbers
NAMED = {0x44: 'IsCopyPresenceAtTakeOverPreActor', 0x130: 'DeleteAfterClearedSageOfFire', 0x5c: 'MergedActorUnifiedPrefab', 0x118: 'LargeDungeonFrame', 0xa0: 'TreasureBox'}
ANSWERS = {'stays': 0x7101958968, 'golem': 0x7101958988, 'offUp': 0x7101958a7c, 'offDown': 0x7101958aa0, 'shot': 0x71009ee828, 'held': 0x710156b3b4, 'equipment': 0x7101958ac4, 'outside': 0x710163d248, 'ridden': 0x7101958c0c,
    'follower': 0x7100aded44, 'tag': 0x7100cbf990, 'home': 0x7101958c14, 'deleting': 0x71011f0868}
PUSH = {29: 0x7101411628, 30: 0x7101411660, 31: 0x7101411698}; PLACE, REFERENCE, SLEEP, DELETE, NOTHING = 0x7100cbf87c, 0x7100753530, 0x710069080c, 0x7101180fdc, 0x71014e1484
P.load_image(sys.argv[1]); tables = I.Romfs(sys.argv[2]).tables(); e = I.Tables(*tables); u = e.u; reg = lambda n: u.reg_read(P.X[n]); ret = P.code(0xd65f03c0); v = {}; did = []
def on(a, f): u.mem_write(a, ret); u.hook_add(UC_HOOK_CODE, lambda *_: f(), begin=a, end=a)
for n, a in ANSWERS.items(): on(a, lambda n=n: u.reg_write(P.X[0], v[n]))
def push(bit): did.append('push%d' % bit) if v['push'] else None; u.reg_write(P.X[0], v['push'])
for b, a in PUSH.items(): on(a, lambda b=b: push(b))
on(PLACE, lambda: u.reg_write(P.X[0], v['kind'])); on(NOTHING, lambda: None); on(REFERENCE, lambda: (e.w(reg(8), v['actor']), u.mem_write(reg(8) + 8, b'\0'))); on(SLEEP, lambda: did.append('sleep%d' % (reg(1) & 0xffffffff))); on(DELETE, lambda: did.append('delete%d' % (reg(1) & 0xffffffff))); u.ctl_flush_tb()
zero = lambda n: e.put(bytes(n)); actor, pre, comps, ctx, link, some = zero(0x800), zero(0x100), zero(0x600), zero(0x40), zero(0x40), zero(0x40); v['actor'] = actor; e.w(actor + 0x228, comps); e.w(actor + 0x370, pre)
out = []
# the names of the tags: the list in the table is sorted by name, and the numbers count its entries
tag = u.mem_read(e.q(TAGS), 0x200); d = tables[0]; w = lambda o: struct.unpack_from('<I', d, o)[0]; text = lambda t, i: d[t + w(t + 4 + 4 * i):d.index(b'\0', t + w(t + 4 + 4 * i))].decode(); root = w(12); keys, strs = w(4), w(8)
for i in range(w(root) >> 8):
    if text(keys, w(root + 4 + 8 * i) & 0xffffff) == 'TagList': at = w(root + 8 + 8 * i); n = w(at) >> 8; first = at + 4 + (n + 3 & ~3); LIST = [text(strs, w(first + 4 * k)) for k in range(n)]
for o, name in NAMED.items(): got = LIST[struct.unpack_from('<i', tag, o)[0]]; print('%x' % o, got, '' if got == name else 'THE LIBRARY HAS %s' % name)
g = random.Random(int(sys.argv[5]))
for _ in range(int(sys.argv[4])):
    rare = g.choice((0.03, 0.12, 0.4)); r = lambda: int(g.random() < rare)
    for n in ANSWERS: v[n] = r()
    v.update(deleting=0, push=int(g.random() < 0.6), kind=1 if r() else 7, down=g.randint(0, 1), dynamic=int(g.random() < 0.3), keeps=r(), b13=r(), b14=r(), b17=r(), c17=r(), c43=r(), c54=r(), c128=int(g.random() < 0.5), c146=r(), made=int(g.random() < 0.9), group=r(), nohome=0)
    base = None if g.random() < 0.2 else [g.uniform(-3000, 3000) for _ in range(3)]; q = base or [1.0, 2.0, 3.0]; dist = g.choice((0.5, 1.3, 1.5, 5, 9.99, 10.01, 60)); a = [g.gauss(0, 1) for _ in range(3)]; k = dist / math.sqrt(sum(x * x for x in a)); at = [x + y * k for x, y in zip(q, a)]
    fl = 0x20 * v['keeps'] | 0x400000 * v['dynamic'] | 0x10 * v['made']; jd = v['b13'] << 13 | v['b14'] << 14 | v['b17'] << 17
    if not v['c17']: v['held'] = 0
    f = lambda L: b''.join(struct.pack('<f', x) for x in L); u.mem_write(comps, bytes(0x600)); [e.w(comps + 8 * c, some) for c in (17, 43, 54, 128, 146) if v['c%d' % c]]; e.w(some + 0x440, 0); u.mem_write(actor + 0x2b4, f(at))
    u.mem_write(pre, bytes(0x100)); u.mem_write(pre + 0x98, struct.pack('<I', fl)); u.mem_write(pre + 0x14, struct.pack('<I', jd)); e.w(pre + 0xe0, some if v['group'] else 0); u.mem_write(actor + 0x440, bytes(4))
    u.mem_write(ctx, bytes(0x40)); u.mem_write(ctx, bytes([v['down']])); e.w(ctx + 0x40 - 0x38, some); e.w(ctx + 0x10, some); u.mem_write(ctx + 0x18, f(base) if base else struct.pack('<3f', *[math.nan] * 3)); did.clear(); e.call(LEAVE, ctx, link)
    if struct.unpack('<I', u.mem_read(actor + 0x440, 4))[0] >> 27 & 1: did.append('mark')
    rule = v['stays'] | v['golem'] << 1 | v['shot'] << 2 | v['held'] << 3 | v['equipment'] << 4 | (v['outside'] | v['ridden']) << 5 | v['follower'] << 6; hx = lambda L: ','.join(b.hex() for b in (struct.pack('>f', x) for x in L)) if L else '-'
    out.append(' '.join(map(str, (v['down'], rule, '%x' % fl, '%x' % jd, v['kind'], v['offUp'], v['offDown'], '%d' % (v['c43'] | v['c54'] << 1 | v['c128'] << 2 | v['c146'] << 3), v['group'], v['tag'], v['home'], v['push'], hx(base), hx(at), '+'.join(did) or '-'))))
with gzip.GzipFile(sys.argv[3], 'wb', 9, mtime=0) as f: f.write('\n'.join(out).encode() + b'\n')
import collections; print(len(out), 'cases', dict(collections.Counter(x.split()[-1] for x in out)))
