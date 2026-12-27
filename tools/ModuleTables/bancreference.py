# Runs engine::banc::BancModule of the TotK 1.2.1 exe on random series of steps and writes what came out, for tools/MSysEngineSharp.Verify --bancmodule.
# usage: bancreference.py <image prefix> <romfs> <output .txt.gz> [cases] [seed]
# What is real: asking for maps, the calculation once in a frame, the thread, taking maps away in steps and at once, the sets of the PreActorMgr, the flags of the PlacementMgr and the AI groups.
# Made up: when a file is there (ares), and what makes the actors of a map (BancEntity::initializeMapUnits; that is compared in fillreference.py). It makes as many as the map of the game has: first the AI groups, and
# in the next pass the PreActors. Who refers to them comes from the case, and so does whether a map goes that is asked about.
import gzip, random, time
import placementexe
from placementexe import *
placementexe.KINDS = KINDS = (*KINDS, 'maker', 'bthread', 'which')

G_BANC, G_ARES, LOAD, COMPOSE, CANCEL, MAKE_PLACES, MAKE_ACTORS, UNLOADER = 0x710462fce0, 0x710462eeb8, 0x7100b229d0, 0x71009905c0, 0x7100b97e34, 0x7100b85974, 0x7100b85d98, 0x710195d700
PEEK, TIMED_PEEK, EACH_PROCESS, CANCEL_REQUESTS, DELETE_LINKS = 0x7102b186a0, 0x7102460a5c, 0x710246111c, 0x7102458d78, 0x7101156d00
FIND, ASK, SHARED, SHARED_GROUPS, ADD, UNLOAD, INVALIDATE_MAP = 0x7100b1b104, 0x7100b1b018, 0x71019571d8, 0x71019572b0, 0x71024612c8, 0x7100b1dcb4, 0x7100b1e300
ASK_UNLOAD, OWN, OF_SET, ALL_OF_SET, ALL, B_CALC, B_THREAD, DELETIONS = 0x71019598d0, 0x710195d78c, 0x710195d8ac, 0x710195d9cc, 0x7101156c2c, 0x7102460bcc, 0x7100b84e38, 0x71008cb22c
NONE = 0x80000000; BUILD, EXTRA = 0x62696c64, 0x65787472; SIZE = 0x2e0
# path, AI groups, actors
MAPS = [('Banc/BossVehicle/KogaWithRide_Floater_00_Dynamic', 0, 0), ('Banc/LargeDungeon/Merged/Mrg_3d4241ed_10737322039731046523', 0, 2), ('Banc/MainField/Merged/Mrg_J-3_MrgD100_AO-BH-BC-1A9A1166', 0, 4), ('Banc/MainField/DeepHole/Set_DragonRail_Static', 1, 5),
        ('Banc/MainField/Cave/Well_0042_GroupSet_000_Static', 2, 11), ('Banc/MainField/Sky/Eldin_SkyIsland01_Static', 4, 13)]

class Crash(Exception): pass

class BancExe(PlacementExe):
    def run(s):
        super().run(); u = s.u; s.quiet = False
        def stub(a, f): u.mem_write(a, RETURN); s.hook(a, f)
        def load():
            e = s.x(0)
            if s.b(e) & 2: s.ret(0); return
            a = s.files.pop(0) if s.files else 'r'; s.log('asks', s.no(e), 'rpm'.find(a))
            if a == 'x': s.ret(0); return
            s.path[s.no(e)] = int(s.cstr(s.q(s.x(1)))); u.mem_write(e, bytes([s.b(e) | 2])); u.mem_write(e + 4, struct.pack('<I', 0)); s.set_file(e, a); s.ret(1)
        def compose(): e = s.x(0); s.w(e + 8, s.unit); u.mem_write(e, bytes([s.b(e) | 8]))
        def cancel(): a = s.x(0); s.w(a, 0, 0)
        def make():
            e = s.x(0); i = s.no(e); q = s.d(e + 0x278); _, groups, actors = MAPS[s.path[i]]; s.quiet = True
            if groups and i not in s.has_groups: [(s.step(['group', str(q), '1', '000', '-1']), s.w(s.q(s.groups_ai[-1][0]), *[QT + KINDS.index('group') * 0x200 + 8 * k for k in range(9)])) for _ in range(groups)]; s.has_groups.add(i); s.quiet = False; s.ret(1); return
            for _ in range(actors): s.step(['pre', str(q), '0', '1', '0', '0,0', '0', '0', '0', '0'])
            s.step(['publish', str(q)]); s.quiet = False; s.ret(0)
        def judged(): c, e = s.q(s.x(1)), s.q(s.q(s.x(1) + 8)); s.log('judge', struct.unpack('<i', s.u.mem_read(e + 0x278, 4))[0], struct.unpack('<i', s.u.mem_read(c, 4))[0])
        def timed(): s.waiting_build = True; s.ret(1)         # as if something else came: the case says when it goes on
        def peek():
            if s.bmail: s.w(s.x(0), s.bmail[0])
            s.ret(int(bool(s.bmail)))
        for a, f in {LOAD: load, COMPOSE: compose, CANCEL: cancel, MAKE_PLACES: lambda: None, MAKE_ACTORS: make, TIMED_PEEK: timed, PEEK: peek, EACH_PROCESS: lambda: judged(), CANCEL_REQUESTS: lambda: s.log('cancel', s.x(1) & 0xffffffff), DELETE_LINKS: lambda: None, UNLOADER: lambda: s.log('unloads')}.items(): stub(a, f)
        for g in (G_BANC, G_ARES): s.cells[g] = s.q(g)
        u.ctl_flush_tb(); return s
    def no(s, e): return (e - s.maps) // SIZE
    def set_file(s, e, a):
        if a == 'p': s.u.mem_write(e + 0x10, struct.pack('<I', 1)); s.w(e + 0x18, 1)
        else: s.w(e + 0x10, 0, 0)
        s.u.mem_write(e + 4, struct.pack('<I', 0xc if a == 'm' else 0))
    def _qtrap(s, u, a, z, ud):
        kind, k = KINDS[a - QT >> 9], a - QT & 0x1ff
        if kind == 'maker': return
        if kind == 'bthread':
            if k == 0x18: s.bmail.append(s.x(1)); s.ret(1)
            return
        if kind == 'which': s.ret(s.mask >> (s.x(1) & 0xff) & 1); return
        if kind == 'places' and k == 0x20: s.log('position', *['%08x' % v for v in struct.unpack('<3I', u.mem_read(s.x(1), 12))]); return
        if kind == 'group' and k not in (0x48, 0x50, 0x58, 0x68): return
        super()._qtrap(u, a, z, ud)
    def begin(s, v):
        """How many maps, and what PlacementExe.begin gets."""
        s.quiet = True; super().begin(v[1:]); s.quiet = False; n = int(v[0]); u = s.u; s.bmail = []; s.files = []; s.path = {}; s.has_groups = set(); s.waiting_build = False; s.mask = 0
        m = s.bm = s.zero(0x300); s.maps = s.zero(SIZE * n); s.count = n; s.w(s.cells[G_BANC], m); s.w(s.cells[G_ARES], 0); s.w(m + 0x20, s.heap); u.mem_write(m + 0x140, struct.pack('<I', n)); s.w(m + 0x148, s.maps)
        for i in range(n):
            e = s.maps + SIZE * i; s.w(e + 0x28, s.zero(0x100)); u.mem_write(e + 0x30, struct.pack('<I', 0x100)); s.w(e + 0x138, s.zero(0x100)); u.mem_write(e + 0x140, struct.pack('<I', 0x100)); u.mem_write(e + 0x278, struct.pack('<I', NONE)); s.w(e + 0x288, 0xffffffffffffffff, 0xffffffffffffffff)
        k = len(s.sets); t = s.zero(4 * k); u.mem_write(t, struct.pack('<%dI' % k, *[0xfffffffe] * k)); u.mem_write(m + 0x150, struct.pack('<I', k)); s.w(m + 0x158, t); s.w(m + 0x160, s._obj('bthread')); u.mem_write(m + 0x1a8, struct.pack('<3f', *[float('nan')] * 3)); u.mem_write(m + 0x250, struct.pack('<I', 8)); s.w(m + 0x218, s._qt('maker'))
        s.unit = s.zero(0x100); u.mem_write(s.unit + 0xc, struct.pack('<I', 0xe)); u.mem_write(s.unit + 0xd2, b'\1'); s.trace.clear(); s.seen.clear(); s.show()
    def step(s, a):
        n = a[0]
        if n[0] != ':': super().step(a); return
        u = s.u; n = n[1:]; v = a[1:]; I = lambda i: int(v[i]); m = s.bm; res = None; path = lambda i: s.put(struct.pack('<2Q', s.put(v[i].encode() + bytes(8)), 0)); signed = lambda x: struct.unpack('<i', struct.pack('<I', x & 0xffffffff))[0]; which = lambda i: (setattr(s, 'mask', I(i)), s._obj('which'))[1]
        if n == 'files': s.files = list(v[0])
        elif n == 'file': s.set_file(s.maps + SIZE * I(0), v[1])
        elif n == 'find': res = signed(s.call(FIND, m))
        elif n == 'ask': res = signed(s.call(ASK, m, I(0) & 0xffffffff, I(2), 1, path(1), 0))
        elif n == 'shared': res = signed(s.call(SHARED_GROUPS if I(3) else SHARED, m, I(0) & 0xffffffff, I(2), path(1), 0))
        elif n == 'add': res = s.call(ADD, m, I(0)) & 1
        elif n == 'unload': res = s.call(UNLOAD, m, I(0)) & 1
        elif n == 'invalidate': res = s.call(INVALIDATE_MAP, m, I(0), I(1)) & 1
        elif n == 'later': b = s.zero(0x20); res = s.call(ASK_UNLOAD, m, b) & 1
        elif n == 'own': s.call(OWN, m, which(0)); s.forget()
        elif n == 'set': s.call(OF_SET, m, I(0), which(1)) if v[1] != '-' else s.call(ALL_OF_SET, m, I(0)); s.forget()
        elif n == 'all': s.call(ALL, m, 0); s.forget()
        elif n == 'calc': s.call(B_CALC, m)
        elif n == 'thread':
            if not s.bmail and s.waiting_build: s.bmail.append(BUILD)
            while s.bmail: s.waiting_build = False; x = s.bmail.pop(0); s.call(B_THREAD, m, s.q(m + 0x160), x)
        elif n == 'position': u.mem_write(m + 0x1a8, struct.pack('<3f', float(v[0]), 0, float(v[1])))
        elif n == 'refs': u.mem_write(s.sets[I(0)] + 0x18, struct.pack('<I', I(1)))
        elif n == 'deletions': s.call(DELETIONS, s.pm, 0)
        else: raise Exception(n)
        s.forget()
        if res is not None: s.log('gives', res)
        s.show()
    def forget(s): s.has_groups = {i for i in s.has_groups if s.d(s.maps + SIZE * i + 0x278) != NONE}
    def show(s):
        if s.quiet: return
        L = {}; m = s.bm; t = s.q(m + 0x158); f = s.d(m + 0x250)
        for i in range(s.count):
            e = s.maps + SIZE * i; L['m%d' % i] = '%x %d %d %d %d %d' % (s.d(e + 0x2d8), s.b(e) >> 1 & 1, s.i(e + 0x278), s.i(e + 0x27c), s.b(e + 0x280), s.b(e + 0x281))
        L['sets'] = ' '.join(str(s.i(t + 4 * i)) for i in range(len(s.sets))); L['done'] = f >> 3 & 1; L['next'] = '%08x %08x' % (s.d(m + 0x1a8), s.d(m + 0x1b0)) if s.d(m + 0x1a8) != 0x7fc00000 else '-'; L['bmail'] = ' '.join({BUILD: 'build', EXTRA: 'unload'}[x] for x in s.bmail) or '-'; L['placement'] = '%x' % s.d(s.pl + 0x11c)
        for i, q in enumerate(s.sets): L['s%d' % i] = '%x %d %d %d' % (s.d(q + 0x60), s.d(q + 0x10), s.d(s.q(s.ai_mgr + 8) + 0x20 * i), s.i(q + 0x18))
        for k, v in L.items():
            if s.seen.get(k) != v: s.seen[k] = v; s.trace.append('. %s %s' % (k, v))

LEFT_OUT = {'emptying', 'searched', 'forgotten', 'collision', 'nav', 'visibility', 'leave'}       # those are in placementreference.py

def case(e, out, r, length):
    n = r.choice([2, 3, 5, 8]); k = r.choice([1, 2, 4]); more = r.choice([0, 0, 1, 2]); kinds = [r.randrange(3) for _ in range(k + more)]; txt = ['200.%d.40' % x for x in kinds]
    v = [str(n), '-200,-160,200,160', '40', '400', '60,30,10', '40', '5', '1', '256', ';'.join(txt[:k]), ';'.join(txt[k:]) or '-', '40', '4', '1', '0,0,0,0', '0']; out.append('case\t' + ' '.join(v)); e.begin(v); out.extend(e.trace)
    def do(*a):
        a = [str(x) for x in a]; e.trace.clear(); out.append('> ' + ' '.join(a))
        try: e.step(a)
        except Exception as x: out.pop(); raise Crash(str(x))
        out.extend(x for x in e.trace if x.split()[0] not in LEFT_OUT)
    state = lambda i: e.d(e.maps + SIZE * i + 0x2d8) & 7
    own = [i for i in range(k + more) if r.random() < .6] ; shared = [i for i in range(k + more) if i not in own]; calm = r.random() < .3
    for t in range(length):
        x = r.random(); i = r.randrange(n + (r.random() < .02)); path = r.randrange(len(MAPS))
        if t % 5 == 0: do(':files', ''.join(r.choice('rrrrrrppmx') for _ in range(4)))
        if x < .16: do(':ask', r.choice([-1, i]), path, r.choice([kinds[j] for j in own] or [3]) if r.random() < .95 else 3)
        elif x < .24 and shared: do(':shared', r.choice([-1, i]), path, r.choice(shared), int(r.random() < .4))
        elif x < .27: do(':add', i)
        elif x < .35: do(':unload', i)
        elif x < .39: do(':invalidate', i, r.choice([0, 1, 2]))
        elif x < .58: do(':calc')
        elif x < .75: do(':thread')
        elif x < .80:
            i = min(i, n - 1)
            if state(i) == 2 and not e.b(e.maps + SIZE * i) & 8: do(':file', i, r.choice('rrrpm'))
        elif x < .84: do(':refs', r.randrange(k + more), r.choice([0, 0, 1, 2]))
        elif x < .90: do(':deletions')
        elif x < .915: do(':position', r.randrange(-90, 90), r.randrange(-90, 90))
        elif x < .93: do(':find')
        elif x < .95: do('mode', r.choice(['c000', '4000', '8000', '0']), r.choice(['0', '0', '4000', '8000']))
        elif calm: continue
        elif x < .965: do(':own', r.choice([255, r.randrange(256)]))
        elif x < .98 and shared: do(':set', r.choice(shared), r.choice(['-', 255, r.randrange(256)]))
        elif x < .99: do(':later')
        else: do(':all')

if __name__ == '__main__':
    P.load_image(sys.argv[1]); R = sys.argv[2]; T, F = table_files(R), romfs_files(R); e = BancExe(T, **F); e.run(); cases = int(sys.argv[4]) if len(sys.argv) > 4 else 500; r = random.Random(int(sys.argv[5]) if len(sys.argv) > 5 else 7); t = time.time(); out = []; ended = 0; why = {}
    for i in range(cases):
        try: case(e, out, r, r.choice([30, 90, 200]))
        except Crash as x: ended += 1; why[str(x)[-60:]] = why.get(str(x)[-60:], 0) + 1
        if i % 50 == 0: print(i, len(out), '%.0f s' % (time.time() - t), flush=True)
    with gzip.GzipFile(sys.argv[3], 'wb', mtime=0) as z: z.write(('\n'.join(out) + '\n').encode())
    print('%d cases, %d lines, %.0f s; %d ended early %s' % (cases, len(out), time.time() - t, ended, why))
