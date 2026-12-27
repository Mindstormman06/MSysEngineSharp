# Runs the rules of the TotK 1.2.1 exe for which actors are there: game::actor::ActorPresenceJudge, all of its methods, on one PreActor with its actor.
# Made up are the row of the tables, the PreActor, what the judge remembers, and what it asks: the state of the maps, the time and the weather, the game data, and what hides actors.
import sys, os, struct
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema'))
import ppexe as P
from ppexe import *

RETURN, WT = code(0xd65f03c0), 0x7b00000000
G_WORLD, G_DATA, G_PRE_MGR, G_PLACEMENT, G_CULLING, G_SYSTEM_CULLING, G_TAGS, G_TABLES, G_EVENT, G_PROCS = (0x7100000000 + x for x in (0x462e148, 0x462e3d8, 0x462e3c8, 0x462f748, 0x462f668, 0x46302e0, 0x462ec28, 0x462e3d0, 0x462e3e8, 0x462ded8))
G_TYPES, G_TYPES_GUARD, TYPES_CTOR = 0x71046302c8, 0x71046302c0, 0x71011fd68c
FORMAT, NO_SKIP, LONG = 0x7101411a20, 0x710469c3a8, 0x710469c3b8
VT, VT_PLACES = 0x71042ecaf0, 0x7104385b18
IS_CULLED, HIDES_ACTOR, AREA_STATUS, GET_INT, GET_BOOL, GET_BOOL_EXP, DISABLE, ENABLE, TRY_ENABLE = 0x71013f21fc, 0x71012d6c8c, 0x7100c1bd6c, 0x71010cd5bc, 0x7104631508, 0x7104631500, 0x7100936ebc, 0x7100b22298, 0x7101248628
NEAR = 0x7100b2164c
CREATE, CALC, DELETE, LOAD, UNLOAD, STATE, LOAD_RADIUS, MIN_DISTANCE, SHOWS, PRIORITY, COMES_BACK, IN_RANGE, IN_VIEW, FLAG = (0x7100000000 + x for x in
    (0x140dc98, 0x140f2e8, 0xb9297c, 0x9ba870, 0x14103c4, 0x12d5020, 0xda8678, 0x98c8c8, 0xc1a7f4, 0xdf0580, 0x1410c28, 0xa17ba4, 0x1408510, 0x9bb2c0))
S0 = UC_ARM64_REG_S0
FULL = 0x7fffffff
NAMES = ('Accessory_Battery', 'SkyObj_LargeDungeonWind_A_01_Far', 'SkyObj_LargeDungeonWater_A_01_Far')

class JudgeExe(P.Exe):
    def __init__(s):
        super().__init__(); u = s.u; s.trace = []; s.pool0 = s.pool = 0x7700000000; u.mem_map(s.pool, 0x400000); u.mem_map(WT, 0x1000); u.mem_write(WT, RETURN * 0x400)
        s.call(TYPES_CTOR, s.q(G_TYPES)); u.mem_write(s.q(G_TYPES_GUARD), b'\1'); s.v = {}; s.w(WT + 0xc60, WT + 0x860); s.w(s.tls, WT + 0xc00)      # a thread: what it is asked gives no known kind
        def stub(a, f): u.mem_write(a, RETURN); u.hook_add(UC_HOOK_CODE, lambda *_: f(), begin=a, end=a)
        ret = lambda v: u.reg_write(X[0], v); x = lambda i: u.reg_read(X[i]); s.ret, s.x = ret, x
        stub(IS_CULLED, lambda: ret(int(s.v['culled']))); stub(HIDES_ACTOR, lambda: ret(int(s.v['hides']) << 1)); stub(AREA_STATUS, lambda: ret(2 if s.v['area'] == '1' else 0))
        def value(n, size):
            def f():
                if s.v[n] == '-': ret(0); return
                u.mem_write(x(1), int(s.v[n]).to_bytes(size, 'little')); ret(1)
            return f
        stub(GET_INT, value('fairies', 4)); stub(s.q(GET_BOOL), value('bool', 1)); stub(s.q(GET_BOOL_EXP), value('bool', 1))
        stub(DISABLE, lambda: s.trace.append('disable')); stub(ENABLE, lambda: s.trace.append('enable')); stub(TRY_ENABLE, lambda: s.trace.append('tryEnable'))
        u.hook_add(UC_HOOK_CODE, s._world, begin=WT, end=WT + 0xfff); u.ctl_flush_tb()
    def zero(s, n): a = s.pool; s.pool += (n + 31) & ~15; return a
    def F(s, v): s.u.reg_write(S0, struct.unpack('<I', struct.pack('<f', v))[0])
    def f0(s): return s.u.reg_read(S0) & 0xffffffff
    def _world(s, u, a, z, ud):
        k = a - WT; v = s.v
        if k == 0x860: s.ret(0); return
        if k == 0x38: s.F(float(v['time']))
        elif k == 0x290: s.F(1.0 if v['ignores'] == '1' else 0.5)
        elif k == 0x1f0: s.F(float(v['rate']) if (s.x(1), s.x(2)) == (0x1b, 0) else -1)
        elif k == 0x2f0:
            s.trace.append('weather:' + ''.join('%08x' % x for a in (2, 3) for x in struct.unpack('<3I', u.mem_read(s.x(a), 12)))); o = s.x(1); w = v['weather'].split(','); u.mem_write(o, bytes([int(w[0])])); u.mem_write(o + 4, b'\0' if w[1] == '-' else b'\7'); u.mem_write(o + 0x20, bytes([0x80 if w[1] == '1' else 0])); u.mem_write(o + 0x38, struct.pack('<if', int(w[2]), float(w[3])))
        else: raise Exception('world %x' % k)
    def case(s, v):
        """v: the inputs by name, see judgereference.py"""
        u = s.u; s.v = v; W = lambda a, f, *x: u.mem_write(a, struct.pack('<' + f, *x)); I = lambda n: [int(x) for x in v[n].split(',')]; Fl = lambda n: [float(x) for x in v[n].split(',')]
        u.mem_write(s.pool0, bytes(s.pool - s.pool0)); s.pool = s.pool0; cell = lambda g, o: s.w(s.q(g), o)
        w = s.zero(0x200); e = s.zero(0x10); t = s.zero(0x400); s.w(t, *[WT + 8 * i for i in range(0x60)]); s.w(e, t); s.w(w + 0xd0, e); cell(G_WORLD, w); cell(G_EVENT, s.zero(0x100)); cell(G_PROCS, s.zero(0x500))
        d = s.zero(0xd00); cell(G_DATA, d); m = s.zero(8); W(m, 'II', 0x29e0a2f2, 0); s.w(d + 0x20, m); W(d + 0x2c, 'I', 1); W(d + 0x10, 'I', 1); a = s.zero(0x18); u.mem_write(a + 0x16, bytes([int(v['far'])])); s.w(d + 0x18, a)
        g = I('hash')[0]; l = [] if v['gone'] == '-' else [(g, int(v['gone']))]; l = sorted(set(l + [(5, 1), (1 << 63, 0), ((1 << 64) - 9, 1)])); a = s.zero(16 * len(l)); W(d + 0xc58, 'I', len(l)); s.w(d + 0xc60, a)
        for i, (h, b) in enumerate(l): W(a + 16 * i, 'QIB', h, 0, b)
        tm = s.q(G_TAGS); W(tm + 0x11c, 'i', 3); W(tm + 0x164, 'i', 9); tb = s.zero(0x40); ta = s.zero(0x100); s.w(tb + 0x30, ta); cell(G_TABLES, tb); bits = s.zero(16); s.w(ta + 0x68, 1); W(ta + 0x60, 'I', 16); s.w(ta + 0x70, bits)
        far, home, never, extra, long = I('tags'); W(bits + 2, 'H', far << 3 | home << 9 | never << 4 | extra << 5 | long << 6); W(tm + 0x144, 'i', 5); W(NO_SKIP, 'i', 4); W(LONG, 'i', 6); W(NO_SKIP + 8, 'Q', 1); W(LONG + 8, 'Q', 1)
        def info(flags, name, row, game):
            i = s.zero(0x100); u.mem_write(i + 0x14, name.encode()); W(i + 0xbc, 'I', flags); W(i + 0xd0, 'i', 1)
            if row: r = s.zero(0x100); a = row.split(','); W(r + 0x88, 'i', int(a[0])); W(r + 0x90, 'fI', float(a[1]), int(a[2])); W(r + 0x98, 'f', float(a[3])); W(r + 0xa8, 'ffI', float(a[4]), float(a[5]), int(a[6])); W(r + 0xb8, 'fI', float(a[7]), int(a[8])); W(r + 0xe0, 'f', float(a[9])); s.w(i + 0xc8, r)
            if game: r = s.zero(0xa0); a = game.split(','); W(r + 0x4c, 'i', int(a[0])); W(r + 0x6c, 'III', *[int(x) for x in a[1:4]]); W(r + 0x80, 'if', int(a[4]), float(a[5])); u.mem_write(r + 0x8e, bytes([int(a[6])])); s.w(i, r)
            return i
        fl = I('info')[0]; i = info(fl, NAMES[int(v['name'])], v['row'].strip('-'), v['game'].strip('-')); W(i + 0xc0, 'I', (fl >> 21 & 1) << 1)
        pm = s.zero(0x300); cell(G_PRE_MGR, pm); lm = s.zero(0x40); s.w(pm + 0x240, lm); at = s.zero(0x400); W(lm + 0x20, 'I', 16); s.w(lm + 0x28, at); W(pm + 0x248, 'I', int(v['partners']))
        def pre(i, flags, judge, more, h, presence):
            p = s.zero(0x100); W(p + 0xc, 'IfI', presence, float('nan'), judge); s.w(p + 0x18, i); W(p + 0x70, 'fff', 1, 1, 1); s.w(p + 0x88, h); W(p + 0x98, 'IH', flags, more); W(p + 0xa0, 'ii', -1, -1); W(p + 0xf0, 'II', FULL, FULL); return p
        flags, judge, more = I('pre'); p = s.p = pre(i, flags, judge, more, I('hash')[0], int(v['presence'])); W(p + 0x10, 'f', float(v['extra'])); W(p + 0x40, 'fff', *Fl('at')); W(p + 0x4c, '9f', *Fl('turn')); W(p + 0x70, 'fff', *Fl('scale')); W(p + 0x94, 'H', int(v['kinds'])); W(p + 0xa0, 'i', int(v['found']))
        links = []; others = []
        for x in (v['links'].split(';') if v['links'] != '-' else []):       # name.direction.flags.judge.info.hash.presence of the other one
            n, to, f, j, inf, h, pr = x.split('.'); o = pre(info(int(inf), 'Other', '', ''), int(f), int(j), 0, int(h), int(pr)) if f != '-' else 0; others.append(o); nm = s.zero(16); u.mem_write(nm, n.encode()); links.append((p, o, nm) if to == '1' else (o, p, nm))
        for k, (a, b, nm) in enumerate(links):
            r = at + 0x20 * k; nx = lambda q, w: next((j for j in range(k + 1, len(links)) if links[j][w] == q), FULL); W(r, 'II', nx(a, 0), nx(b, 1)); s.w(r + 8, a, b, nm)
        for k in reversed(range(len(links))):
            if links[k][0]: W(links[k][0] + 0xf0, 'I', k)
            if links[k][1]: W(links[k][1] + 0xf4, 'I', k)
        if v['group'] != '-': g = s.zero(0x100); waits, prio, shares = I('group'); u.mem_write(g + 0x2c, bytes([waits | shares << 2, prio])); s.w(p + 0xe0, g)
        if v['ai'] != '-': g = s.zero(0x100); s.w(g + 8, int(v['ai'])); s.w(p + 0xd8, g)
        j = s.j = s.zero(0x200); s.w(j, VT, VT_PLACES); pos = v['places'].split(';'); W(j + 0xa0, 'I', int(v['turned']))
        for k in range(12): W(j + 0x10 + 12 * k, 'fff', float('nan'), 1, 1)
        for k, q in enumerate(pos):
            if q != '-': W(j + 0x10 + 12 * (2 * k | int(v['turned']) >> k & 1), 'fff', *[float(x) for x in q.split(',')])
        W(j + 0xcc, 'i', int(v['search'])); u.mem_write(j + 0xd0, bytes(I('rules'))); s.w(j + 0xb0, s.zero(0x100)); pl = s.zero(0x200); W(pl + 0xd4, 'i', int(v['last'])); cell(G_PLACEMENT, pl); cell(G_SYSTEM_CULLING, s.zero(0x100))
        c = s.zero(0x200); cell(G_CULLING, c)
        if v['known'] != '-':
            W(c + 0x160, 'I', 3); W(c + 0x170, 'i', 1); W(c + 0x184, 'I', 1); W(c + 0x48, 'I', 1); a = s.zero(0x18); s.w(c + 0x50, a); hs = s.zero(16); by = s.zero(8); s.w(a, hs); s.w(a + 8, by); W(a + 0x14, 'i', 2); near = next((o for o, x in zip(others, v['links'].split(';')) if x.startswith('Reference.0') and o), 0) if fl >> 20 & 1 else 0
            h = I('hash')[0] if not near else s.q(near + 0x88); s.w(hs + 8 * (h % 2), h); u.mem_write(by + h % 2, bytes([int(v['known'])])); W(c + 0x58, 'I', 1); q = s.zero(4); W(q, 'I', 1); s.w(c + 0x60, q); rq = s.zero(0x40); W(c + 0xb0, 'I', 4); s.w(c + 0xb8, rq)
        s.maps = 0
        if v['maps'] != '-':
            a = v['maps'].split(','); b = s.maps = s.zero(0xf200); W(b + 0xed30, 'I', int(a[0])); W(b + 0x3da8, 'I', int(a[1])); W(b + 0x3d98, 'I', int(a[2])); W(b + 0xed10, 'II', int(a[3]), int(a[4])); s.w(b + 0xc2f0, int(a[5])); u.mem_write(b + 0xed2c, bytes([int(a[6])])); W(b + 0xc520, 'f', float(a[7]))
            sky = v['skies'].split(',') if v['skies'] != '-' else []; W(b + 0x3d88, 'I', len(sky)); un = s.zero(0x60 * len(sky) + 16); s.w(b + 0x3d90, un); ho = s.zero(0x60 * 8); s.w(b + 0x3db0, ho); u.mem_write(b + 0xf03d, b'\xff')
            for k, x in enumerate(sky): u.mem_write(un + 0x60 * k + 0x59, bytes([int(x[0]) << 3])); u.mem_write(b + k * 0x58 + 0xc831, bytes([int(x[1])])); q = b + 0xc524 + (k >> 5) * 4; W(q, 'I', struct.unpack('<I', u.mem_read(q, 4))[0] | int(x[2]) << (k & 31))
            if v['hole'] != '-': u.mem_write(b + 0xf03d, b'\0'); W(ho + 0x10, '6f', *Fl('hole'))
            s.w(j + 0xa8, b)
        ac = s.a = s.zero(0x700); s.w(ac + 0x370, p); W(ac + 0x2b4, 'fff', *Fl('actorAt')); W(ac + 0x284, 'fff', *Fl('home')); comp = s.zero(0x400); s.w(ac + 0x228, comp); bits, flag, slot = I('actor'); W(ac + 0x5ac, 'I', bits); W(ac + 0x5bc, 'I', flag & 0xffffffff); W(ac + 0x668, 'I', int(v['leftOut']))
        up = Fl('turn'); W(ac + 0x290, '9f', *up); W(ac + 0x2c0, '9f', *up)
        for x in (31, 93):
            if slot == x: s.w(comp + 8 * x, s.zero(0x40))
        for k, x in enumerate(v['keepers'].split(';') if v['keepers'] != '-' else []): 
            f, st, known = x.split(':'); q = pre(i, int(f), 0, 0, 0, 0); s.w(ac + 0x628 + 8 * k, q)
            if st != '-': o = s.zero(0x700); W(o + 0x24, 'i', int(st) & 15); W(o + 0x440, 'I', int(known)); s.w(q + 0x20, o | int(st) >> 4)
    def state(s): return '%x %x %x' % (struct.unpack('<H', s.u.mem_read(s.p + 0x9c, 2))[0], struct.unpack('<I', s.u.mem_read(s.p + 0x98, 4))[0], struct.unpack('<I', s.u.mem_read(s.p + 0x14, 4))[0])
    def ask(s, n, *a):
        j, p, ac = s.j, s.p, s.a; s.trace.clear(); fl = lambda f, *x: (s.call(f, *x), s.f0())[1]; at = p + 0x40
        r = {'format': lambda: (s.call(FORMAT, p), 0)[1], 'create': lambda: s.call(CREATE, j, p) & 1, 'calc': lambda: s.call(CALC, j, ac) & 1, 'delete': lambda: s.call(DELETE, j, ac) & 1, 'load': lambda: s.call(LOAD, j, p) & 1, 'unload': lambda: s.call(UNLOAD, j, p) & 1,
             'state0': lambda: s.call(STATE, j, p, 0) & 0xff, 'state1': lambda: s.call(STATE, j, p, 1) & 0xff, 'radius': lambda: '%08x' % fl(LOAD_RADIUS, j, p), 'distance': lambda: '%08x' % fl(MIN_DISTANCE, j, p), 'shows': lambda: s.call(SHOWS, j, p) & 1, 'near': lambda: s.call(NEAR, j, p) & 1,
             'priority': lambda: struct.unpack('<i', struct.pack('<I', s.call(PRIORITY, j, p) & 0xffffffff))[0], 'back': lambda: s.call(COMES_BACK, j, p) & 1, 'range': lambda: (s.F(float(a[0])), s.call(IN_RANGE, j, p, at, int(a[1])))[1] & 1,
             'view': lambda: (s.F(float(a[0])), s.call(IN_VIEW, j, ac))[1] & 1, 'flag': lambda: '%x' % (s.call(FLAG, s.maps, p) & 0xffffffff)}[n]()
        return ' '.join([n, str(r), *s.trace, s.state()])
