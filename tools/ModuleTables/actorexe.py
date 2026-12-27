# Runs actors of the TotK 1.2.1 exe under Unicorn: engine::actor::ActorBase with its own constructor and methods, on the process manager of procexe.py, in whole frames.
# Made up are what surrounds it: components (a method table that is recorded, with the fields that ActorBase itself looks at), PreActors, what the placement answers,
# and the methods that exist for the classes above it (the names in the exe end with "_").
import math
from procexe import *
import sdkmath

ACTOR_CTOR, ACTOR_TABLE, NEXT_NUMBER, NUMBER_GUARD = 0x7100be7380, 0x71045fe1d8, 0x7104722778, 0x7104722780
G_TRANSCEIVER, G_PRE_MGR, G_ACTOR_MGR, G_TRAVERSER = 0x710462e1b0, 0x710462e3c8, 0x710462e3f8, 0x710462fce0
RATE_GET, REQUEST_FADE = 0x7101621854, {'fadeDelete': 0x7100ccc910, 'fadeSleep': 0x7100bae90c, 'fadePause': 0x7100842d3c, 'cancelFade': 0x710163f2b0}
SET_POSITION, SET_ROTATION, SET_SCALE, SET_HOME, PUSH_MASK, ERASE_MASK, DRAW_SKIP, UNDRAW_SKIP = 0x7100e8daf0, 0x7100e655d8, 0x7100e4d1f4, 0x7101616748, 0x71008aa77c, 0x71007fc9e0, 0x710085d6f0, 0x710083b024
FORCE_MATRIX, SET_TRANSFORM, SET_DIRECT, SET_HOME_POSITION, UNIGNORE_FAR, EVENT_ABILITY, LEAVES, LOD_SKIPS = 0x71006ba86c, 0x71014d5880, 0x7100860020, 0x7102452de4, 0x71010bcc2c, 0x71024534cc, 0x7102453040, 0x710083ef60
CHARACTER = 0x7100ded774, 0x71013353d8, 0x7100f6898c, 0x71014d5924, 0x7100f6897c        # what setTransform calls for a body that walks by itself: the direction, and four that stop it
PAUSE_FAR, UNPAUSE_FAR, MAKE_PAIR = 0x710140848c, 0x7100aee7cc, 0x7100ae2790
AT, CT = 0x7900000000, 0x7a00000000          # traps: methods of actors, and of components (0x400 for each slot)
HOOKS = {0x158: 'accessor', 0x160: 'initializeActor', 0x170: 'reset', 0x178: 'reinitialize', 0x1a8: 'sleepCalc', 0x1b8: 'rate', 0x1c8: 'preCalcAI', 0x1d0: 'postCalcAI', 0x1d8: 'postSensorCalcAI', 0x1e0: 'postMatrixCalcAI', 0x1e8: 'afterAnimation',
         0x1f0: 'leaveAI', 0x1f8: 'requestDraw', 0x208: 'isReady', 0x210: 'isIgnitable', 0x218: 'onDelete', 0x220: 'onSleep', 0x228: 'onPause', 0x230: 'onCancelPause', 0x238: 'onRequestDelete', 0x240: 'onRequestCancelDelete', 0x248: 'onRequestSleep',
         0x250: 'onRequestCancelSleep', 0x258: 'onRequestPause', 0x260: 'onRequestCancelPause', 0x268: 'factory', 0x290: 'isValidPresence', 0x298: 'isDisable', 0x2a0: 'fix', 0x2a8: 'onCancelFadePause', 0x128: 'wantsSleep'}
COMMON = {0x18: 'dispose', 0x58: 'finalize', 0x60: 'postInitialize', 0x68: 'reset', 0x70: 'scale', 0x78: 'sleep', 0x80: 'pause', 0x88: 'cancelPause', 0xe0: 'preFinalize'}
OWN = {(0, 0xe8): 'calc', (0, 0xf0): 'postCalc', (0, 0xf8): 'get', (0, 0x100): 'teleports', (1, 0xe8): 'model', (14, 0xe8): 'postCalc', (14, 0x140): 'active', (14, 0x180): 'pause', (14, 0x188): 'unpause', (19, 0xe8): 'calc'}
# functions of components that ActorBase calls directly: slot, name
DIRECT = {0x7100aa398c: (10, 'commitPlacement'), 0x7100639c98: (10, 'calcGraphics'), 0x7102454db4: (10, 'preUpdateMatrix'), 0x710140506c: (10, 'updateMatrixSensor'), 0x7100843160: (10, 'updateCharacterController'), 0x710089822c: (10, 'updateGraphicsMatrix'),
          0x7100b240ec: (10, 'updateRigidBodyMatrix'), 0x7102455bd8: (10, 'postSensor'), 0x7100dded3c: (10, 'pausePhysics'), 0x71008aa924: (10, 'unpausePhysics'), 0x71008ae878: (10, 'forceSetMatrix'), 0x7100e8db80: (10, 'setPosition'), 0x7100e656a0: (10, 'setRotation'),
          0x71006333c8: (8, 'calc'), 0x7100d283fc: (8, 'calc'), 0x71014012a4: (8, 'calcRetarget'), 0x71024553e8: (8, 'postCalc'), 0x7100632e48: (8, 'postCalc2'), 0x7100832640: (1, 'applyAnimation'), 0x710064d388: (1, 'updateWorldMatrix_'), 0x7100823060: (1, 'updateWorldMatrix'),
          0x7102454a50: (18, 'calcAI'), 0x710081dee4: (16, 'postCalc'), 0x71008321e8: (13, 'postCalc'), 0x7100849b54: (13, 'requestCalc'), 0x71008ac5d8: (13, 'pause'), 0x71008ab844: (13, 'unpause'), 0x71008abce4: (16, 'unpause')}
JUDGE_MAP, UPDATE_USER_STATE = 0x710246111c, (0x7101407150, 0x7101406cf8)        # of ActorBase and GameActor
RESET_VALUES, ACOSF, TIED = 0x71011ebf2c, 0x7102b176d0, 0x7100756374
STUBS = (RESET_VALUES, 0x7100eb76b0, 0x7100eb7854, PRESENTATION, 0x7100a858ac, 0x7100a85bc4, 0x7100d2c75c, 0x7100ee4f30, 0x7102af7830, 0x71012ba22c, 0x7100802df4, 0x7100936ebc, 0x71007df91c, 0x7100bc5f0c, 0x7100fb4548)
S0, S1 = UC_ARM64_REG_S0, UC_ARM64_REG_S1

class ActorExe(ProcExe):
    CTOR, TABLE, SIZE, SLOTS = ACTOR_CTOR, ACTOR_TABLE, 0x500, 32; FROM_BASE = ()
    LEFT_OUT = PLACEMENT_CALC,; HOOKED = tuple(HOOKS)
    def run(s):
        s.actors = {}; s.comp = {}; s.pre_no = {}; super().run(); u = s.u
        for b, n in ((AT, 0x10000), (CT, 0x10000)): u.mem_map(b, n); u.mem_write(b, RETURN * (n // 4))
        u.hook_add(UC_HOOK_CODE, s._atrap, begin=AT, end=AT + 0xffff); u.hook_add(UC_HOOK_CODE, s._ctrap, begin=CT, end=CT + 0xffff)
        for a in (*STUBS, *DIRECT): u.mem_write(a, RETURN)
        for a in CHARACTER: u.mem_write(a, RETURN)
        s.hook(CHARACTER[0], lambda: s.log('stop', s.no(s.moving), s.words(s.x(1), 3)))
        for a, (c, n) in DIRECT.items(): s.hook(a, lambda c=c, n=n: s._direct(c, n))
        s.hook(0x7100d2c75c, lambda: s.ret(1)); s.hook(0x71012ba22c, lambda: s.log('resetAutoAnimation', s.no(s.x(0)))); s.hook(0x7100802df4, lambda: s.log('visibility', s.pre_no.get(s.x(1), '?')))
        sdkmath.use(s)
        u.mem_write(TIED, RETURN); s.hook(TIED, lambda: s.ret(s.tied[s.x(0)]))
        for a in UPDATE_USER_STATE: u.mem_write(a, RETURN); s.hook(a, lambda: s.log('updateUserState', s.no(s.x(0)), '%x' % (s.x(1) & 0xffffffff)))        # a PreActor of its own needs the real PreActorMgr
        s.hook(RESET_VALUES, lambda: s.log('c0 resetValues'))
        s.hook(0x7100936ebc, lambda: s.log('disable', s.pre_no[s.x(0)])); s.hook(0x71007df91c, lambda: s.ret(1)); s.hook(0x7100bc5f0c, lambda: s.log('register')); s.hook(0x7100fb4548, lambda: s.log('unregister'))
        for g in (G_TRANSCEIVER, G_PRE_MGR, G_ACTOR_MGR, G_TRAVERSER): setattr(s, 'o%x' % g, s.zero(0x200))
        p = s.u.mem_read; s.cells = {g: s.q(g) for g in (G_TRANSCEIVER, G_PRE_MGR, G_ACTOR_MGR, G_TRAVERSER, G_PLACEMENT)}
        s.actor_creator = s.zero(0x80); u.mem_write(s.actor_creator, bytes(p(s.creator, 0x80))); s.w(s.actor_creator + 56, s.CTOR); u.ctl_flush_tb()
        s.mark = s.pool, s.q(s.heap + 0x40); s.boot_heaps = {h: list(v) for h, v in s.heaps.items()}; return s
    def start(s, *size):
        super().start(*size); u = s.u; s.actors = {}; s.comp = {}; s.pre_no = {}; s.pres = []; s.far_groups = {}; s.ties = {}; s.tied = {}; s.groups = []
        t, pm, am, tr = (s.zero(0x200) for _ in range(4)); s.w(t + 0x78, t + 0x78); s.w(t + 0x80, s.zero(0x40)); s.w(pm + 8, s.zero(0x100)); s.set = s.zero(64 * 0x100); q = s.zero(0x68); u.mem_write(q, struct.pack('<IIQI', 64, 0, s.set, 64)); s.w(pm + 0xb0, q); u.mem_write(pm + 0xa8, struct.pack('<I', 1)); i = s.zero(0x40); s.w(i, s._vt(AT + 0x800)); s.w(am, i); s.am, s.tr = am, tr; s.w(am + 0x78, s.zero(8 * 61)); s.w(am + 0x80, s.zero(8 * 61)); u.mem_write(am + 0x8c, struct.pack('<I', 61)); s.w(am + 0xb0, s.zero(4 * 0x30)); u.mem_write(am + 0xb8, struct.pack('<I', 4)); s.w(am + 0xc8, s.zero(0x400)); u.mem_write(am + 0xd0, struct.pack('<I', 0x40))
        for g, o in ((G_TRANSCEIVER, t), (G_PRE_MGR, pm), (G_ACTOR_MGR, am), (G_TRAVERSER, tr)): s.w(s.cells[g], o)
        s.w(s.cells[G_PLACEMENT], s.placement); s.w(NEXT_NUMBER, 0); u.mem_write(NUMBER_GUARD, b'\1')
        e = s.zero(16 * 0x2e0); s.w(tr + 0x148, e); u.mem_write(tr + 0x140, struct.pack('<I', 16)); m = s.zero(0x40); s.w(tr + 0x158, m); u.mem_write(tr + 0x150, struct.pack('<I', 16))
        for k in range(16): u.mem_write(m + 4 * k, struct.pack('<i', k)); u.mem_write(e + 0x2e0 * k + 0x278, struct.pack('<i', k)); u.mem_write(e + 0x2e0 * k + 0x2d8, struct.pack('<i', 5 if k % 5 == 4 else k % 5))
        s.factory_engine = s.zero(0x40); u.mem_write(s.factory_engine, struct.pack('<I', 23)); s.factory_game = s.zero(0x40); u.mem_write(s.factory_game, struct.pack('<I', 9)); s.w(s.factory_game + 0x20, s.factory_engine)
        u.mem_write(s.info + 0x14, struct.pack('<I', 2)); pf = s.q(G_VFR)
        for k in range(16): u.mem_write(pf + 0x88 + 8 * k, struct.pack('<ff', 1, float('nan')))
    def _m34(s, f): return s.put(struct.pack('<12f', *f[3:6], f[0], *f[6:9], f[1], *f[9:12], f[2]))        # place and rotation as the exe has them in one
    def _heap(s, off):
        if off in (0x10, 0x78, 0x80, 0x88, 0x90): s.ret(0); return       # how big it is, and what is left: only asked for the log
        super()._heap(off)
    def _tie(s, g, m, o):
        """The parts of phive's constraint group that ActorMgr reads: a list of nodes, whose bodies lead to a link to the actor."""
        for h in s.ties.values(): h['nodes'] = [x for x in h['nodes'] if x[1] != o]
        t = s.ties.setdefault(g, dict(at=s.zero(0x60), nodes=[])); n, a, b, w, x = (s.zero(0x120) for _ in range(5)); s.w(n + 0x40, a); s.w(a + 0x58, b); s.w(b + 0x110, w); s.w(w, s._vt(AT + 0xe00)); s.w(w + 0x10, x); s.w(x + 8, o)
        t['nodes'].append((n, o)); q = s.q(m + 0x20)
        if not q: q = s.zero(0x160); s.w(m + 0x20, q); s.w(q + 0x150, q + 0x10)       # phive's controllers: only the main body
        d = bytes(s.u.mem_read(o + 0x2b4, 48)); s.u.mem_write(q + 0x10 + 0x98, b''.join(d[12 + 12 * i:24 + 12 * i] + d[4 * i:4 + 4 * i] for i in range(3)))
        s.tied[q + 0x10] = t['at']
        for h in s.ties.values():
            q = [y[0] for y in h['nodes']]; e = h['at'] + 0x40; s.w(h['at'] + 0x48, q[0] if q else e)
            for y, z in zip(q, q[1:] + [e]): s.w(y + 8, z)
    def _vt(s, base, n=0x40): t = s.zero(8 * n); s.w(t, *[base + 8 * i for i in range(n)]); return t
    # --- what is made up ---
    def new_actor(s, v):
        """no, components, priority, PreActor flags, index, presence object, area, far group, name, rate index, starts asleep, bits 8 and 9 of its flags, place"""
        no, comps, pr, flags, index, presence, area, far, name, rate, asleep, begin, place = v; u = s.u; p = s.set + 0x100 * len(s.pres); info = s.zero(0x100); k = len(s.pres); s.pre_no[p] = k; s.pres.append(p)
        u.mem_write(info + 0xbf, bytes([4 if int(pr) & 8 else 0])); s.w(p + 0x18, info); u.mem_write(p + 0x98, struct.pack('<I', int(flags, 16))); u.mem_write(p + 0xa4, struct.pack('<i', int(index))); u.mem_write(p + 0x40, bytes.fromhex(place)); u.mem_write(p + 0x70, struct.pack('<3f', 1, 2, .5))
        if presence == '1': o = s.zero(16); s.w(o, s._vt(AT + 0xc00)); s.w(p + 0x80, o); s.pre_no[o] = k
        if area != '-': o = s.zero(0x100); a, b = area.split('.'); u.mem_write(o + 0xb8, bytes([int(a), 0, int(b)])); s.w(p + 0xd8, o)
        if far != '-': g = s.far_groups.get(far) or s.zero(0x60); s.far_groups[far] = g; s.w(p + 0xe8, g)
        s.creating_actor = dict(pre=p, comps=[int(x) for x in comps.split(',')] if comps != '-' else [], rate=int(rate), begin=int(begin))
        # the request, as ProcExe.new makes it
        r = s.zero(0x170); f = s.zero(16); nm = s.zero(0x20); u.mem_write(nm, name.encode()); t = lambda o: (lambda q: (s.w(q, *[PT + o + 8 * i for i in range(8)]), q)[1])(s.zero(0x40))
        s.w(f, t(0x240)); s.w(r, f, 0, s.actor_creator); s.w(r + 0x18, nm, int(pr) & 7, 0, 0, 0x1000); u.mem_write(r + 0x18 + 0x28, bytes([int(asleep), 0, 0, 0, 1])); s.creating_actor['name'] = nm; s.w(r + 0xa0, nm); u.mem_write(r + 0xa8, struct.pack('<I', 0x40))
        s.w(r + 0xf0, t(0x700)); s.w(r + 0x110, t(0x740)); s.w(r + 0x140, t(0x780)); d = s.zero(16); s.w(d, t(0x7c0)); s.w(r + 0x160, d); s.requests[r] = dict(noheap=False, jobs=[], sleepjob=None, actor=s.creating_actor)
        o = s.call(FROM_REQUEST, s.mgr, r); s.log('gives', s.proc_no[o] if o else -1); s.call(ARG_END, r + 0x18)
    def _ptrap(s, u, a, z, ud):
        k = a - PT; c = getattr(s, 'creating', {}).get('actor') if k in (0x200, 0x208, 0x700) else None
        if c and k == 0x200: o = s.zero(s.SIZE); s.procs.append(o); s.proc_no[o] = len(s.procs) - 1; s.actors[o] = c; u.reg_write(X[0], o); return
        if c and k == 0x208:
            o = s.x(19); t = s.zero(0x300); u.mem_write(t, bytes(u.mem_read(s.TABLE, 0x2f8)))
            for f in s.FROM_BASE: s.w(t + f, s.q(ACTOR_TABLE + f))
            for f in s.HOOKED: s.w(t + f, AT + f)
            for f in (0x38, 0x40, *SILENT_P): s.w(t + f, PT + f)
            s.w(o, t); s.log('made', s.proc_no[o], 'id', s.i(o + 0x10), 'link', int(s.q(o + 0x1a8) != 0)); return
        if k in (0x38, 0x40) and s.x(0) in s.actors: s.w(s.actors[s.x(0)]['pre'] + 0x20, 0)        # what the destructor 0x7100fb41b0 does
        if c and k == 0x700:
            o = s.x(1); s.w(o + 0x370, c['pre']); s.w(o + 0x218, c['name']); u.mem_write(o + 0x440, struct.pack('<I', s.i(o + 0x440) | c['begin'] << 8)); s.log('created', s.proc_no[o], s.x(2) & 1); return
        super()._ptrap(u, a, z, ud)
    def f(s, *r): return ['%08x' % (s.u.reg_read(x) & 0xffffffff) for x in r]
    def _atrap(s, u, a, z, ud):
        k = a - AT; s.pc_set = False
        if k == 0xe00: s.ret(s.q(s.x(0) + 0x10)); return       # user data of a body, asked for the link to the actor
        if k >= 0xc00:      # the presence object
            i = s.pre_no[s.x(0)]; k -= 0xc00
            if k == 0x38: s.log('calculates', i, s.x(1) & 1); return
            n = {0x20: 'present', 0x28: 'sleeps', 0x40: 'kept'}[k]; d = s.answer(); v = int(d < 7 if k == 0x20 else d >= 8 if k == 0x28 else d >= 5); s.log(n, i, v); s.ret(v); return
        if k >= 0x800:      # the placement
            k -= 0x800; n = {0x60: 'wanted', 0x70: 'near', 0x78: 'far'}[k]; d = s.answer(); v = int(d >= 7 if k == 0x78 else d < 8); s.log(n, s.pre_no[s.x(1)] if k == 0x60 else s.proc_no[s.x(1)], v); s.ret(v); return
        o = s.x(0); i = s.proc_no[o]; n = HOOKS[k]
        if n == 'accessor': q = s.zero(16); s.w(q, s._vt(PT + 0x500)); s.ret(q); return
        if n == 'rate': s.ret(s.actors[o]['rate']); return
        if n == 'factory': s.ret(s.factory_game); return
        if n == 'initializeActor': d = s.answer(); s._components(o); s.log(n, i, int(d < 9)); s.ret(int(d < 9)); return
        if n in ('isReady', 'isIgnitable', 'isValidPresence', 'isDisable'): v = int(s.answer() < {'isReady': 6, 'isIgnitable': 7, 'isValidPresence': 6, 'isDisable': 5}[n]); s.log(n, i, v, *([s.x(1) & 0xffffffff] if k == 0x298 else [])); s.ret(v); return
        if n == 'wantsSleep':
            v = int(s.answer() >= 8); s.log(n, i, v); s.ret(v)
            if v: u.mem_write(s.x(1), struct.pack('<I', 5))
            return
        if n == 'fix':
            d = s.answer(); v = int(d == 8); s.log(n, i, v, *s.f(S0), *s.matrix(s.x(1))); s.ret(v)
            if v: u.mem_write(s.x(1) + 12, struct.pack('<f', 7.5))
            return
        if n == 'onRequestCancelSleep': s.log(n, i, s.i(s.x(1)), int(s.x(2) != 0)); s._act(); return
        if n.startswith('onRequest'): s.log(n, i, s.x(1) & 0xffffffff); s._act(); return
        if n.endswith('CalcAI'): s.log(n, i, *s.f(S0, S1)); s._act(); return
        if n == 'afterAnimation': s.log(n, i, *s.f(S0)); return
        s.log(n, i); s._act()
    def matrix(s, a): return ['%08x' % v for v in struct.unpack('<12I', s.u.mem_read(a, 48))]
    def _components(s, o):
        """What initializeActor_ would leave behind."""
        u = s.u; c = s.actors[o]; q = bytes(u.mem_read(c['pre'] + 0x40, 60)); u.mem_write(o + 0x2b4, q); u.mem_write(o + 0x284, q[:48]); u.mem_write(o + 0x320, bytes(48)); n = s.SLOTS; arr = s.zero(8 * n); own = s.zero(n); order = []; u.mem_write(own, b'\xff' * n)
        for x in c['comps']:
            m = s.zero(0x400); s.w(m, s._vt(CT + x * 0x400, 0x40)); s.comp[m] = x, s.proc_no[o]; s.w(m + 0x10, o); s.w(arr + 8 * x, m); u.mem_write(own + x, bytes([x])); order.append(x)
            if x == 0: b = s.zero(0x40); s.w(m + 0x10, b)
            if x == 1: g = s.zero(0x400); e = s.zero(0x40); s.w(g + 0x28, e); s.w(e, s.zero(0x40)); s.w(m + 0x100, g); s.comp[g] = s.comp[m]
            if x == 8: e = s.zero(0x40); k = s.zero(0x200); s.w(m + 0x18, e); s.w(e + 0x18, k); s.comp[k] = s.comp[m]; u.mem_write(m + 0x98, struct.pack('<f', 1.5))
            if x == 10: s.w(m + 0x38, o)
            if x == 13: u.mem_write(m + 0x88, struct.pack('<I', 4))
            if x == 22: d = s.zero(0x200); p = s.zero(0x200); i = s.pre_no[c['pre']]; s.w(m + 0x18, d); s.w(d + 0x150, p); u.mem_write(p + 0xbd, b'\1'); u.mem_write(p + 0x9c, bytes([i % 3 == 0])); u.mem_write(p + 0xe2, b'\1'); u.mem_write(p + 0xad, bytes([i % 2]))        # LODParam with its own AlwaysForbidCalcOnSleepJob and IsFixPostCalcJobInterval
        if 23 in c['comps']: s.w(arr + 8 * 24, s.q(arr + 8 * 23)); u.mem_write(own + 24, bytes([23]))
        q = s.put(bytes(order)); s.w(o + 0x220, n, arr, n, own, len(order), q); u.mem_write(o + 0x250, bytes([len(order)])); c['arr'] = arr
    def _ctrap(s, u, a, z, ud):
        k = a - CT; x, k = k >> 10, k & 0x3ff; m = s.x(0); assert m in s.comp, hex(a); _, i = s.comp[m]; s.pc_set = False
        n = OWN.get((x, k)) or COMMON.get(k)
        if not n: raise Exception('component %d method %x' % (x, k))
        if n == 'model': s.ret(s.q(m + 0x100)); return
        if x == 22 and n == 'reset': u.mem_write(m + 0xb8, bytes(4))       # as its own onReset (0x7100d39708)
        if n == 'get':
            d = s.answer(); v = int(d == 8); s.log('c%d' % x, n, i, v); s.ret(v)
            if v: u.mem_write(s.x(1), struct.pack('<12f', *s.moved))
            return
        if n == 'teleports': v = s.answer() & 1; s.log('c%d' % x, n, i, v); s.ret(v); return
        if n == 'preFinalize': v = int(s.answer() < 7); s.log('c%d' % x, n, i, v); s.ret(v); return
        more = []
        if n == 'scale': more = [*s.words(s.x(1), 3).split(' '), *s.words(s.x(2), 3).split(' ')]
        elif n == 'active': more = [s.x(1) & 1]
        elif x in (0, 19) and k == 0xe8: more = s.f(S0)
        elif x == 0 and k == 0xf0: more = [*s.f(S0), *s.matrix(s.x(2))]
        s.log('c%d' % x, n, i, *more)
    def _direct(s, c, n):
        m = s.x(0); i = s.comp[m][1] if m in s.comp else '?'; more = []
        if n == 'commitPlacement': more = [s.x(1) & 1]
        elif n in ('setPosition', 'setRotation'): v = int(s.answer() >= 6); s.ret(v); more = [s.x(2) & 1, v]
        elif c == 8 and n == 'calc': more = s.f(S0)
        elif n == 'postCalc' and c == 16: more = s.f(S0)
        elif n in ('postCalc2',): return
        elif n == 'postCalc' and c == 8: more = [s.x(1) & 1]
        elif n == 'calcAI': more = [s.x(1) & 0xff, *s.f(S0, S1)]
        elif n == 'preUpdateMatrix': more = [*s.matrix(s.x(1)), *s.matrix(s.x(2))]
        elif n in ('calcGraphics', 'updateMatrixSensor', 'updateCharacterController', 'updateGraphicsMatrix', 'postSensor'): more = [*s.f(S0, S1), *([s.x(4) & 1, s.x(6) & 1] if n == 'updateGraphicsMatrix' else [])]
        elif n == 'updateRigidBodyMatrix': more = [*s.matrix(s.x(1)), *s.matrix(s.x(2))]
        elif n == 'forceSetMatrix': v = int(s.answer() >= 6); s.ret(v); more = [*s.matrix(s.x(1)), s.x(2) & 1, v]
        elif n in ('pausePhysics', 'unpausePhysics'): more = ['%x' % s.i(s.x(1))]
        if n == 'unpause' and c == 16: s.u.mem_write(m + 0x10, struct.pack('<H', s.i(m + 0x10) & 0xfffd)); return
        s.log('c%d' % c, n, i, *more)
    # --- steps ---
    def step(s, a):
        k, *v = a; n = lambda i: int(v[i]); u = s.u; s.budget = 6; fl = lambda t: struct.unpack('<%df' % (len(t) // 8), bytes.fromhex(t)); live = k in STEPS and s.live(n(0)); o = s.procs[n(0)] if live else 0
        if k == 'actor': s.new_actor(v)
        elif k == 'moved': s.moved = fl(v[0]); return
        elif k == 'interval': u.mem_write(s.info + 0x14, struct.pack('<I', n(0))); return
        elif k == 'raterow': u.mem_write(s.q(G_VFR) + 0x88 + 8 * n(0), struct.pack('<ff', fl(v[1])[0], float('nan'))); return
        elif k in STEPS and not live: return
        elif k == 'pos' or k == 'rot' or k == 'scale': p = s.put(struct.pack('<%df' % len(fl(v[1])), *fl(v[1]))); s.call({'pos': SET_POSITION, 'rot': SET_ROTATION, 'scale': SET_SCALE}[k], o, p, n(2) if k != 'scale' else 0)
        elif k == 'home': q = fl(v[1]); s.call(SET_HOME, o, s.put(struct.pack('<3f', *q[:3])), s.put(struct.pack('<9f', *q[3:])))
        elif k == 'force': s.call(FORCE_MATRIX, o, s._m34(fl(v[1])), n(2))
        elif k == 'teleport':
            m = s.q(s.q(o + 0x228) + 80) if s.q(o + 0x228) else 0; q = s.q(m + 0x20) if m else 0; s.moving = o
            if q: s.w(q + 0x10, s.zero(16))
            s.call(SET_TRANSFORM, o, s._m34(fl(v[1])))
            if q: s.w(q + 0x10, 0)
        elif k == 'direct': u.reg_write(S0, struct.unpack('<I', bytes.fromhex(v[1]))[0]); s.call(SET_DIRECT, o, s._m34(fl(v[2])))
        elif k == 'homepos': s.call(SET_HOME_POSITION, o, s.put(bytes.fromhex(v[1])))
        elif k == 'unignore': s.call(UNIGNORE_FAR, o)
        elif k == 'skip': s.call(DRAW_SKIP if n(1) else UNDRAW_SKIP, o)
        elif k == 'use': d = s.q(o + 0x1a8); d and s.call(INC_MASK if n(1) else DEC_MASK, d + 0x50, 8)
        elif k == 'asks':
            f = s.zero(16); r = s.call(EVENT_ABILITY, o, n(1)) & 0xffffffff; x = s.call(LEAVES, o, n(1), f) & 1; s.log('r', r, x, s.b(f), s.call(LOD_SKIPS, o) & 1)
        elif k == 'mask': s.call(PUSH_MASK, o, int(v[1], 16), int(v[2], 16))
        elif k == 'unmask': s.call(ERASE_MASK, o, int(v[1], 16))
        elif k == 'pre': p = s.q(o + 0x370); f = s.i(p + 0x98) & 0xffffffff; u.mem_write(p + 0x98, struct.pack('<I', f ^ int(v[1], 16)))
        elif k == 'bits': u.mem_write(o + 0x440, struct.pack('<I', (s.i(o + 0x440) & 0xffffffff) ^ int(v[1], 16)))
        elif k == 'state': u.mem_write(o + 0x444, struct.pack('<I', (s.i(o + 0x444) & ~int(v[1], 16) | int(v[2], 16)) & 0xffffffff))
        elif k == 'fades':
            m = s.q(s.q(o + 0x228) + 16) if s.q(o + 0x228) else 0
            if m: u.mem_write(m + 0xb8, bytes([n(1)]))
        elif k == 'xlink':
            m = s.q(s.q(o + 0x228) + 0x68) if s.q(o + 0x228) else 0
            if m: u.mem_write(m + 0x88, struct.pack('<I', n(1)))
        elif k == 'lod':        # what this component found out: bits of +0xb0, +0xbc, +0xbf, +0xae, +0x83, +0x5c
            m = s.q(s.q(o + 0x228) + 0xb0) if s.q(o + 0x228) else 0
            if m: s.w(m + 0xb0, s.q(m + 0xb0) & ~LOD_BITS | int(v[1], 16)); u.mem_write(m + 0xbc, struct.pack('<H', int(v[2], 16))); u.mem_write(m + 0xbf, bytes([n(3)])); u.mem_write(m + 0xae, bytes([n(4)])); u.mem_write(m + 0x83, bytes([n(5)])); u.mem_write(m + 0x5c, struct.pack('<I', int(v[6], 16)))
        elif k == 'event':
            m = s.q(s.q(o + 0x228) + 0x88) if s.q(o + 0x228) else 0
            if m: u.mem_write(m + 0x20, bytes([n(1) << 4]))
        elif k in REQUEST_FADE: s.log('r', s.call(REQUEST_FADE[k], o, n(1)) & 1)
        elif k == 'judge': e = s.zero(0x300); u.mem_write(e + 0x278, struct.pack('<i', n(0))); s.call(JUDGE_MAP, s.mgr, s.put(struct.pack('<QQ', s.put(struct.pack('<II', n(1), 0)), s.put(struct.pack('<Q', e)))))      # a map goes: what happens to its actors
        elif k == 'farpause': s.call(PAUSE_FAR if n(1) else UNPAUSE_FAR, o)
        elif k == 'pair':
            if s.live(n(1)) and n(0) != n(1): l = s.zero(0x20); u.mem_write(l + 0x10, struct.pack('<iBBB', -1, 1, 0, 0)); s.call(CONNECT, l, s.procs[n(1)], 0); s.call(MAKE_PAIR, s.am, o, l)
        elif k == 'tie':        # number of the group, actors whose bodies it holds from here on
            for j in v[1].split(','):
                c = s.actors.get(s.procs[int(j)]) if s.live(int(j)) else None; m = s.q(c['arr'] + 80) if c and 'arr' in c else 0
                if m: s._tie(int(v[0]), m, s.procs[int(j)])
        elif k == 'simul':      # they begin together
            ps = [s.actors[s.procs[int(j)]]['pre'] for j in v[1].split(',')]; g = s.zero(0x30); l = s.put(struct.pack('<%dI' % len(ps), *[(p - s.set) // 0x100 for p in ps])); u.mem_write(g + 8, struct.pack('<I', len(ps))); s.w(g + 0x10, l); s.groups.append(g)
            for p in ps: s.w(p + 0xe0, g); u.mem_write(p + 0x98, struct.pack('<I', s.i(p + 0x98) & 0xffffffff | 0x10))        # it is in the set
        elif k == 'wake':       # reasons, bits of the start, its place
            q = fl(v[3]); w = s.put(struct.pack('<15f', *q) + b'\0' * 4); g = s.zero(0x60); u.mem_write(g, bytes(u.mem_read(w, 60))); u.mem_write(g + 0x48, bytes([n(2)])); s.log('r', s.call(REQUESTS['wake'], o, n(1), g) & 1)
        else: return super().step(a)
        s.show()
    def show(s):
        for o in s.actors:
            l = s.q(o + 0x130) if s.proc_no[o] not in s.dead else 0
            if l: s.job_no[s.q(l + 0x10)] = 1, s.proc_no[o], 0, 0
        super().show(); u = s.u
        for o, c in s.actors.items():
            i = s.proc_no[o]
            if i in s.dead: continue
            d = bytes(u.mem_read(o, 0x4b8)); I = lambda a: struct.unpack_from('<I', d, a)[0]; p = c['pre']; far = struct.unpack_from('<Q', d, 0x448)[0]; w = lambda a, n: ' '.join('%08x' % x for x in struct.unpack_from('<%dI' % n, d, a)); arr = struct.unpack_from('<Q', d, 0x228)[0]
            m = [s.q(arr + 8 * k) if arr else 0 for k in (2, 13, 16, 10)]
            now = {'a%d' % i: '%x %x mask %x calc %x %x no %d far %x %d rate %08x' % (I(0x440), I(0x444), I(0x3fc), d[0x4b0], d[0x4b1], I(0x3f0), far, int(s.q(o + 0x450) != 0), I(0x280)),
                   'm%d' % i: '%s home %s' % (w(0x2b4, 12), w(0x284, 12)), 'v%d' % i: '%s last %s scale %s' % (w(0x320, 6), w(0x338, 6), w(0x2e4, 3)), 'n%d' % i: '%s' % (w(0x2f0, 12)),
                   'c%d' % i: '%x %x %d %x' % (s.b(m[0] + 0xb8) if m[0] else 0, s.i(m[1] + 0x88) if m[1] else 0, s.i(m[2] + 0x10) >> 1 & 1 if m[2] else 0, s.i(m[3] + 0x48) >> 4 & 1 if m[3] else 0)}
            q = s.q(arr + 0xb0) if arr else 0
            if q: now['l%d' % i] = '%d %d %x jobs %s' % (s.q(q + 0xb0) >> 60 & 1, s.q(q + 0xb0) >> 52 & 1, s.i(q + 0xb8), ' '.join(str(s.b(s.q(s.q(o + 0x258 + 8 * j) + 0x28) + 0x12)) if s.q(o + 0x258 + 8 * j) else '-' for j in range(4)))
            for k, x in now.items():
                if s.shown_a.get(k, '') != x: s.log('=', k, x)
                s.shown_a[k] = x
        for k, p in enumerate(s.pres):
            g = s.q(p + 0xe8); a = s.q(p + 0xe0); x = '%x mark %d far %s%s place %s' % (s.i(p + 0x98) & 0xffffffff, s.q(p + 0x20) & 3, '%x' % s.q(g + 0x28) if g else '-', ' with %x %x' % (s.i(a + 0x28) & 0xffffffff, s.b(a + 0x2c) & 1) if a else '', s.words(p + 0x40, 15))
            if s.shown_a.get(-1 - k) != x: s.log('=', 'pre%d' % k, x)
            s.shown_a[-1 - k] = x
    shown_a = {}
LOD_BITS = 1 << 17 | 1 << 19 | 1 << 39 | 1 << 53 | 1 << 62
P_REQUESTS = {'mask': PUSH_MASK, 'unmask': ERASE_MASK}
import procexe; procexe.REQUESTS.update(P_REQUESTS)
STEPS = {'pos', 'rot', 'scale', 'home', 'mask', 'unmask', 'pre', 'bits', 'state', 'fades', 'xlink', 'event', 'fadeDelete', 'fadeSleep', 'fadePause', 'cancelFade', 'farpause', 'pair', 'wake', 'force', 'teleport', 'direct', 'homepos', 'unignore', 'skip', 'use', 'asks', 'lod'}
