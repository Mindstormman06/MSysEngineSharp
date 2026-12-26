# Runs frames of Module System in the TotK 1.2.1 exe under Unicorn: ModuleSystem::draw and moduleCalc_, after the startup of bootexe.py.
# The exe itself makes and runs the frame time, the time rates, the pause manager with its table, the job queue and the workers.
# Not run: what a module does in calc, gsysCalc and gsysDraw, and the jobs in JOBS. Those are recorded and return at once.
# The threads take turns: one runs until it would wait, then the next one that can go on, in the order caller, core 1, core 2.
from bootexe import *

MODULE_CALC, DRAW, PRESENTATION = 0x71007ed0e4, 0x710248c978, 0x71008f26c8
SEND_MESSAGE, WORKER_CALC, LOAD_ARCHIVE = 0x7100f2d470, 0x710086a464, 0x710103d660
LOAD_TABLE, UNBIND = 0x710108e7f0, 0x71008f323c       # GeneralFormatMgr: loads a CombinationDataTableData document; ~DocumentBinder
REQUEST_PAUSE, RELEASE_PAUSE, PAUSE_BY_PREFIX, PROCESS_PAUSE = 0x710102361c, 0x7100f48498, 0x710106553c, 0x710198e994
SET_FRAMES, SET_ON, CLEAR_FRAMES, CLEAR_ON = 0x71015a9f2c, 0x7101621854, 0x7101c8b1cc, 0x7101dbfffc      # SpStepRateMgr
VFR_UPDATE, SUBMIT, RUN_WORKERS = 0x71007ede6c, 0x71007ee590, 0x71007edaf8
G_CORE_SLOT, G_FREQUENCY, G_CONTROLLERS, G_TOOL, G_BASEPROC = 0x7104716f30, 0x7104716f18, 0x7104716e08, 0x7104728ac0, 0x7104722268
G_ACTOR, G_CONTROLLER_MODULE, G_PHYSICS, G_VFR, G_STEP = 0x7104722968, 0x7104724000, 0x710471dcb0, 0x7104725bb8, 0x7104725ba8
G_PAUSE = 0x7104728688
GAME_CALC_CONTROLLER, GAME_POST_INITIALIZE = 0x7102841880, 0x7101259b80
FIX_INTERVAL, DUNGEON_TYPE = 0x71019b011c, 0x7100f7e910      # the scene's step that fixes the present interval in some dungeons; SmallDungeonParam::getType
CONTROLLER_PAUSE = 0x71010654c8                     # changePauseStateForAllControllers
PAUSE_NEW, STEP_INIT, LOAD_DOCUMENT = 0x710103acb8, 0x7101259c94, 0x71008958c0
SYSTEM_JOB = 0x710096e2a8       # gsys::SystemJob::invoke
JOBS = {0x71008ef20c: 'ActorAIGroupMgr::SetupJob', 0x710244fc20: 'ActorAIGroupMgr::Job', 0x7102804cdc: 'FootprintMgr::SetupAddQuadJob', 0x7101085900: 'FootprintMgr::AddQuadJob',
        0x71024597d0: 'StartBaseProc', 0x71008ed1bc: 'EntryJobsBgGraphics', 0x710086bc04: 'RunBaseProc', 0x7100c2bef0: 'PhysicsModule', 0x71024b533c: 'SoundModule'}
CORE_SLOT, GO_ON = 0x77, 1
class Hang(Exception): pass
CALLS = {0x60: 'calc', 0x68: 'gsysCalc', 0x70: 'gsysDraw'}
ACTOR = 9

class FrameExe(BootExe):
    """tables: name of a CombinationDataTableData resource -> BYML. A frame's trace is in .trace."""
    turns = 3       # threads that can take turns
    real = ('createVFRMgr', 'initializeModuleSystemWorkers', 'initializePauseMgr')
    def __init__(s, tables, **o):
        s.tables = tables; s.events = {}; s.threads = []; s.current = 0; s.waits = None; s.option = 0; s.actions = {}; s.missing = []; s.pending = {}; s.waiting = {}; s.boot = True; s.yields = None
        super().__init__(**o)
    def run(s):
        u = s.u; u.mem_write(G_CORE_SLOT, struct.pack('<I', CORE_SLOT)); s.w(G_FREQUENCY, 19200000)
        s.w(G_BASEPROC, s.zero(0x500)); s.w(s.heap + 0x400 + 0x40, s.tls)        # ThreadMgr: the main thread
        for a in (SEND_MESSAGE, LOAD_ARCHIVE, LOAD_TABLE, UNBIND, SYSTEM_JOB, *JOBS): u.mem_write(a, RETURN)
        s.hook(STEP_INIT, lambda: setattr(s, 'step_names', [s.x(i) for i in range(2, 6)]))
        n = 0x1000; h = s.put(b''.join(struct.pack('<QII', 0, i + 1, 1) for i in range(n))); s.w(0x710471a700, h, h)       # pp::TypedParam::sTypedParamHandleMgr: free handles
        gf = s.zero(0x100); cb = s.zero(0x20); one = s.zero(16); u.mem_write(one, code(0xd2800020, 0xd65f03c0)); s.w(cb, s.zero(0x100)); s.w(s.q(cb), *[one] * 32); s.w(s.q(0x710462e548), gf); s.w(gf + 0x18, cb)
        u.mem_write(DUNGEON_TYPE, RETURN); s.hook(DUNGEON_TYPE, lambda: s.ret(s.dungeon)); u.mem_write(LOAD_DOCUMENT, RETURN); s.hook(LOAD_DOCUMENT, lambda: s.ret(s.parent))
        s.hook(SEND_MESSAGE, s._message); s.hook(LOAD_TABLE, s._table_loaded)
        s.hook(SYSTEM_JOB, lambda: s.log('job', s.current, 'gsys', '%x' % s.i(s.x(0) + 0x10)))
        for a, n in JOBS.items(): s.hook(a, lambda n=n: s.log('job', s.current, n))
        s.game_object = s.zero(0x400); super().run(); s.boot = False
        # --- objects that the frame writes to, and that only a real prepare makes ---
        t = s.modules; s.phys = s.zero(0x300)
        u.mem_write(s.phys, struct.pack('<18I', *[0] * 8, *[0x3d088889] * 2, *[0x41f00000] * 1, 0x3d088889, 0x41f00000, 0x3d088889, *[0x3f800000] * 2, 0, 0x3f800000))
        p = s.zero(0x200); s.w(p + 200, s.phys); s.w(G_PHYSICS, p)               # phive::PhiveBackEnd
        s.controller = s.zero(0x200); s.w(G_CONTROLLER_MODULE, s.controller); s.pads = [s.zero(0x200) for _ in range(5)]
        for a, c in zip((0xa8, 0xa0, 0xf0, 0xf8, 0x100), s.pads): s.w(s.controller + a, c)
        s.w(G_ACTOR, t[ACTOR][0]); s.tool = s.zero(0x100); s.w(G_TOOL, s.tool)
        c = s.zero(0x20); s.w(c, s._table(TRAP + 0x38000)); s.w(G_CONTROLLERS, c)
        s.framework = s.zero(0x400); m = s.zero(0x40); s.w(m + 0x20, s.framework); s.w(s.object + 0xa8, m); s.w(s.framework + 0x140, s.zero(0x100))
        s.info = s.framework + 0x248; u.mem_write(s.info, struct.pack('<IIfIIII', 2, 3, .05, 2, 6, 2, 2)); s.w(s.info + 0x30, s.info + 0x30, s.info + 0x30)
        s.trace.clear(); return s
    # --- the tables ---
    def document(s, data, hold=None):
        """A document as the exe loads it: T::create, loadBgyml, resolveParent. hold: the parent, which the exe would load by its path."""
        d = s.zero(0x200); a = s.put(data); root = struct.unpack_from('<I', data, 12)[0]; o = s.call(s.fac[hash64(b'pp__CombinationDataTableData')], s.heap); s.w(d + 0x150, o)
        s.w(d + 0x38, s.put(b'x\0' + b'\0' * 0xfe), 0x100); s.u.mem_write(d + 0x164, struct.pack('<i', 1 << 28))
        s.vcall(o, V_LOAD, a, root | data[root] << 32, d, s.heap); s.parent = hold or 0; e = s.zero(16); s.w(e, s.put(b'\0' * 16)); s.vcall(o, V_RESOLVE, d, 0, e); return d
    def _table_loaded(s):
        n = s.cstr(s.q(s.x(1))); d = s.documents.get(n, 0)
        if not d: s.missing.append(n)
        s.w(s.u.reg_read(UC_ARM64_REG_X8), d)
    def _files(s):
        super()._files(); s.documents = {n: s.document(b) for n, b in s.tables.items()}
    # --- threads ---
    def _stub(s, u, a, z, ud):
        n = s.names.get(a) or ''
        if 'LightEvent' in n:
            e = u.reg_read(X[0]); actor = not s.boot and e == s.modules[ACTOR][0] + 0x108
            if 'Initialize' in n: s.events[e] = [u.reg_read(X[1]) & 1, u.reg_read(X[2]) & 1]
            elif 'Signal' in n: s._event(e)[0] = 1
            elif 'Clear' in n: s._event(e)[0] = 0
            elif 'TimedWait' in n: raise Exception('timed wait')
            elif 'Wait' in n: s.waits = e; u.emu_stop()
            if actor: s.log('actorEvent', s._event(e)[0])
            return
        if 'GetTlsValue' in n and u.reg_read(X[0]) & 0xffffffff == CORE_SLOT: u.reg_write(X[0], s.current + 1); return
        if 'GetCurrentCoreNumber' in n: u.reg_write(X[0], s.current); return
        super()._stub(u, a, z, ud)
    def _event(s, e): return s.events.setdefault(e, [0, 1])
    def _take(s, e):
        v = s._event(e)
        if not v[0]: return False
        if v[1]: v[0] = 0
        return True
    def _message(s):
        t = s.x(0); core = {1: 0, 2: 1, 4: 2}[s.i(t + 0xb0)]; assert s.x(1) == 1 and core not in s.pending; s.pending[core] = t; s.ret(1)
    def go(s, f, *a):
        """Calls f on the main thread; workers that it starts take their turns."""
        u = s.u; stacks = [STACK + 0x1ff000 - 0x40000 * i for i in range(s.turns)]; waiting = s.waiting; s._turn(0)
        for i, v in enumerate(a): u.reg_write(X[i], v)
        u.reg_write(UC_ARM64_REG_SP, stacks[0]); u.reg_write(UC_ARM64_REG_LR, RET); pc = f
        while True:
            s.waits = None
            try: u.emu_start(pc, RET)
            except UcError as e: raise Exception('%s: %s, pc %x' % (e, s.why, u.reg_read(UC_ARM64_REG_PC)))
            if s.waits is None:
                if s.slot == 0: return u.reg_read(X[0])
            else:
                if s.waits != GO_ON and s._take(s.waits): pc = u.reg_read(UC_ARM64_REG_LR); continue
                waiting[s.slot] = (s.waits, u.context_save())
            for k in range(1, s.turns + 1):
                t = (s.slot + k) % s.turns
                if t in waiting and (waiting[t][0] == GO_ON or s._take(waiting[t][0])): u.context_restore(waiting.pop(t)[1]); s._turn(t); pc = u.reg_read(UC_ARM64_REG_LR); break
                if t in s.pending:
                    o = s.pending.pop(t); s._turn(t); u.reg_write(X[0], o); u.reg_write(X[1], 1); u.reg_write(UC_ARM64_REG_SP, stacks[t]); u.reg_write(UC_ARM64_REG_LR, RET); pc = s._entry(t); break
            else: raise Hang('all threads wait')
    def _turn(s, t): s.slot = t; s.current = t % 3       # thread, and the core that it is on
    def _entry(s, t): return WORKER_CALC
    # --- what is recorded ---
    def _patch_modules(s):
        super()._patch_modules()
        for i, (m, t) in enumerate(s.modules):
            for o in CALLS: s.w(s.q(m) + o, TRAP + (i << 9) + o)
    def _trap(s, u, a, z, ud):
        k = a - TRAP
        if k >= 0x3c000:        # a job of a made-up graph; the thread may leave the turn to the others in it
            i = s.numbers[s.x(0)]; n = s.ran; s.ran += 1; s.log('job', s.current, i)
            if s.yields and s.yields[n % len(s.yields)] == '1': s.waits = GO_ON; u.emu_stop()
            return
        if k >= 0x38000: s.log('sead ControllerMgr %x' % (k - 0x38000)); return
        if k >= 0x30000:
            if k - 0x30000 == 0x30: return s._jump(GAME_CALC_CONTROLLER, s.game_object) if s.game else s.log('GameSystem calcController')
            if k - 0x30000 == 0x48 and s.game: return s._jump(GAME_POST_INITIALIZE)
        elif k < 0x20000 and k & 0x1ff in CALLS:
            slot, n = k >> 9, CALLS[k & 0x1ff]; arg = s.q(s.object + 0x4e8); assert s.x(1) == arg or n == 'gsysDraw'
            s.log(n, s.current, slot, *('%08x' % (s.i(arg + 4 * i) & 0xffffffff) for i in range(2)))
            if slot == ACTOR and n == 'calc': u.mem_write(s.object + 0x4f8, struct.pack('<I', s.i(s.object + 0x4f8) & ~2 | 2 * s.option))       # what ActorModule::calc does first
            act = s.actions.get((n, slot))
            if act: s._jump(*act)
            return
        super()._trap(u, a, z, ud)
    def _jump(s, f, *a):
        for i, v in enumerate(a): s.u.reg_write(X[i], v)
        s.u.reg_write(UC_ARM64_REG_PC, f)
    # --- state ---
    def words(s, a, n): return ' '.join('%08x' % v for v in struct.unpack('<%dI' % n, s.u.mem_read(a, 4 * n)))
    def state(s):
        p, v = s.object, s.q(G_VFR); g = s.game_object
        s.log('frame', s.i(p + 0x50c), 'flags', '%x' % s.i(p + 0x4f8), 'interval', s.i(s.info + 0x14))
        s.log('time', s.words(s.q(p + 0x4e8), 2), s.words(v, 4)); s.log('rates', s.words(v + 0x88, 32)); s.log('cores', *(s.words(v + 0x10 + 0x28 * i, 2) for i in range(3)))
        s.log('pause', s.words(p + 0x480, 4), 'gsys', s.i(s.gsys + 0x470), 'physics', s.words(s.phys + 0x18, 5), s.words(s.phys + 0x38, 1), s.words(s.phys + 0x44, 1))
        s.log('controller', s.words(s.controller + 0x13c, 1), s.words(s.controller + 0x140, 4), *(s.b(c + 0x139) for c in s.pads), 'game', s.b(g + 0xd0), s.i(g + 0xd4))
    def frame(s, ticks):
        s.w(s.framework + 0x118, ticks & 0xffffffffffffffff); s.go(PRESENTATION, s.info, s.framework); s.go(DRAW, s.object); s.log('calc phase'); s.go(MODULE_CALC, s.object); s.state()
    def pause(s, h, on=True): return s.go(REQUEST_PAUSE if on else RELEASE_PAUSE, h) & 1
    def rate(s, i, frames=None, on=True):
        m = s.q(G_STEP); return s.go(*((SET_ON if on else CLEAR_ON, m, i) if frames is None else (SET_FRAMES, m, i, 0, frames) if on else (CLEAR_FRAMES, m, i))) & 1

    def fix_interval(s, on):
        """game's scene step, with made-up objects around it: on = the scene is a dungeon of the type that asks for it."""
        n, a, b, c, l, o = (s.zero(0x200) for _ in range(6)); d = s.zero(0xf000); t = s.zero(0x40); yes = s.zero(16); s.u.mem_write(yes, RETURN)
        s.w(n + 8, a); s.w(a + 8, b); s.w(b + 0x1f8, c); s.u.mem_write(c + 0x50, struct.pack('<I', 7)); s.w(c + 0x58, l); s.w(l + 0x30, d); s.w(d, t); s.w(t, yes); s.w(d + 0xecf8, a); s.w(a + 0x150, b)
        k = s.zero(16); s.u.mem_write(k, struct.pack('<i', 0 if on else 1)); s.dungeon = k; s.go(FIX_INTERVAL, n)
    # --- made-up graphs and tables ---
    def queue(s, jobs, deps, yields):
        """Runs a graph of jobs (priority, count, kind, core) with the exe's queue and workers."""
        g = s.zero(0x270); cap = s.zero(16); s.u.mem_write(cap, struct.pack('<HH', len(jobs), len(deps) + 1)); s.call(0x71007f55d4, g, s.heap, cap); t = s._table(TRAP + 0x3c000); s.numbers = {}; s.ran = 0; s.yields = yields
        for i, (pr, count, kind, core) in enumerate(jobs):
            o = s.zero(0x20); s.w(o, t); s.numbers[o] = i; a = s.zero(0x20); s.u.mem_write(a, struct.pack('<BB6xQIHHiBB', 0, 0, o, kind, pr, count, -1, 0, core)); s.call(REGISTER_JOB, g, a)
        for a, b in deps: s.call(ADD_DEPENDENCY, g, a, b)
        m, q = s.q(s.object + 0x4b8), s.q(s.object + 0x4c0)
        try: s.go(SUBMIT, m, q, g); s.go(RUN_WORKERS, m); s.log('end')
        except Hang: s.log('hang'); return False
        finally: s.yields = None
        return True
    def pause_table(s, data, parent):
        """PauseMgr::initialize with a made-up table."""
        s.documents[PAUSE_TABLE] = s.document(data, parent and s.document(parent)); old = s.q(G_PAUSE); p = s.zero(0x80); s.call(PAUSE_NEW, p); s.call(PAUSE_INIT, p, s.heap); s.w(G_PAUSE, old)
        n = s.i(p); b = s.q(p + 8)
        for i in range(n): e = b + 0x20 * i; s.log('pause', s.cstr(s.q(e)), s.words(e + 8, 5))
        h, i, n = s.q(p + 0x10), s.q(p + 0x18), s.i(p + 0x24); s.log('targets', s.i(p + 0x20), n)
        for k in range(n):
            if s.i(h + 4 * k): s.log('target', k, s.words(h + 4 * k, 1), s.b(i + k))
    def step_table(s, data, parent):
        """SpStepRateMgr::initialize with a made-up table."""
        s.documents[STEP_TABLE] = s.document(data, parent and s.document(parent)); m = s.zero(0x40); keep = s.step_names; s.call(STEP_INIT, m, s.heap, *keep); s.step_names = keep
        n = s.i(m + 8); e = s.q(m + 0x10); s.log('rates', n)
        for i in range(n): a = s.q(e + 0x50 * i); s.log('rate', i, s.cstr(a) if a else '', s.words(e + 0x50 * i + 0xc, 16))

PAUSE_TABLE, STEP_TABLE = ('System/CombinationDataTableData/Default_engine__' + n for n in ('system__PauseConfig', 'framework__SpStepRateConfig'))
OTHER_PAUSE_TABLE = 'System/CombinationDataTableData/PauseConfig'       # what the exe takes without the first
def sarc(d):
    n = struct.unpack_from('<H', d, 0x1a)[0]; data = struct.unpack_from('<I', d, 0xc)[0]; names = 0x20 + 16 * n + 8; out = {}
    for i in range(n): h, a, b, c = struct.unpack_from('<4I', d, 0x20 + 16 * i); p = names + (a & 0xffffff) * 4; out[d[p:d.index(b'\0', p)].decode()] = d[data + b:data + c]
    return out
def table_files(romfs):
    """The two tables: the pauses are in the bootup pack, the time rates are a file of their own."""
    import zstandard
    dic = sarc(unpack(romfs + '/Pack/ZsDic.pack.zs')); D = lambda p, k: zstandard.ZstdDecompressor(dict_data=zstandard.ZstdCompressionDict(dic[k])).decompress(open(romfs + '/' + p, 'rb').read(), max_output_size=1 << 28)
    e = '.pp__CombinationDataTableData.bgyml'; return {PAUSE_TABLE: sarc(D('Pack/Bootup.Nin_NX_NVN.pack.zs', 'pack.zsdic'))[PAUSE_TABLE + e], STEP_TABLE: open(romfs + '/' + STEP_TABLE + e, 'rb').read()}
