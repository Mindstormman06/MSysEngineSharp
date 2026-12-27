# Runs the placement of the TotK 1.2.1 exe under Unicorn: engine::actor::PlacementMgr with its traverser and the work of its thread, the sets of the PreActorMgr
# with what makes, enables and deletes there, and the ActorAIGroupMgr with its groups.
# Made up are what surrounds it: what the game answers (the presence judge), the renderer, the PreActors and what is in them, the actors (only the fields that are read),
# and what an AI group does when it calculates. Asking for an actor is recorded, and the case says when it is there.
from actorexe import *

PLACEMENT_CTOR, PLACEMENT_INIT, THREAD_CTOR, SET_AFFINITY, THREAD_MAIN, THREAD_SLEEP = 0x7101167270, 0x7101167360, 0x7100eb2d04, 0x7100d7427c, 0x71008c38f0, 0x710095fb40
AROUND, SET_FORBID, RESET_FORBID, REGISTER, RESET_FOUND, ADD_CALLBACK = 0x7100b237cc, 0x7101959754, 0x7101156b98, 0x7100b92220, 0x71008cb504, 0x7100bcb36c
AI_CTOR, AI_INIT, AI_PREPARE, AI_INVOKE, AI_CALC, AI_REQUEST, AI_TABLE = 0x710116ff20, 0x71011701e8, 0x7100a8685c, 0x7100a8964c, 0x71007d35b0, 0x7100a1c1cc, 0x71045fd638
TAKE, REQUEST_DELETE, FINISH_DELETE, INVALIDATE = 0x7100b907f0, 0x7101156f34, 0x71008cb328, 0x7101956f4c
TURN, REMAKE, TRY_ENABLE, SET_ALLOWED, END_TOGETHER, FORBID_TURN, ALLOW_TURN = 0x7101959a78, 0x71012acebc, 0x7101248628, 0x71014065ac, 0x7101208054, 0x71019597e8, 0x7101955c40
REQUEST_ACTOR, WAKE, PRESENCE, STATUS, PROCESS, READY, VISIBILITY = 0x7100ab92cc, 0x7100aedc50, 0x71007ecfd0, 0x7100a891ac, 0x71008c6460, 0x71008cb658, 0x7100802df4
OFF, ON, NAV, SHARE, SHARE_DEBUG, SHARE_OTHER = 0x7100751284, 0x710245a1b0, 0x710078a228, 0x7100c11eb4, 0x710122e6b0, 0x7100c11eb0
DISABLE = 0x7100936ebc
LEAVES_MAP, PRESENCE_CLASS, TAKEN_OVER, WATER = 0x7101406cf8, 0x7101407370, 0x7101407404, 0x710075135c
G_COLLISION, G_NAV, G_XLINK = 0x710462e038, 0x710462df30, 0x7104634d28
QT = 0x7b00000000       # traps of this file, 0x200 for each kind of object
KINDS = ('judge', 'places', 'thread', 'callback', 'emptying', 'before', 'presence', 'group', 'made')
INFO_KINDS = (1, 1, 1, 1)
def murmur3(b):
    rot = lambda k: (k * 0xcc9e2d51 & 0xffffffff) << 15 & 0xffffffff | (k * 0xcc9e2d51 & 0xffffffff) >> 17
    h = 0; n = len(b); m = n & ~3
    for k in struct.unpack('<%dI' % (m // 4), b[:m]): h ^= rot(k) * 0x1b873593 & 0xffffffff; h = ((h << 13 | h >> 19) & 0xffffffff) * 5 + 0xe6546b64 & 0xffffffff
    h ^= (rot(int.from_bytes(b[m:], 'little')) * 0x1b873593 & 0xffffffff) ^ n; h = (h ^ h >> 16) * 0x85ebca6b & 0xffffffff; h = (h ^ h >> 13) * 0xc2b2ae35 & 0xffffffff; return h ^ h >> 16

class PlacementExe(ActorExe):
    LEFT_OUT = (); careful = False        # careful: slow, but ends what goes on forever
    ready = False
    def hook(s, a, f): return super().hook(a, f) if s.ready or a not in (DISABLE, VISIBILITY, *UPDATE_USER_STATE) else None        # here the real one runs
    def run(s):
        real = {a: bytes(P.img[a - BASE:a - BASE + 4]) for a in (DISABLE, *UPDATE_USER_STATE)}; super().run(); s.ready = True; u = s.u; [u.mem_write(a, d) for a, d in real.items()]; u.mem_map(QT, 0x10000); u.mem_write(QT, RETURN * 0x4000); u.hook_add(UC_HOOK_CODE, s._qtrap, begin=QT, end=QT + 0xffff)
        def stub(a, f): u.mem_write(a, RETURN); s.hook(a, f)
        no = lambda a: s.pno.get(a, '?')
        stub(THREAD_CTOR, lambda: s.w(s.x(0), s._qt('thread'))); stub(SET_AFFINITY, lambda: None); stub(THREAD_SLEEP, lambda: None)
        stub(REQUEST_ACTOR, s._request); stub(WAKE, lambda: s.log('wake', s.ano[s.x(0)], s.x(1) & 0xffffffff)); stub(PRESENCE, lambda: s.log('presence', s.d(s.x(0) + 0xc)))
        stub(STATUS, lambda: s._say('status', (lambda d: 0 if d < 5 else 3 if d < 8 else 1)(s.answer()))); stub(PROCESS, lambda: s._say('process', int(s.answer() < 8))); stub(READY, lambda: s._say('ready', int(s.answer() < 7)))
        stub(WATER, lambda: s.log('collision', s.x(1), s.x(2) & 1)); stub(PRESENCE_CLASS, lambda: None); stub(TAKEN_OVER, lambda: s.log('takenOver', s.presence[s.x(0)]))
        stub(VISIBILITY, lambda: s.log('visibility', no(s.x(1)))); stub(SHARE, lambda: s.log('share', s.shared[s.x(0)])); stub(SHARE_DEBUG, lambda: None); stub(SHARE_OTHER, lambda: None)
        stub(OFF, lambda: s.log('collision', s.x(2), 0)); stub(ON, lambda: s.log('collision', s.x(1), 1)); stub(NAV, lambda: s.log('nav', s.q(s.x(1)), s.x(2) & 1)); u.ctl_flush_tb()
        for g in (G_COLLISION, G_NAV, G_XLINK): s.cells[g] = s.q(g)
        s.mark = s.pool, s.q(s.heap + 0x40); return s
    def _qt(s, kind): return (lambda t: (s.w(t, *[QT + KINDS.index(kind) * 0x200 + 8 * i for i in range(0x40)]), t)[1])(s.zero(0x200))
    def _obj(s, kind, n=0x40): o = s.zero(n); s.w(o, s._qt(kind)); return o
    def _say(s, n, v): s.log(n, v); s.ret(v)
    def _request(s):
        p, a = s.x(5), s.x(2); d = s.answer(); v = int(d < 9); s.log('create', s.pno[p], s.b(a + 0x48), s.b(a + 0x4b), s.b(a + 0x4c), s.x(4) & 0xffffffff, v); s.ret(v)
    def call(s, f, *a):
        if not s.careful: return super().call(f, *a)
        own = s.u.emu_start
        def start(b, e):
            own(b, e, timeout=4000000)
            if s.u.reg_read(UC_ARM64_REG_PC) != e: raise Exception('it goes on forever at %x' % (s.u.reg_read(UC_ARM64_REG_PC) & ~0xff))
        s.u.emu_start = start
        try: return super().call(f, *a)
        finally: del s.u.emu_start
    def b(s, a): return s.u.mem_read(a, 1)[0]
    def d(s, a): return struct.unpack('<I', s.u.mem_read(a, 4))[0]
    def _message(s):
        super()._message()
        if s.trace and s.trace[-1].startswith('post'): s.trace.pop()
    def _qtrap(s, u, a, z, ud):
        a -= QT; kind, k = KINDS[a >> 9], a & 0x1ff; no = s.pno.get
        if kind == 'judge':
            if k == 0x20: s.log('starts')
            elif k == 0x28: s.log('ends')
            elif k == 0x30: d = s.answer(); v = 0 if d < 7 else 1 if d == 7 else 2; s.log('state', no(s.x(1)), s.x(2) & 0xffffffff, v); s.ret(v)
            elif k == 0x58: u.reg_write(S0, struct.unpack('<I', struct.pack('<f', s.radius[s.x(1)]))[0])
            elif k == 0x90: s.ret(s.places_object)
            else: n = {0x48: 'shows', 0x60: 'wanted', 0x88: 'comes'}[k]; d = s.answer(); v = int(d >= 8 if k == 0x88 else d < 8); s.log(n, no(s.x(1)), v); s.ret(v)
        elif kind == 'places':
            if k == 0x40: s.ret(len(s.places_at)); return
            if k != 0x38: raise Exception('places %x' % k)
            p = s.places_at[s.x(2) & 0xffffffff]; s.ret(int(p is not None))
            if p: u.mem_write(s.x(1), struct.pack('<3f', *p))
        elif kind == 'thread':
            if k == 0x18 and s.x(1) != 0x696e6974: s.mail.append(s.x(1)); s.ret(1)
        elif kind == 'callback': s.log({0x10: 'searched', 0x18: 'forgotten'}[k])
        elif kind == 'emptying':
            l = s.x(1); i = next((i for i, q in enumerate(s.sets) if s.q(q + 8) == s.q(l + 8)), None)
            if i is None: return        # a single one, away from the map
            s.log('emptying', i, s.i(l)); e = s.q(s.ai_mgr + 8) + 0x20 * i; s.w(e, s.q(e) & ~0xffffffff); u.mem_write(e + 0x10, struct.pack('<Ii', 0, -1))
        elif kind == 'made': pass
        elif kind == 'before':
            if k == 8: s.ret(int(s.has_before))
            elif k == 0: s.log('before', no(s.x(1)))
        elif kind == 'presence':
            i = s.presence[s.x(0)]
            if k == 0x38: s.log('calculates', i, s.x(1) & 1)
            elif k == 0x28: v = int(s.answer() >= 3); s.log('sleeps', i, v); s.ret(v)
            else: raise Exception('presence %x' % k)
        else:
            i = s.gno[s.x(0)]; n = {0x48: 'enter', 0x50: 'update', 0x58: 'leave', 0x68: 'keeps'}[k]
            if n == 'keeps': v = int(s.answer() < 5); s.log(n, i, v); s.ret(v)
            else: s.log(n, i)
    # --- a case ---
    def begin(s, v):
        """grid, room for what is found, AI groups, distance and its type, squares, the two arrays of sets (room.kind.groups), room of the AI lists, interval, bits of the infos, whether the game prepares"""
        grid, square, nodes, found, ai, dist, kind, squares, sets, more, room, asks, interval, infos, before = v; u = s.u; ActorExe.start(s, 40, 20, 60, 60, 8, 16, 16); I = lambda t: [int(x) for x in t.split(',')]
        s.pno = {}; s.pre = []; s.ano = {}; s.act = {}; s.shared = {}; s.gno = {}; s.groups_ai = []; s.sims = []; s.radius = {}; s.presence = {}; s.mail = []; s.places_at = [None] * 3; s.seen = {}; s.link_at = []; s.has_before = before == '1'
        s.places_object = s._obj('places'); am = s.zero(0x200); s.w(am, s._obj('judge')); s.w(s.cells[G_ACTOR_MGR], am); pm = s.pm = s.zero(0x400); s.w(s.cells[G_PRE_MGR], pm)
        c = s.zero(0x200); m = s.zero(0x300); node = s.zero(0x100); s.w(c + 200, m); s.w(m + 0x208, node, node); s.w(node, m + 0x208, m + 0x208); s.w(s.cells[G_COLLISION], c); s.w(s.cells[G_NAV], s.zero(0x40)); s.w(s.cells[G_XLINK], 0); s.w(s.tls_thread if hasattr(s, 'tls_thread') else pm + 0x3f0, 0)
        table = s.zero(0xd8 * 4 + 0x40); s.infos = [table + 0xd8 * i for i in range(4)]; drawn = s.zero(0x40 * 4); names, ids = s.zero(32), s.zero(16); u.mem_write(ids, b'\xff' * 16)
        for i in range(4):          # what createPreActor looks up by the name. The kinds are those of the four actors that the checker takes
            n = b'Info%d' % i; u.mem_write(s.infos[i] + 0x14, n); u.mem_write(s.infos[i] + 0x54, b'A'); u.mem_write(s.infos[i] + 0xc0, struct.pack('<H', INFO_KINDS[i])); h = murmur3(n); j = h % 8
            while s.d(names + 4 * j): j = (j + 1) % 8
            u.mem_write(names + 4 * j, struct.pack('<I', h)); u.mem_write(ids + 2 * j, struct.pack('<h', i))
        s.w(pm + 0x38, names, ids); u.mem_write(pm + 0x4c, struct.pack('<I', 8)); u.mem_write(pm + 0x70, struct.pack('<I', 4)); s.w(pm + 0x78, table); u.mem_write(pm + 0x80, struct.pack('<I', 4)); s.w(pm + 0x88, drawn); s.w(pm + 0x130, s._qt('made')); s.w(pm + 0x170, s._qt('made')); s.drawn = drawn; u.mem_write(pm + 0x100, struct.pack('<i', 1024)); s.w(pm + 0xf0, 0)
        for i, b in enumerate(I(infos)): u.mem_write(s.infos[i] + 0xbc, struct.pack('<I', (i & 1) << 20 | b << 27))
        s.renderer = s.zero(0x700); u.mem_write(s.renderer + 0x600, b'\1'); s.w(pm + 8, s.renderer); s.sets = []; per = []
        for o, t in ((0xa8, sets), (0xb8, more)):
            t = [I(x.replace('.', ',')) for x in t.split(';')] if t != '-' else []; arr = s.zero(0x68 * len(t) + 16); u.mem_write(pm + o, struct.pack('<I', len(t))); s.w(pm + o + 8, arr)
            for i, (n, k, g) in enumerate(t):
                q = arr + 0x68 * i; s.w(q, n, s.zero(0x100 * n)); u.mem_write(q + 0x64, struct.pack('<I', k)); s.w(q + 0x20, q + 0x20, q + 0x20); s.w(q + 0x38, 0x7fffffff7fffffff); s.sets.append(q); per.append(g)
        s.w(pm + 0xd8, pm + 0xd8, pm + 0xd8); node = s.zero(0x20); cb = s.zero(0x40); s.w(cb + 0x28, s._qt('emptying')); s.w(node + 8, pm + 0x1b8, cb); s.w(pm + 0x1b8, node, node); s.w(pm + 0x190, s._qt('before'))
        lm = s.zero(0x40); s.links_at = s.zero(0x20 * 64); u.mem_write(lm + 0x20, struct.pack('<I', 64)); s.w(lm + 0x28, s.links_at); s.w(pm + 0x240, lm)
        m = s.ai_mgr = s.zero(0x200); s.call(AI_CTOR, m); a = s.zero(0x40); caps = s.zero(4 * len(per)); u.mem_write(caps, struct.pack('<%dI' % len(per), *per)); sa = s.zero(16); s.w(sa, len(per), caps); s.w(a, s.heap, len(per), sa); u.mem_write(a + 0x18, struct.pack('<II', int(room), int(asks)))
        s.call(AI_INIT, m, a); s.w(pm + 0x238, m); u.mem_write(m + 0x118, bytes([int(interval)]))
        if int(room): u.mem_write(m + 0x119, bytes([s.b(m + 0x119) | 1]))
        g = I(grid); f = I(found); fa = s.zero(4 * len(f) + 8); u.mem_write(fa, struct.pack('<%dI' % len(f), *f)); a = s.zero(0x80); s.w(a, s.heap)
        u.mem_write(a + 8, struct.pack('<4iIII', *g, int(square), int(nodes), len(f))); s.w(a + 0x28, fa); u.mem_write(a + 0x30, struct.pack('<IfII', int(ai), float(dist), int(kind), int(squares)))
        p = s.pl = s.zero(0x200); s.call(PLACEMENT_CTOR, p); s.call(PLACEMENT_INIT, p, a); s.w(s.cells[G_PLACEMENT], p); cb = s._obj('callback'); s.call(ADD_CALLBACK, p, cb); s.w(p + 0x28, s._obj('thread')) if not s.q(p + 0x28) else None; s.trace.clear(); s.mail.clear(); s.show()
    def _new_pre(s, p, v):
        flags, kinds, radius, place, info, presence, drawn, flag = v; u = s.u; k = len(s.pre); s.pre.append(p); s.pno[p] = k; s.radius[p] = float(radius); x, z = (float(q) for q in place.split(','))
        u.mem_write(p + 0xc, struct.pack('<If', 100 + k if int(flag) else 0, float('nan'))); s.w(p + 0x18, s.infos[int(info)]); u.mem_write(p + 0x4c, struct.pack('<9f', 1, 0, 0, 0, 1, 0, 0, 0, 1)); u.mem_write(p + 0x40, struct.pack('<3f', x, 0, z)); u.mem_write(p + 0x70, struct.pack('<3f', 1, 1, 1))
        ri = s.zero(0x40); u.mem_write(ri + 0x3c, struct.pack('<I', int(drawn) << 9)); s.w(p + 0x28, ri); s.w(p + 0x88, k); u.mem_write(p + 0x94, struct.pack('<HHIHBBii', int(kinds), 0xffff, int(flags, 16) | 0x10, 0, 0, 255, -1, 0)); u.mem_write(p + 0xa0, struct.pack('<i', -2147483648 if 0 else -1)); s.w(p + 0xa8, 0xffffffffffffffff); s.w(p + 0xf0, 0x7fffffff7fffffff)
        if presence == '1': o = s._obj('presence'); s.presence[o] = k; s.w(p + 0x80, o)
    def pf(s, p, v=None):
        if v is None: return s.d(p + 0x98)
        s.u.mem_write(p + 0x98, struct.pack('<I', v))
    def step(s, a):
        u = s.u; n = a[0]; v = a[1:]; I = lambda i: int(v[i]); pl, pm = s.pl, s.pm; P = lambda i: s.pre[I(i)]; F = pl + 0x11c; res = None; setf = lambda x: u.mem_write(F, struct.pack('<I', x))
        if n == 'answers': s.answers = v[0]; s.ai = 0
        elif n == 'place': s.places_at[I(0)] = None if v[1] == '-' else (float(v[1]), 0.0, float(v[2]))
        elif n == 'pre':        # new memory for a new map, so that the old ones are still told apart
            q = s.sets[I(0)]; k = s.d(q + 0x10); k or s.w(q + 8, s.zero(0x100 * s.d(q))); u.mem_write(q + 0x10, struct.pack('<II', k + 1, k + 1)); p = s.q(q + 8) + 0x100 * k; u.mem_write(p, bytes(0x100)); s._new_pre(p, v[1:]); u.mem_write(p + 0xa4, struct.pack('<i', I(0)))
        elif n == 'dyn': p = s.zero(0x120); s._new_pre(p, v); s.pf(p, s.pf(p) | 1 << 22); u.mem_write(p + 0xa4, struct.pack('<i', -1)); h = pm + 0xd8; last = s.q(h); u.mem_write(pm + 0xe8, struct.pack('<i', s.i(pm + 0xe8) + 1)); s.w(p + 0x100, last, h); s.w(last + 8, p + 0x100); s.w(h, p + 0x100)
        elif n == 'link':
            k = len(s.link_at); r = s.links_at + 0x20 * k; x, y = P(0), P(1); nm = s.zero(0x20); u.mem_write(nm, v[2].encode()); s.link_at.append((x, y)); u.mem_write(r, struct.pack('<II', 0x7fffffff, 0x7fffffff)); s.w(r + 8, x, y, nm); of = [i for i, l in enumerate(s.link_at) if l[0] == x]
            if len(of) == 1: u.mem_write(x + 0xf0, struct.pack('<I', k))
            else: u.mem_write(s.links_at + 0x20 * of[-2], struct.pack('<I', k))
            to = [i for i, l in enumerate(s.link_at) if l[1] == y]
            if len(to) == 1: u.mem_write(y + 0xf4, struct.pack('<I', k))
            else: u.mem_write(s.links_at + 0x20 * to[-2] + 4, struct.pack('<I', k))
        elif n == 'group':
            i = I(0); e = s.q(s.ai_mgr + 8) + 0x20 * i; k = s.d(e); m = [int(x) for x in v[3].split(',')]; g = s.zero(0x100); t = s.zero(0x80); u.mem_write(t, bytes(u.mem_read(AI_TABLE, 0x78))); base = QT + KINDS.index('group') * 0x200; [s.w(t + o, base + o) for o in (0x48, 0x50, 0x58, 0x68)]
            s.w(g, t, int(v[1])); mm = s.zero(0x18 * len(m)); s.w(g + 0x10, len(m), mm); s.gno[g] = len(s.groups_ai); lg = s.zero(0x200); u.mem_write(lg + 0x1dc, bytes(int(x) for x in v[2][1:])); s.groups_ai.append((g, lg)); sh = s.zero(0x40); s.shared[sh] = s.gno[g]; s.w(g + 0x30, sh)
            if v[2][0] == '1': s.w(g + 0x20, lg)
            for j, x in enumerate(m):
                if x >= 0: s.w(mm + 0x18 * j + 8, s.pre[x]); s.w(s.pre[x] + 0xd8, g)
            u.mem_write(g + 0x90, struct.pack('<ii', i, k)); s.w(s.q(e + 8) + 8 * k, g); u.mem_write(e, struct.pack('<I', k + 1))
        elif n == 'publish': e = s.q(s.ai_mgr + 8) + 0x20 * I(0); u.mem_write(e + 0x10, struct.pack('<Ii', 1, s.d(e) - 1))
        elif n == 'sim':
            m = [int(x) for x in v[1].split(',')]; g = s.zero(0xc0); arr = s.zero(4 * len(m)); base = s.q(s.sets[I(0)] + 8); u.mem_write(arr, struct.pack('<%dI' % len(m), *[(s.pre[x] - base) >> 8 for x in m])); u.mem_write(g, struct.pack('<iiII', I(0), 0, len(m), len(m))); s.w(g + 0x10, arr); u.mem_write(g + 0x2e, b'\1'); s.sims.append(g)
            for x in m: s.w(s.pre[x] + 0xe0, g)
        elif n == 'logic': g, lg = s.groups_ai[I(0)]; u.mem_write(lg + 0x1dc, bytes(int(x) for x in v[1]))
        elif n == 'calc': s.call(PLACEMENT_CALC, pl)
        elif n == 'thread':
            if s.mail: own = s.tls; s.tls = s.q(pl + 0x28); s.w(s.tls + 0x88, s.heap); s.call(THREAD_MAIN, pl, 0, s.mail.pop(0)); s.tls = own      # it is the thread itself
            q = s.queue_mgr + 0xe4
            if s.d(q) & 1: s.log('queue'); u.mem_write(q, struct.pack('<I', s.d(q) & ~1))
            for t in s.create_threads: u.mem_write(t + 0x100, struct.pack('<I', s.d(t + 0x100) & ~4))
            s.posted.clear()
        elif n == 'forbid': s.call(SET_FORBID if I(0) else RESET_FORBID, pl)
        elif n == 'around': res = s.call(AROUND, pl, I(0)) & 1
        elif n == 'mode': setf(s.d(F) & ~int(v[0], 16) | int(v[1], 16))
        elif n == 'first': res = int(s.d(pl + 0x128) == 0); res and u.mem_write(pl + 0x128, b'\1')
        elif n == 'interval': u.mem_write(pl + 0xf4, struct.pack('<f', float(v[0])))
        elif n == 'waits': u.mem_write(s.renderer + 0x680, bytes([I(0)]))
        elif n == 'register': s.call(REGISTER, pl, P(0))
        elif n == 'forget': s.call(RESET_FOUND, pl)
        elif n == 'take': res = s.call(TAKE, pm, I(0)); res = struct.unpack('<i', struct.pack('<I', res & 0xffffffff))[0]
        elif n == 'invalid': s.call(INVALIDATE, pm, I(0))
        elif n == 'delete': res = s.call(REQUEST_DELETE, pm, I(0), I(1)) & 1
        elif n == 'finish': res = s.call(FINISH_DELETE, pm, I(0)) & 1
        elif n == 'actor':
            p = P(0); o = s.act.get(I(1))
            if not o: o = s.act[I(1)] = s.zero(0x700); s.ano[o] = I(1); q = s.zero(0x40); s.w(q + 0x38, s.heap); s.w(o + 8, q)
            u.mem_write(o + 0x24, struct.pack('<II', I(2), int(v[3], 16))); u.mem_write(o + 0x440, struct.pack('<I', int(v[4], 16))); s.w(p + 0x20, o | I(5)); s.pf(p, s.pf(p) & ~0x1c0000 | 0x80000 | I(6) << 20)
        elif n == 'room': u.mem_write(pm + 0x100, struct.pack('<i', I(0)))
        elif n == 'leaves':     # GameActor::updateUserState. The number, the bits, what the map says: kinds, judge, more flags, further away
            p = P(0); o = s.q(p + 0x20) & ~3; s.w(o + 0x370, p); u.mem_write(p + 0x94, struct.pack('<H', I(2))); u.mem_write(p + 0x14, struct.pack('<I', int(v[3], 16))); u.mem_write(p + 0x9c, struct.pack('<H', int(v[4], 16))); u.mem_write(p + 0x10, struct.pack('<f', float(v[5]))); u.mem_write(p + 0x70, struct.pack('<3f', 1, 2, .5))
            own = s.q(p + 0x28); i = s.infos.index(s.q(p + 0x18)); s.w(p + 0x28, s.drawn + 0x40 * i); s.w(pm + 0xf0, 0)
            for _ in range(4): s.w(pm + 0xf0, (lambda n: (s.w(n, s.q(pm + 0xf0)), n)[1])(s.zero(0x120)))
            h = next((q for q in s.sets if s.i(p + 0xa4) == s.sets.index(q)), 0); refs = s.i(h + 0x18) if h else 0; s.call(LEAVES_MAP, o, int(v[1], 16)); s.w(p + 0x28, own); q = s.q(o + 0x370)
            if q != p: k = len(s.pre); s.pre.append(q); s.pno[q] = k; s.radius[q] = s.radius[p]; s.w(q + 0x28, own); u.mem_write(q + 0xa0, struct.pack('<i', -1))       # nothing sets the last one, and nothing reads it
            s.log('now', s.pno[q], 'refs', (s.i(h + 0x18) if h else 0) - refs, 'actor', '%x %x %x' % (s.d(o + 0x440), s.d(o + 0x5ac), s.d(o + 0x668)))
            for x in {p: 1, q: 1}: s.log('is', s.pno[x], '%x %d %x %08x %x %x %d %d %s' % (s.q(x + 0x88), s.d(x + 0xc), s.d(x + 0x14), s.d(x + 0x10) & (0xffffffff if s.d(x + 0x10) & 0x7fffffff <= 0x7f800000 else 0x7fc00000), s.d(x + 0x9c) & 0xffff, s.d(x + 0x94) & 0xffff, s.i(x + 0xa4), int(s.q(x + 0x80) != 0), ' '.join('%08x' % y for y in struct.unpack('<15I', u.mem_read(x + 0x40, 60)))))
        elif n == 'gone': p = P(0); s.w(p + 0x20, 0); s.pf(p, s.pf(p) & ~0x1c8000 | int(v[1], 16))
        elif n == 'flag': p = P(0); s.pf(p, s.pf(p) & ~int(v[1], 16) | int(v[2], 16))
        elif n == 'turn': res = s.call(TURN, P(0)) & 0xffffffff
        elif n == 'remake': m = s.zero(16); u.mem_write(m, struct.pack('<I', I(1))); q = s.zero(0x40); s.w(q + 0x18, 1); res = s.call(REMAKE, P(0), q, m) & 0xffffffff
        elif n == 'mesh': s.call(0x7101ef8468 if I(1) else 0x7101ef8398, P(0)); res = None
        elif n == 'enable': m = s.zero(16); u.mem_write(m, struct.pack('<I', I(1))); res = s.call(TRY_ENABLE, P(0), m) & 0xffffffff
        elif n == 'allow': s.call(SET_ALLOWED, P(0), 0)
        elif n == 'together': s.call(END_TOGETHER, pm, I(0))
        elif n == 'noturn': s.call(FORBID_TURN if I(0) else ALLOW_TURN, pm)
        elif n == 'partner': u.mem_write(pm + 0x248, bytes([I(0)]))
        elif n == 'ask': s.call(AI_REQUEST, s.ai_mgr, s.groups_ai[I(0)][0])
        elif n == 'frame': u.mem_write(s.mgr + 0x418, struct.pack('<I', s.d(s.mgr + 0x418) + 1))
        elif n == 'ai':
            m, k = s.ai_mgr, I(0); u.mem_write(m + 0x119, bytes([s.b(m + 0x119) & 0xfd | I(1) << 1]))
            if s.b(m + 0x119) & 1: s.call(AI_PREPARE, m, int(k == 0)); [s.call(AI_CALC, m, k) for _ in range(3)]       # three cores: the last one gives the groups free
            else: s.call(AI_INVOKE, m, k)
        else: raise Exception(n)
        if res is not None: s.log('gives', res)
        s.show()
    def show(s):
        u = s.u; pl = s.pl; R = lambda a, f: struct.unpack('<' + f, u.mem_read(a, struct.calcsize('<' + f))); now = s.b(pl + 0xd0); L = {}
        fl = s.d(pl + 0x11c); L['placement'] = '%x %d %08x %08x %08x %d %d %08x' % (fl, s.d(pl + 0x120), *R(pl + 0xf0, 'I'), *R(pl + 0xf8, 'I'), s.d(pl + 0x124), s.i(pl + 0xd4), s.d(pl + 0x128), *R(pl + 0xf4, 'I'))
        L['cells'] = ' '.join(map(str, R(s.q(pl + 0xc8), '3i'))); L['mail'] = ' '.join({0x75707264: 'render', 0x66726368: 'delete', 0x74726176: 'search'}[m] for m in s.mail) or '-'
        for k in range(3): q = pl + 0x30 + now * 0x30 + 0x10 * k; b = s.q(q + 8); L['found%d' % k] = ' '.join(str(s.pno[s.q(b + 8 * i)]) for i in range(s.i(q))) or '-'
        q = pl + 0x90 + now * 0x18; b, cap, head, cnt = s.q(q), *R(q + 8, '3i'); L['near'] = ' '.join('%d.%d' % R(b + 8 * ((head + i) % cap), '2i') for i in range(cnt)) or '-'
        m = s.ai_mgr; w = s.d(m + 0x30); q = m + 0x10 + 0x10 * (w if w < 2 else 0); L['list'] = ' '.join('%d.%d' % R(s.q(q + 8) + 8 * i, '2i') for i in range(s.d(m + 0x38))) or '-'
        live = {s.q(q + 8) + 0x100 * i for q in s.sets for i in range(s.d(q + 0x10))}
        for i, p in enumerate(s.pre):
            if s.d(p + 0x98) >> 22 & 1 or p in live: L['p%d' % i] = '%x %d %d %d %d %d' % (s.d(p + 0x98), s.i(p + 0xa0), s.b(p + 0x9f), s.b(p + 0x9e), s.q(p + 0x20) & 3, int(s.q(p + 0x20) > 3))
        for i, q in enumerate(s.sets): L['s%d' % i] = '%x %d %d' % (s.d(q + 0x60), s.d(q + 0x10), s.d(s.q(m + 8) + 0x20 * i))
        for i, (g, lg) in enumerate(s.groups_ai): L['g%d' % i] = '%d %d %d %d %d %d' % (s.i(g + 0xb4), s.b(g + 0xb8), s.b(g + 0xb9), s.b(g + 0xba) & 7, s.b(lg + 0x1de) >> 2 & 1, s.b(g + 0xba) >> 3)
        for i, g in enumerate(s.sims): L['t%d' % i] = '%d' % (s.b(g + 0x2e) & 1)
        for k, v in L.items():
            if s.seen.get(k) != v: s.seen[k] = v; s.trace.append('. %s %s' % (k, v))
