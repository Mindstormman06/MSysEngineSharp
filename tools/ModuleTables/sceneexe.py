# Runs the scenes of the TotK 1.2.1 exe under Unicorn: engine::scene::SceneModule, IScene, game::scene::FormalScene and the three modules in which its components calculate.
# usage: sceneexe.py <image prefix> table <engine data folder> <game data folder>      which components there are, and what each does
#        sceneexe.py <image prefix> cases <output.txt.gz> <cases> <seed>               the cases for the checker
import gzip, os, random, struct, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../../MSysROMSharp/tools/ParamSchema'))
import ppexe as P
from ppexe import *

ENGINE_TABLE, GAME_TABLE = 0x710460c878, 0x7104391e10
RETURN = b'\xc0\x03\x5f\xd6'
METHODS = {0x20: 'initialize', 0x28: 'start', 0x30: 'finalize', 0x38: 'calc', 0x58: 'drawTool2D', 0x60: 'drawTool2DSuper', 0x68: 'draw3DOpa', 0x70: 'draw3DXlu'}
BASE_TABLE = {0x20: 0x7102801330, 0x28: None, 0x30: 0x7102801338, 0x38: 0x7102801340, 0x58: 0x7102801218, 0x60: 0x710280121c, 0x68: 0x7102801220, 0x70: 0x7102801224}
ASKS = {0x78: 'drawTool2D', 0x80: 'drawTool2DSuper', 0x88: 'draw3DOpa', 0x90: 'draw3DXlu'}

class Scenes(P.Exe):
    def __init__(s): super().__init__(); s.register()
    def rows(s, head):
        """index, key in SceneParam, name, what makes it, whether it is made: the lists of a class, its own first, then those of the class below."""
        lists = []; a = head
        while a: lists.append((s.i(a), s.q(a + 8))); a = s.q(a + 16)
        top = sum(n for n, _ in lists)
        for n, p in lists:
            for k in range(n): e = p + 0x28 * k; make, key, name, kind, flag = struct.unpack('<5Q', s.u.mem_read(e, 40)); yield top - n + k, s.cstr(key), s.cstr(name), make, flag & 0xff, kind
            top -= n

def table(e, head, own):
    out = ['# TotK 1.2.1. index, key in SceneParam.Components, name, 1: it is made, what it takes if the scene names no file ("-": nothing, "none": then it is not made), its method table in the exe, methods that do something']
    start = None; rows = []
    all_rows = list(e.rows(head))
    for index, key, name, make, flag, kind in all_rows[:own]:
        def run(path):
            p = e.put(struct.pack('<Q', e.put(path + b'\0'))); scene = e.put(bytes(0x1000)); at = []
            def first(u, a, z, ud):
                if not at: at.append((e.q(e.heap + 0x40) + 15) & ~15)
            h = e.u.hook_add(UC_HOOK_CODE, first, begin=e.halloc, end=e.halloc)
            try: r = e.call(make, e.heap, p, scene)
            except Exception: r = 1         # it asks the scene for more: the object is there all the same
            e.u.hook_del(h); return r and at[0]
        o = run(b''); path = None if not o else ''; o = o or run(b'Work/X.gyml'); t = e.q(o)
        if path == '': q = e.q(o + 8); path = e.cstr(q) if BASE <= q < BASE + len(P.img) or HEAP <= q < HEAP + HEAP_SIZE else ''
        # a component also goes into the slots of the classes that it is made from. None of the game does so
        ti = e.vcall(o, 8); assert [x[0] for x in all_rows if e.vcall(ti, 0, x[5]) & 1] == [index], name
        does = [n for m, n in METHODS.items() if n[0] != 'd' and e.q(t + m) != BASE_TABLE[m] and P.img[e.q(t + m) - BASE:][:4] != RETURN]
        for m, n in ASKS.items():
            f = e.q(t + m); w = struct.unpack_from('<2I', P.img, f - BASE); assert w[1] == 0xd65f03c0 and w[0] in (0x2a1f03e0, 0x52800020, 0x52800000), (name, hex(f), [hex(x) for x in w])
            if w[0] == 0x52800020: does.append(n)
        rows.append((index, key, name, flag, 'none' if path is None else path or '-', '%x' % t, ','.join(does)))
    return out + ['\t'.join(map(str, r)) for r in rows]

# --- the cases
SCENE_MODULE, SCENE_CELL, MAIN_CELL, GAME_CELL, ROM_CONFIG, JUDGE_CELL = 0x71009370e8, 0x710462e180, 0x71046398a8, 0x710462de68, 0x710463a468, 0x710462e3f8
PLAIN_SCENE, FORMAL_SCENE, REQUEST, LOAD, DRAWS = 0x71024b259c, 0x71010d4fe4, 0x7100938468, 0x71011ec7e0, (0x71024b238c, 0x71024b23c0, 0x7100c0f120, 0x7100bf8ddc)
CONTROLLERS, CONTROLLER_MGR, POUCH, TRAVELER, FLAGS, PAUSE_HASH = 0x710462de60, 0x7104631250, 0x7104630020, 0x7104635bb8, 0x468, 0xb18ee279; VFR = 0x710462df08
MEMORY_REPORT, MEMORY_REPORT_END = 0x710280a380, 0x710280acb8
TRAP = 0x7900000000
SILENT = (0x71007fd538, 0x7101076374, 0x71008f323c, 0x7100cb8274, 0x71007e9c30, 0x71007f6e18, 0x710093767c, 0x7100f086a8, 0x7100cb9f04, 0x7101167084, 0x71011670cc, 0x7101167040, 0x710093766c, 0x71009384f0, 0x710280b068,
          0x7100cb7be0, 0x7100cb7958, 0x7100cb7b58, 0x7100cb7724, 0x7100cb79d8, 0x7100cb76b0, 0x71021b9460, 0x7100cb9768, 0x7100bc5a74, 0x7102afc768, 0x710074c19c,0x7100756a08)
CALLED = {0x7100cb7a58: 'UMiiConstructionMgr::initialize', 0x7100cb756c: 'CookingMgr::initialize', 0x7100cba6d4: 'PouchMgr::initialize', 0x7100cb7554: 'GameLodMgr::initialize', 0x7100cbb0ec: 'TravelerMgr::initialize', 0x7100cb7800: 'HorseInnMgr::initialize',
          0x7101161b70: 'GraphicsModule::onLeaveScene', 0x7101068b54: 'GraphicsModule::onDestroyScene', 0x7101167018: 'ActorModule::initPlacementMgr', 0x7101433d10: 'AttentionMgr::onSceneDestroy', 0x710198f000: 'PouchMgr::deleteInstance',
          0x71013571a8: 'GameLodMgr::deleteInstance', 0x710177e548: 'TravelerMgr::deleteInstance', 0x71016e2114: 'HorseInnMgr::deleteInstance', 0x710198f050: 'TextureDataMgr::clearTextureCache', 0x710178bbdc: 'UMiiConstructionMgr::destroyInstance',
          0x710198f0b8: 'ActorModule::onSceneDestroy', 0x7100cd3620: 'PouchMgr::calc', 0x7100cd1cfc: 'TravelerMgr::calc'}
COMPONENT = {0x18: 'dispose', 0x20: 'initialize', 0x28: 'start', 0x30: 'finalize', 0x38: 'calc', 0x58: 'draw 0', 0x60: 'draw 1', 0x68: 'draw 2', 0x70: 'draw 3', 0x78: 'draws 0', 0x80: 'draws 1', 0x88: 'draws 2', 0x90: 'draws 3'}

def has_file(key, variant): return (sum(key.encode()) + variant) % 3 == 0       # which components a made-up scene names a file for. The checker makes the same files

class Cases(Scenes):
    """Scenes are named "Scene/F3": F: FormalScene, P: a scene with nothing but the engine's components, N: there is no such file; then a number, which says what files it names."""
    def __init__(s):
        super().__init__(); u = s.u; s.traps = {}; u.mem_map(TRAP, 0x10000); u.mem_write(TRAP, RETURN * 0x4000); u.hook_add(UC_HOOK_CODE, s._trap, begin=TRAP, end=TRAP + 0xffff)
        for a in SILENT: u.mem_write(a, RETURN)
        for a, n in CALLED.items(): s.hook(a, lambda n=n: s.log.append('scene: ' + n))
        s.hook(0x7100cb8160, lambda: s.w(s.x(0), s.q(s.x(1)))); s.hook(0x710116d8bc, s._heap); s.hook(0x710093832c, s._heap_gone); s.hook(0x71011ec988, s._load)
        s.hook(0x7100cb8118, lambda: s.ret(s.text('Banc/Case.bcett.byml' if s.variant() & 1 else ''))); s.hook(0x7100d5e8d0, lambda: s.ret(int(has_file(s.cstr(s.q(s.x(1))), s.variant()))))
        def path(): key = s.cstr(s.q(s.x(1))); s.ret(s.text('Work/Case/%s.gyml' % key if has_file(key, s.variant()) else ''))
        s.hook(s.prop(), path)
        s.hook(0x7100cb7c80, s._judge); u.hook_add(UC_HOOK_CODE, s._exit, begin=0x71024affe0, end=0x71024affe0); s.sequence = 0; s.hook(0x71024b0494, lambda: s.ret(0)); s.hook(0x7100dd4cd0, lambda: s.log.append('scene changed'))
        s.hook(0x710093838c, s._submit)
        # what the sequence does with its AI file
        def value(i): return s.u.reg_read(UC_ARM64_REG_S0 + i)
        def step(): s.log.append('step %08x %08x' % (value(0), value(1))); s.answer()
        for a in (0x71007ddcc8, 0x71007de45c): s.hook(a, step)
        s.hook(0x71007a5f58, lambda: s.log.append('command %s %d' % (s.cstr(s.q(s.x(1))), s.x(2) & 1))); s.hook(0x7100c1d65c, lambda: s.log.append('leave all'))
        def finished(): r = int(s.next(3) == 0); s.log.append('finished %d' % r); s.ret(r)
        s.hook(0x710198ee98, finished); s.hook(0x71010e5a44, lambda: None); s.hook(0x71010e5a7c, lambda: s.ret(s.text('Enter'))); s.hook(0x71024b492c, lambda: s.ret(s.text(s.exit)))
        s.hook(0x71007cb438, lambda: (s.log.append('to the background'), u.mem_write(s.sequence + 0x22, b'\2'))); s.hook(0x71013ea4d4, lambda: s.ret(int(s.b(s.x(0) + 10) == 6)))
        u.mem_write(MEMORY_REPORT, struct.pack('<I', 0x14000000 | (MEMORY_REPORT_END - MEMORY_REPORT) // 4)); u.hook_add(UC_HOOK_CODE, lambda *a: s.log.append('scene: reports of too little memory, and what is given back then'), begin=MEMORY_REPORT, end=MEMORY_REPORT)
        # the components
        for head, own in ((ENGINE_TABLE, 2), (GAME_TABLE, 55)):
            a = head; top = own
            while a:
                n, p = s.i(a), s.q(a + 8); top -= n
                for k in range(n): s.w(p + 0x28 * k, s.trap(lambda i=top + k: s._make(i)))
                a = s.q(a + 16)
        nothing, zero = s.trap(lambda: None), s.trap(lambda: s.ret(0)); t = [zero] * 0x20; kind = s.put(struct.pack('<Q', s.put(struct.pack('<32Q', *[zero] * 32)))); t[1] = s.trap(lambda: s.ret(kind))
        for o, n in COMPONENT.items(): t[o // 8] = s.trap(lambda o=o, n=n: s._component(o, n))
        s.component_table = s.put(struct.pack('<32Q', *t)); s.nothing = s.put(struct.pack('<32Q', *[nothing] * 32)); s.zeroes = s.put(struct.pack('<32Q', *[zero] * 32))
        s.can_destroy = s.put(struct.pack('<Q', s.trap(s._can_destroy))); s.create_scene = s.trap(s._create_scene); s.accessor = s.trap(lambda: (s.log.append('scene: BlackboardAccessor'), s.ret(s.object(s.nothing)))); s.gone = s.trap(lambda: None)
        s.read_controllers = s.put(struct.pack('<32Q', *[s.trap(lambda: s.log.append('controllers')) if k == 0xb0 // 8 else zero for k in range(32)])); u.ctl_flush_tb(); s.top = s.q(s.heap + 0x40)
    def prop(s): w = struct.unpack_from('<I', P.img, 0x7100cb8140 - BASE)[0]; o = w & 0x3ffffff; return 0x7100cb8140 + 4 * (o - (1 << 26) if o >> 25 else o)       # pp::PropMap::getPropImpl
    def trap(s, f): a = TRAP + 16 * (len(s.traps) + 1); s.traps[a] = f; return a
    def _trap(s, u, a, z, ud):
        f = s.traps.get(a)
        if f: f()
    def hook(s, a, f): s.u.mem_write(a, RETURN); s.u.hook_add(UC_HOOK_CODE, lambda *_: f(), begin=a, end=a)
    def x(s, i): return s.u.reg_read(X[i])
    def ret(s, v): s.u.reg_write(X[0], v)
    def zero(s, n): return s.put(bytes(n))
    def object(s, table, n=0x200): o = s.zero(n); s.w(o, table); return o
    def text(s, t): return s.put(struct.pack('<Q', s.put(t.encode() + b'\0')))
    def next(s, n): s.row = (s.row * 1664525 + 1013904223) & 0xffffffff; return (s.row >> 8) % n
    def buffer(s, a, t=''): s.w(a, a + 12); s.u.mem_write(a + 8, struct.pack('<I', 0x100)); s.u.mem_write(a + 12, t.encode() + b'\0')
    # --- made up
    def variant(s): return int(s.cstr(s.q(s.module + 0x308)).split('/')[1][1:])
    def _heap(s): s.log.append('heap'); s.w(s.module + 0x1e0, s.heap)
    def _heap_gone(s):
        if s.q(s.module + 0x1e0): s.log.append('heap gone'); s.w(s.module + 0x1e0, 0)
    def _load(s): n = s.cstr(s.q(s.x(1))); s.log.append('load ' + n); s.w(s.u.reg_read(UC_ARM64_REG_X8), 0 if n.split('/')[1][0] == 'N' else s.document)
    def _judge(s):
        if s.u.reg_read(UC_ARM64_REG_LR) >> 12 == 0x7100cb7: s.log.append('scene: what ActorPresenceJudge knows of BancLoadMgr and AreaCullingMgr')
        s.ret(0)
    def _submit(s): s.log.append('submitted'); s.u.mem_write(s.queue + 0x20, struct.pack('<I', 1))
    def _make(s, i):
        path = s.cstr(s.q(s.x(1)))
        if i == 1 and not path: s.ret(0); return        # as the exe's own: no blackboard without a file
        s.log.append('make %d %s' % (i, path))
        if i > 0 and s.next(12) == 0: s.ret(0); return
        o = s.object(s.component_table); s.w(o + 0x100, i); s.ret(o)
    def _component(s, at, name):
        o = s.x(0); i = s.i(o + 0x100); s.log.append('c%d %s' % (i, name)); s.u.mem_write(o + 0xf0, bytes([s.next(4) == 0])) if at == 0x38 and i == 0 else None
        s.ret(int(s.next(4) == 0) if 0x78 <= at <= 0x90 else int(s.next(3) != 0) if at == 0x30 else 1)
    def _can_destroy(s): r = int(s.next(4) != 0); s.log.append('can destroy %d' % r); s.ret(r)
    def _create_scene(s): s.log.append('create scene'); s.ret(s.next_scene)
    def scene(s, formal):
        """A new scene of the exe, with its own method table but for two methods."""
        o = s.call(FORMAL_SCENE if formal else PLAIN_SCENE, s.heap); t = bytearray(s.u.mem_read(s.q(o), 0xb0)); struct.pack_into('<Q', t, 0x18, s.gone); struct.pack_into('<Q', t, 0x98, s.accessor); s.w(o, s.put(bytes(t))); return o
    def state(s):
        f = s.b(s.module + FLAGS); name = lambda a: s.cstr(s.q(s.module + a)) or '-'; m = s.main; l = lambda a, n: ','.join(map(str, s.u.mem_read(m + a, s.b(m + n))))
        scene = s.q(s.module + 0x1e8); there = [k for k in range(s.i(scene + 0x50)) if s.q(s.q(scene + 0x58) + 8 * k)] if scene and not f & 0x20 and s.q(scene + 8) else []
        s.log.append('state %s %s %d%d%d%d map=%s c=%s lists %s;%s;%s' % (name(0x308), name(0x1f8), f >> 1 & 1, f >> 3 & 1, f >> 5 & 1, s.q(s.module + 0x1f0) != 0, s.cstr(s.q(scene + 0x130)) or '-' if scene and not f & 0x20 else '-',
                     ','.join(map(str, there)), l(0x1c, 0x24), l(0x25, 0x2d), l(0x2e, 0x67)))
    def _exit(s, *_):
        if not s.sequence: s.log.append('c0 exit commands'); s.u.reg_write(UC_ARM64_REG_PC, TRAP)
    def answer(s):
        if s.next(3) == 0: s.u.mem_write(s.sequence + 0xf1, bytes([s.next(2)]))
    def sequence_case(s, seed, commands, exit):
        """Component 0 by itself, with an AI file that only writes down its calls."""
        s.w(s.heap + 0x40, s.top); s.row = seed; s.log = []; s.exit = exit; o = s.sequence = s.zero(0x200); controller = s.zero(0x100); one = s.zero(0x40); s.w(one + 0x18, controller); group = s.zero(0x40); s.w(group + 8, s.put(struct.pack('<Q', one))); s.u.mem_write(group, b'\1')
        s.w(o + 0xe0, group); d = s.zero(0x200); s.w(d + 0x150, s.zero(16)); s.w(o + 0xe8, d); r = s.zero(0x40); s.w(s.q(VFR), r); s.w(s.q(0x7104630230), s.zero(0x200))
        for name, *a in commands:
            s.log.append('> ' + ' '.join(map(str, (name, *a))))
            if name == 'start': s.call(0x71010e59e0, o, 0)
            elif name == 'step': s.u.mem_write(r + 8, struct.pack('<2f', a[0], a[0] / 30)); s.call(0x71024b47d8, o, 0)
            elif name == 'exit': s.call(0x71024affe0, o)
            elif name == 'finalize': s.log.append('done %d' % (s.call(0x71024b4740, o) & 1))
            elif s.b(o + 0x22) == 2: s.call(0x71024b4a60, s.put(struct.pack('<2Q', 0, o))); s.u.mem_write(o + 0x22, b'\6')
            s.log.append('state %d %d' % (s.b(o + 0xf0), s.b(o + 0xf1)))
        s.sequence = 0; return s.log
    # --- a case
    def case(s, seed, commands, boot, waits):
        u = s.u; s.w(s.heap + 0x40, s.top); s.row = seed; s.log = []; m = s.module = s.zero(0x500); s.document = s.zero(0x400); inner = s.zero(0x100); s.w(s.document + 0x150, inner); u.mem_write(s.document + 0x164, struct.pack('<I', 1 << 20)); u.mem_write(inner + 0x7a, b'\1')
        s.w(s.q(SCENE_CELL), m); s.main = s.zero(0x100); s.w(s.q(MAIN_CELL), s.main); s.w(s.q(JUDGE_CELL), s.object(s.zeroes)); s.w(s.q(GAME_CELL), s.object(s.put(struct.pack('<32Q', *[s.create_scene] * 32))))
        for g in (0x710462e3d0, 0x710462f748, 0x7104631238, 0x7104634428, 0x71046398a0, 0x7104631258, 0x71046368f8, 0x7104635730): s.w(s.q(g), s.zero(0x100))
        rom = s.zero(0x200); s.buffer(rom + 8, boot); s.w(s.q(ROM_CONFIG), rom); s.buffer(m + 0x1f8); s.buffer(m + 0x308); s.queue = s.object(s.nothing); thread = s.zero(0x200); s.w(thread + 0x148, s.queue); s.w(m + 0x428, thread)
        c = s.controllers = s.zero(0x100); s.w(s.q(CONTROLLERS), c); s.w(s.q(CONTROLLER_MGR), s.object(s.read_controllers)); s.w(s.q(POUCH), s.zero(16)); s.w(s.q(TRAVELER), s.zero(16))
        # the list of those that are asked before a scene is destroyed: nodes at +0x10 of each
        head = 0x71047284a0; at = [s.zero(0x40) for _ in range(waits)]; u.mem_write(head + 0x14, struct.pack('<i', 0x10)); s.w(head + 8, at[0] + 0x10 if at else head)
        for k, o in enumerate(at): s.w(o + 8, s.can_destroy); s.w(o + 0x18, at[k + 1] + 0x10 if k + 1 < len(at) else head)
        flags = 4 | (boot != ''); u.mem_write(m + FLAGS, bytes([flags])); base = s.scene(False); s.w(m + 0x1e8, base); s.vcall(base, 0x20, s.put(bytes(16)))
        # the pauses: a table of hashes, of the size that one entry needs, with the number of its bit
        table = s.put(struct.pack('<2Q', s.put(struct.pack('<I', PAUSE_HASH)), s.put(b'\0')) + struct.pack('<2I', 1, 1)); arg = s.zero(0x40); pause = s.zero(0x40); s.w(pause + 0x10, table); s.w(arg + 8, pause); out = []
        for name, *a in commands:
            s.log.append('> ' + ' '.join(map(str, (name, *a))))
            if name == 'frame':
                paused, mode = a; u.mem_write(pause, struct.pack('<I', paused)); u.mem_write(c + 0xd0, bytes([mode])); u.mem_write(c + 0xd4, bytes(4)); s.call(SCENE_MODULE, m, arg)
                for k in range(3): s.log.append('job %d' % k); s.call(0x7100cd1944, s.main, arg)
            elif name == 'request': s.log.append('asked %d' % (s.call(REQUEST, m, s.text(a[0])) & 1))
            elif name == 'work':
                if s.i(s.queue + 0x20): s.next_scene = s.scene(s.cstr(s.q(m + 0x308)).split('/')[1:2][0][0] == 'F' if '/' in s.cstr(s.q(m + 0x308)) else False); s.call(LOAD, m); u.mem_write(s.queue + 0x20, bytes(4))
            else: s.call(DRAWS[a[0]], m, s.put(struct.pack('<Q', s.zero(0x100))))
            s.state()
        return s.log

def script(rng):
    """What is asked of the module, with scenes that take a random time to load."""
    file = lambda: rng.choice(('Work/Scene/%s.engine__scene__SceneParam.gyml',) * 3 + ('Scene/%s.engine__scene__SceneParam.bgyml',)) % (rng.choice('FFFFPPN') + str(rng.randrange(12))); out = []; eager = rng.random()
    if rng.random() < .1: file = lambda one=file(): one         # always the same one
    for _ in range(rng.randrange(20, 90)):
        out.append(('frame', int(rng.random() < .1), rng.choice((0, 0, 2))))
        if rng.random() < eager: out.append(('work',))
        if rng.random() < .12: out.append(('request', file()))
        if rng.random() < .2: out.append(('draw', rng.randrange(4)))
    return rng.getrandbits(32), out, rng.choice(('', file(), file())), rng.randrange(3)

if __name__ == '__main__':
    P.load_image(sys.argv[1])
    if sys.argv[2] == 'table':
        e = Scenes()
        for folder, name, head, own in ((sys.argv[3], 'SceneComponents-1.2.1.txt', ENGINE_TABLE, 2), (sys.argv[4], 'GameSceneComponents-1.2.1.txt', GAME_TABLE, 53)):
            with open(os.path.join(folder, name), 'w', encoding='utf8', newline='\n') as f: f.write('\n'.join(table(e, head, own)) + '\n')
    else:
        e = Cases(); rng = random.Random(int(sys.argv[5])); lines = 0
        with gzip.open(sys.argv[3], 'wt', encoding='utf8', newline='\n') as f:
            for k in range(int(sys.argv[4])):
                if k % 10 == 9:         # the sequence by itself
                    seed, exit = rng.getrandbits(32), rng.choice(('', 'Exit')); l = e.sequence_case(seed, [('start',)] + [rng.choice((('step', rng.choice((1, 1, .5, 2))),) * 5 + (('work',),) * 3 + (('exit',), ('finalize',))) for _ in range(rng.randrange(10, 60))], exit)
                    lines += len(l); f.write('\n'.join(['case %d seed %d boot %%%s waits 0' % (k, seed, exit)] + l) + '\n'); continue
                seed, commands, boot, waits = script(rng); l = e.case(seed, commands, boot, waits); lines += len(l); f.write('\n'.join(['case %d seed %d boot %s waits %d' % (k, seed, boot or '-', waits)] + l) + '\n')
        print(sys.argv[4], 'cases', lines, 'lines', e.unknown)
