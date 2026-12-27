# Has the TotK 1.2.1 exe ask for actors: ActorMgr::requestCreateActorAsync (0x7100ab92cc) and requestCreateActorSync (0x71012a8b44), with PreActorMgr::createPreActor and what follows once the actor is made or is not (0x71010ef264, 0x71010ef37c).
# Made up are the queue, the units, the processes themselves and the files. Usage: requestreference.py <image> <infos.pickle of MSysROMSharp/tools/BancFiles> <out.gz> <cases> <seed>
import sys, os, struct, gzip, random, pickle, zlib
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import beginreference as BR
from beginreference import *

ASYNC, SYNC_, MADE_, NOT_MADE = (0x7100000000 + x for x in (0xab92cc, 0x12a8b44, 0x10ef264, 0x10ef37c))
QUEUE, ACQUIRE, CANCEL, MAKE_PROC, INIT_PROC, WAKE_UP, WAKE_UP2, VISIBLE = (0x7100000000 + x for x in (0xab9ebc, 0xaba3d0, 0xc52800, 0x7fd2c4, 0x7fd3d8, 0xaedc50, 0x1254254, 0x802df4))
LEFT_OUT = [0x7100000000 + x for x in (0x7b7070, 0x7b6f38, 0x770b8c, 0xabd714, 0xabc7e0, 0x84e9cc)]        # the files, what is said about an actor that nobody knows, and the parts of the overwrite parameters
G_ACTORS, G_RES, G_GAME, G_ACTOR_GUARD, G_PROCS = 0x710462e3f8, 0x710462eeb8, 0x7104631230, 0x710462e010, 0x710462ded8
F = lambda v: struct.unpack('<I', struct.pack('<f', v))[0]
def murmur(b):
    h = 0; n = len(b); m = n & ~3; M = 0xffffffff; k_ = lambda k: ((k * 0xcc9e2d51 & M) << 15 | (k * 0xcc9e2d51 & M) >> 17) * 0x1b873593 & M
    for i in range(0, m, 4): h ^= k_(int.from_bytes(b[i:i + 4], 'little')); h = ((h << 13 | h >> 19) & M) * 5 + 0xe6546b64 & M
    if n > m: h ^= k_(int.from_bytes(b[m:], 'little'))
    h ^= n; h ^= h >> 16; h = h * 0x85ebca6b & M; h ^= h >> 13; h = h * 0xc2b2ae35 & M; return h ^ h >> 16

class RequestExe(P.Exe):
    zero, put, table, text, cstr, i = (getattr(BeginExe, n) for n in ('zero', 'put', 'table', 'text', 'cstr', 'i'))
    def __init__(s, names):
        super().__init__(); u = s.u; s.pool0 = s.pool = 0x7700000000; u.mem_map(s.pool, 0x400000); u.mem_map(T, 0x1000); u.mem_write(T, RETURN * 0x400); s.x = lambda i: u.reg_read(X[i]); s.ret = lambda v=0: u.reg_write(X[0], v & 0xffffffffffffffff)
        def stub(a, f): u.mem_write(a, RETURN); u.hook_add(UC_HOOK_CODE, lambda *_: f(), begin=a, end=a)
        for a in LEFT_OUT: stub(a, s.ret)
        stub(QUEUE, s._queue); stub(ACQUIRE, s._acquire); stub(CANCEL, lambda: s.log.append('cancel')); stub(MAKE_PROC, s._make); stub(INIT_PROC, lambda: s.ret(s.x(0))); stub(WAKE_UP, lambda: (s.log.append('wake %x' % (s.x(1) & 0xffffffff)), s.ret(1))); stub(WAKE_UP2, lambda: (s.log.append('wake %x' % (1 << s.x(1))), s.ret(1))); stub(VISIBLE, lambda: s.log.append('visible')); [stub(0x7100000000 + a, lambda: s.w(s.x(0), s.q(s.x(1)))) for a in (0xabcc68, 0xabe73c)]
        u.hook_add(UC_HOOK_CODE, s._trap, begin=T, end=T + 0xfff); s.kinds = names; s.w(s.tls, s.table(0x800)); s.w(s.q(G_GAME), s.zero(0x400)); s.w(s.q(G_RES), s.zero(0x100)); s.w(s.q(G_PROCS), s.zero(0x600)); s.pool0 = s.pool; s.top = s.q(s.heap + 0x40); s.W(s.q(G_ACTOR_GUARD), 'B', 1)
    def W(s, a, f, *v): s.u.mem_write(a, struct.pack('<' + f, *v))
    def _trap(s, u, a, n, d):
        a -= T
        if a == 0: s.ret(s.x(0) if s.x(0) in s.is_actor else 0)          # is it an actor?
        elif a == 0x100 + 0x68: s.log.append('priority'); s.ret(s.priority)
        elif a == 0x200: s.asked += 1; s.ret(s.fills)
        else: s.ret(0)
    def _acquire(s): u = s.zero(0x30) if s.free else 0; s.w(s.x(0), u); s.ret(int(s.free))
    def note(s, r, base, kind):
        i = s.i; h = lambda o: s.hold.get(s.q(base + o), '-'); b = bytes(s.u.mem_read(base + 0x28, 6)); s.request = r
        s.log.append('request %s %d heap %x bytes %d %d%d parents %s%s%s maker %d set %s priority %d kind %s' % (s.cstr(s.q(base)), s.i(base + 8), s.q(base + 0x20), b[0], b[3], b[4], h(0x60), h(0x68), h(0x70), s.makers.get(s.q(base + 0x78), -1), '-' if not i(r + 0x134) else '%d' % struct.unpack('<i', s.u.mem_read(r + 0x130, 4))[0], struct.unpack('<i', s.u.mem_read(r + 0x13c, 4))[0], kind))
    def _queue(s): r = s.x(1); s.note(r, r + 0x18, s.x(2) & 0xffffffff); s.ret(int(s.room))
    def _make(s): r = s.x(1); s.note(r, r + 0x18, 'now'); s.made_now = True; s.finish(r); s.ret(s.actor if s.end == 2 else 0)
    def finish(s, r): s.later = (r + 0xf0, s.end)
    def case(s, k, r, out):
        u = s.u; W = s.W; u.mem_write(s.pool0, bytes(s.pool - s.pool0)); s.pool = s.pool0; s.w(s.heap + 0x40, s.top); s.request = 0; s.log = []; s.asked = 0; s.later = None; s.is_actor = {}; s.hold = {}
        # what the game knows of actors
        pick = [r.choice(s.kinds) for _ in range(3)]; n = len(pick); infos = s.zero(0xd8 * n); more = s.zero(0x40 * n); keys = s.zero(4 * 16); at = s.zero(2 * 16); known = 0x1234567; classes = []; heaps = []; called = []
        for i, v in enumerate(pick):
            o = infos + 0xd8 * i; cls = r.choice(['GameActor'] * 6 + ['Other']); as_ = '' if r.random() < .1 else v[1]; called.append(as_); size = r.choice([0, 0, 0x8000]); classes.append(cls); heaps.append(size); u.mem_write(o + 0x14, v[0].encode()); u.mem_write(o + 0x54, as_.encode()); W(o + 0x10, 'I', i); W(o + 0x94, 'Ii', known if cls == 'GameActor' else 77, v[3]); e = s.text(''); s.w(o + 0xa0, s.text(v[9]), e); W(o + 0xbc, 'II', v[4], v[8])
            row = s.zero(0x100); s.w(o + 0xc8, row); W(row + 0xb4, 'I', size); s.w(row + 0x60, s.text(v[9])); s.w(row + 0x80, s.text(v[10])); W(more + 0x40 * i + 0x3c, 'I', 0x100)
        for i, v in enumerate(pick):
            if v[0] in [w[0] for w in pick[:i]]: continue
            h = murmur(v[0].encode()); j = h % 16
            while s.i(keys + 4 * j): j = (j + 1) % 16
            W(keys + 4 * j, 'I', h); W(at + 2 * j, 'h', i)
        room = r.random() > .06; blocked = r.random() < .04; which = r.randrange(n); which = [v[0] for v in pick].index(pick[which][0]); info = infos + 0xd8 * which; v = pick[which]; name = '' if r.random() < .03 else v[0]
        pm = s.zero(0x300); s.w(s.q(G_PRE_MGR), pm); s.w(pm + 0x38, keys, at); W(pm + 0x48, 'II', n, 16); W(pm + 0x70, 'I', n); s.w(pm + 0x78, infos); W(pm + 0x80, 'I', n); s.w(pm + 0x88, more); W(pm + 0xa8, 'I', 4); sets = s.zero(0x68 * 4); s.w(pm + 0xb0, sets)
        node = s.zero(0x200); W(pm + 0xe8, 'i', 5); W(pm + 0x100, 'i', 6 if room else 5); s.w(pm + 0xf0, node); no = s.table(0x700); s.w(pm + 0x130, no); s.w(pm + 0x170, no); s.w(pm + 0x1b8, pm + 0x1b8, pm + 0x1b8)
        am = s.zero(0x200); s.w(s.q(G_ACTORS), am); s.w(am, s.put(struct.pack('<Q', s.table(0x100)))); f = s.zero(0x20); W(f + 0x10, 'I', known); s.w(f, 0x7100000001); s.w(am + 0x10, s.put(struct.pack('<Q', f))); W(am + 8, 'I', 1); s.w(am + 0x30, s.heap); W(am + 0x48, 'I', 0x20000); sw = r.choice([(1, 1), (1, 1), (0, 1), (1, 0)]); W(am + 0xe0, 'BB', sw[0], sw[1] | blocked << 1)
        # the PreActor that is handed in, or none
        kind = r.choice(['-', '-', '-', 'own', 'map', 'map']); p = 0; own = [r.getrandbits(1) for _ in range(2)]; flags = over = 0
        if kind != '-':
            p = s.zero(0x110); flags = 0x10 | own[0] << 6 | r.choice([0, 0, 0x4000000]) | r.choice([0, 0x40000]) | r.choice([0, 0x2000, 0x2800]) | (0x400000 if kind == 'own' else 0) | (r.getrandbits(32) & ~0x400000 if r.random() < .4 else 0); s.w(p + 0x18, info); W(p + 0x98, 'I', flags); W(p + 0xa4, 'i', -1 if kind == 'own' else 2); W(p + 0x40, '3f', 1, 2, 3); W(p + 0x4c, '9f', 1, 0, 0, 0, 1, 0, 0, 0, 1); W(p + 0x70, '3f', 1, 1, 1); W(p + 0x14, 'I', 0xffc00000); over = r.choice([0, 0, 7])
            if over: s.w(p + 0xd0, s.put(struct.pack('<Q', over)) | 1)
        # how it is asked for
        sync = r.random() < .4; q = r.random() > .12; a = 0; words = '-'; parents = ['-'] * 3
        if q:
            bits = r.randrange(8); m = [r.random() < .3 for _ in range(6)]; mk = r.randrange(4); parents = [r.choice(['-', '-', 'n', '0', '1', '1']) for _ in range(3)]; a = s.zero(0x100); place = [r.randrange(-50, 50) for _ in range(12)]
            W(a, '12f', *place); W(a + 0x30, '3f', 2, .5, 3); W(a + 0x90, 'B', bits); has = r.random() < .5; how = r.random() < .5
            iname = r.choice(['', '', 'Name1', 'N']); new = r.choice([0, 0, 3]); s.w(a + 0x40, s.text(iname)); s.w(a + 0x58 + 8 * r.randrange(2), s.put(struct.pack('<Q', new)) if new else 0); W(a + 0x48, '4B', m[0], m[1], m[2], m[3]); W(a + 0x4c, '4B', how, has, m[4], m[5]); W(a + 0x53, 'B', r.randrange(2)); s.w(a + 0x80, mk)
            for j, c in enumerate(parents):
                if c == '-': continue
                o = s.zero(0x700); s.w(o, s.table(0)); s.w(o + 0x1a8, s.zero(0x80)); s.is_actor[o] = 1; s.w(a + 0x68 + 8 * j, o); s.hold[o] = c
                if c != 'n': pp = s.zero(0x100); s.w(o + 0x370, pp); W(pp + 0x98, 'I', int(c) << 6)
            words = 'name=%s over=%d at=%s asleep=%d others=%d keeps=%d may=%d begins=%s placement=%s maker=%d' % (iname or '-', new, '%d:%s' % (bits, ','.join(map(str, place))), m[0], m[1], m[2], m[3], int(how) if has else '-', int(m[4]) if m[5] else '-', mk)
        s.makers = {j: j for j in range(4)}; s.free = r.random() > .1; handle = s.zero(0x10) if not sync and r.random() < .4 else 0; s.room = r.random() > .1; s.priority = r.randrange(-3, 9); s.fills = int(r.random() > .1); cb = s.put(struct.pack('<Q', s.table(0x200))) if r.random() < .5 else 0; s.end = r.choice([0, 1, 2, 2, 2]); queue = r.randrange(3)
        out.append('case %d %s %s class=%s as=%s heap=%x blocked=%d room=%d mgr=%d%d given=%s:%x:%d unit=%s queue=%d takes=%d priority=%d fills=%s end=%d parents=%s %s' % (k, 'now' if sync else 'later', name or '-', classes[which], called[which] or '-', heaps[which], blocked, room, sw[0], sw[1], kind, flags, over, '-' if not handle else 'yes' if s.free else 'none', queue, s.room, s.priority, '-' if not cb else s.fills, s.end, ''.join(parents), words))
        s.actor = s.zero(0x700); s.w(s.actor, s.table(0)); s.is_actor[s.actor] = 1; res = s.zero(8); W(res, 'I', 99); got = s.zero(8); nm = s.put(struct.pack('<Q', s.text(name)))
        if sync: s.call(SYNC_, am, nm, a, p, 0, cb, res)
        else: s.stack_call(ASYNC, (am, nm, a, handle, queue, p, 0, cb), (0, res, got))
        out.append('= gives %d' % s.i(res) + (' asked %d' % s.asked if cb else '')); s.show(out, pm, p or (node if s.i(pm + 0xe8) != 5 else 0), sets, 'then' if s.request else 'now')
        if s.request and not sync and s.room:
            log = s.log; s.log = []
            if s.end: s.call(MADE_, s.request + 0xf0, s.actor, int(s.end == 2))
            else: s.call(NOT_MADE, s.q(s.request + 0xf8))
            out.append('= actor %x %d' % (s.i(s.actor + 0x440) & 0x300, s.q(s.actor + 0x370) != 0)); s.show(out, pm, p or (node if s.i(pm + 0xe8) != 5 else 0), sets, 'end')
    def stack_call(s, f, regs, stack):
        u = s.u; sp = P.STACK + 0x1fe000; s.w(sp, *stack); [u.reg_write(X[i], v) for i, v in enumerate(regs)]; u.reg_write(UC_ARM64_REG_SP, sp); u.reg_write(UC_ARM64_REG_LR, P.RET); u.emu_start(f, P.RET)
    def show(s, out, pm, p, sets, what):
        out += ['- ' + x for x in s.log]; s.log = []; i = s.i
        d = bytes(s.u.mem_read(p + 0x40, 0x3c)) if p else b''
        out.append('. %s %s own %d set %d' % (what, 'none' if not p else 'flags %x judge %x ways %x at %08x name %s over %d' % (i(p + 0x98), i(p + 0x14), i(p + 0x94) & 7, zlib.crc32(d), s.cstr(s.q(p + 0xf8)) or '-' if s.q(p + 0xf8) else '-', s.q(s.q(p + 0xd0) & ~1) if s.q(p + 0xd0) else 0), i(pm + 0xe8) - 5, struct.unpack('<i', s.u.mem_read(sets + 0x68 * 2 + 0x18, 4))[0]))

if __name__ == '__main__':
    P.load_image(sys.argv[1]); d = pickle.load(open(sys.argv[2], 'rb')); n, seed = int(sys.argv[4]), int(sys.argv[5]); r = random.Random(seed); out = []; bad = 0
    by = {}; [by.setdefault((v[3], v[4] & 0x322000, v[8], bool(v[9]), bool(v[10])), []).append(v) for v in d.values() if len(v[0]) < 60]; e = RequestExe([v for l in by.values() for v in l[:6]])      # some of each kind
    for k in range(n):
        at = len(out)
        try: e.case(k, r, out)
        except Exception as x: bad += 1; print(k, x, 'at %x' % e.u.reg_read(UC_ARM64_REG_PC), e.why, out[at][:300] if len(out) > at else ''); del out[at:]
        if bad > 20: break
    with gzip.GzipFile(sys.argv[3], 'wb', 9, mtime=0) as z: z.write(('\n'.join(out) + '\n').encode())
    print(n - bad, 'cases,', bad, 'stopped')
