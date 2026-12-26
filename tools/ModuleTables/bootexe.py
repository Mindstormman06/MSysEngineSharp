# Runs the startup of Module System in the TotK 1.2.1 exe under Unicorn: engine::module::ModuleSystem::prepare and everything it calls
# to make the modules, prepare them in order, and build the four job graphs. The exe makes the modules, their settings, the graphs, the
# jobs and their dependencies itself. Not run: what a module does inside its prepare methods, what GameSystem does in its own methods,
# and the system calls in OTHER. Those are recorded, in the order in which the exe makes them, and return at once.
# Needs: pip install unicorn zstandard, and MSysROMSharp next to this library (its tools/ParamSchema/ppexe.py starts the exe).
import sys, os, struct
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema'))
import ppexe as P
from ppexe import *

CORE_CONFIGURE = 0x7102a2ee9c                       # sead::CoreInfo::configure: 3 cores
CONSTRUCT, PREPARE = 0x710103aac4, 0x71007f4cc8     # ModuleSystem's constructor, ModuleSystem::prepare
MGR_GAME, MGR_ENGINE = 0x71043c7558, 0x7104607548   # game::module::ModuleMgr (an object in the exe), and the table of the engine one, which prepare makes itself
G_GAME_SYSTEM = 0x7104726e08                        # engine::module::GameSystem::sInstance
JOB_MANAGER, JOB_MANAGER_INIT = 0x710103fd2c, 0x7101044054      # gsys::JobManager
G_GSYS, G_LAYERS = 0x710462f3d8, 0x7104634668       # pointers to gsys::SystemTask::sInstance (job manager at +0xd0) and to an object whose +0x20 sizes two lists
G_HEAP_DB, HEAP_DB_INIT = 0x710462de70, 0x7100e7e7ec
G_ARES = 0x710462eeb8                               # pointer to ares::System::sInstance: loading threads at +0x48 (count) / +0x50
G_RESOURCE = 0x71046398b0
REGION_CREATE, G_FILE_DEVICES, FILE_LOAD, FILE_UNLOAD = 0x7100e7af50, 0x710462f758, 0x7100cd089c, 0x71021ba708     # sead::RegionLanguageMgr::create reads System/RegionLangMask.txt
BYML_ITER, G_ADDRESSES = 0x7100dd5a20, 0x7104638d08  # pp::AddressTable::sInstance
EXP_TRY, EXP_TRY_AT, EXP_CREATE, FRAME_CREATE = 0x7100880bd8, 0x7100e7cf70, 0x71008e6fe4, 0x7100ac2bfc
TASK = 0x710103acec                                 # sead::Task::Task: the task system is not needed here
CREATE_WORKERS, PAUSE_INIT = 0x71007f6f74, 0x71007f7114
TASK_PARAMETER = 0x71007f53f4
PHASES = {0x28: 'prepare', 0x30: 'systemPrepare', 0x38: 'preloadPrepare', 0x40: 'postPrepare', 0x48: 'postWorkerPrepare', 0x50: 'actorPrepare'}
METHODS = {**PHASES, 0x58: 'registerGSysCalcJobs', 0x60: 'calc', 0x68: 'gsysCalc', 0x70: 'gsysDraw', 0x78: 'getGSysCalcJob', 0x80: 'getGSysDrawJob',
           0x88: 'draw2D', 0x90: 'drawTool2D', 0x98: 'drawTool2DSuper', 0xa0: 'draw3DOpa', 0xa8: 'draw3DXlu', 0xb8: 'hotReload'}
IMODULE = {0x30: 0x7102692f6c, 0x38: 0x7102692f70, 0x40: 0x7102692f74, 0x48: 0x7102692f78, 0x50: 0x7102692f7c, 0x58: 0x7102692f80, 0x60: 0x71026a7fc0,
           0x68: 0x7102692f84, 0x70: 0x7102692f88, 0x78: 0x7102692f8c, 0x80: 0x7102692f94, 0x88: 0x7102692f9c, 0x90: 0x7102692fa0, 0x98: 0x7102692fa4,
           0xa0: 0x7102692fa8, 0xa8: 0x7102692fac, 0xb8: 0x71026a7da4}      # IModule's own methods, which do nothing
GAME_SYSTEM = {0x18: 'registerActorClasses', 0x20: 'initialize', 0x28: 'postPrepareModule', 0x48: 'postInitializeModules'}
OTHER = {0x71007f5888: 'createSystemTasks', 0x71007f54a4: 'createVFRMgr', CREATE_WORKERS: 'initializeModuleSystemWorkers', PAUSE_INIT: 'initializePauseMgr',
         0x71007f6a08: 'pauseGeneralFormatQueue', 0x71007f6a10: 'resumeGeneralFormatQueue', 0x710076f8f0: 'loadBootupPack', 0x71007f6e18: 'setDefaultArchive',
         0x710248c964: 'waitGeneralFormatQueue', 0x71007f6c60: 'setLoadingThreadsAffinity', 0x71007f6b8c: 'setControlThreadPriority', 0x71007f6bac: 'setMemoryThreadPriority'}
SILENT = [0x7100bc7a48, 0x7100770b8c, 0x7101054b6c, 0x7100b2334c, 0x7100f9fcf4, 0x71007f53d8, 0x71007f5434, 0x7100e7c6d0, 0x71007f53d4, 0x71007f6bec, 0x71007f53e4]
TRAP, POOL = 0x7600000000, 0x7700000000
INITIALIZE_MODULES = 0x71007f5bc4
REGISTER_JOB, ADD_USER_DEPENDENCY, ADD_DEPENDENCY = 0x7100f86ec0, 0x7100f86dec, 0x710106aeb4
BY_PARENT_USER, BY_DEPENDENT_USER = 0x710106af08, 0x710113fbac
GROUPS = {0x7100f8725c: 'ActorAIGroupMgr', 0x7100f87504: 'FootprintMgr'}    # a set-up job and one job per core
CREATE_ENGINE_MODULES = 0x71011d1b14
RETURN = code(0xd65f03c0)

class BootExe(P.Exe):
    """run() gives .trace: the calls in order. heap_db: a HeapDef BYML (not compressed), or None for no heap size file."""
    real = ()       # names out of OTHER that the exe does itself after all
    def __init__(s, game=True, heap_db=None, addresses=None, mask=None, defer=None, consume=None, flags=0x10, count=None, used=None, loader=False, fill=0):
        super().__init__(); u = s.u; s.trace = []; s.game, s.defer, s.consume, s.flags, s.count, s.loader = game, defer, consume, flags, count, loader
        s.used = used or (lambda slot, phase: 0); s.heaps = {}; s.args = {}; s.modules = []; s.heap_db, s.addresses, s.mask = heap_db, addresses, mask; s.returns = {}; s.pool = POOL
        u.mem_map(TRAP, 0x40000); u.mem_write(TRAP, RETURN * 0x10000); u.mem_map(POOL, 0x10000000)
        s.fac = s.register(); s.call(CORE_CONFIGURE); other = {a: n for a, n in OTHER.items() if n not in s.real}
        if fill: u.mem_write(s.q(s.heap + 0x40), bytes([fill]) * 0x2000000)
        for a in [*other, *SILENT, EXP_TRY, EXP_TRY_AT, EXP_CREATE, FRAME_CREATE, TASK]: u.mem_write(a, RETURN)
        for a, n in other.items(): s.hook(a, lambda n=n: s.log(n) or u.reg_write(X[0], 1))
        for a, i in ((EXP_TRY, 0), (EXP_CREATE, 0), (FRAME_CREATE, 0)): s.hook(a, lambda: s.make_heap(s.x(0), s.cstr(s.q(s.x(1)))))
        s.hook(EXP_TRY_AT, lambda: s.make_heap(s.x(1), s.cstr(s.q(s.x(2)))))
        u.hook_add(UC_HOOK_CODE, s._trap, begin=TRAP, end=TRAP + 0x3ffff)
    def zero(s, n): a = s.pool; s.pool += (n + 31) & ~15; return a
    def hook(s, a, f): return s.u.hook_add(UC_HOOK_CODE, lambda *_: f(), begin=a, end=a)
    def log(s, *v): s.trace.append(' '.join(map(str, v)))
    def x(s, i): return s.u.reg_read(X[i])
    def ret(s, v): s.u.reg_write(X[0], v & 0xffffffffffffffff)
    # --- heaps: memory comes from one place; the names, sizes and use are kept here ---
    def make_heap(s, size, name):
        size = size - (1 << 64) if size >> 63 else size
        h = s.zero(0x100); s.w(h, s.heap_table); s.heaps[h] = [name, size, 0]; s.log('heap', name, size); s.ret(h)
    def _heap(s, off):
        h = s.x(0); H = s.heaps.get(h)
        if off == 0x30: s.ret(s.alloc_aligned(s.x(1), s.x(2))); return
        if H is None: raise Exception('heap %x' % h)
        if off == 0x20: s.log('heap.destroy', H[0])
        elif off == 0x28: s.log('heap.adjust', H[0])
        elif off == 0x38: pass
        elif off == 0x90: s.ret(0)      # isInclude, asked only to find the heap that will destroy an object
        elif off == 0x78: s.ret(H[2])
        elif off == 0x98: s.ret(int(H[2] == 0))
        else: raise Exception('heap method %#x' % off)
    def alloc_aligned(s, n, al): al = max(16, abs(al - (1 << 32) if al >> 31 & 1 and al < 1 << 32 else al)); a = s.q(s.heap + 0x40); a = (a + al - 1) & -al; s.w(s.heap + 0x40, (a + n + 31) & ~15); return a
    # --- methods that are recorded ---
    def _trap(s, u, a, z, ud):
        a -= TRAP
        if a >= 0x30000: return s._system(a - 0x30000)
        if a >= 0x20000: return s._heap((a - 0x20000) & 0xffff)
        slot, off = a >> 9, a & 0x1ff; phase = PHASES[off]
        if off == 0x30: s.log(phase, slot, s.x(1) & 0xffffffff); return
        p = s.x(1); h, arg = s.q(p), s.q(p + 0x28); H = s.heaps.get(h)
        s.log(phase, slot, 'heap' if h else 'noheap', 'arg' if arg else 'noarg')
        if arg and s.args.get(arg) != slot: raise Exception('settings of another module')
        if H: H[2] = s.used(slot, phase)
    def _system(s, off):
        if off == 0x10: s.ret(MGR_GAME if s.game else 0)
        else: s.log('GameSystem', GAME_SYSTEM[off], *([s.x(1) & 0xff] if off == 0x28 else []))
    def _table(s, base): t = s.zero(0x200); s.w(t, *[base + 8 * i for i in range(0x40)]); return t
    def set_loader(s): s.u.mem_write(s.ares + 0x48, struct.pack('<I', 2 if s.loader else 1))
    def initialize_modules(s):
        """ModuleSystem::initializeModules once more, with what is set now. The modules are the ones that run() made."""
        s.trace.clear(); p = s.object; s.set_loader()
        for a, v in s.answers.items(): s.u.mem_write(a, code(0x52800000 | (v() & 0xffff) << 5, 0xd65f03c0))
        s.u.ctl_flush_tb(); s.u.mem_write(p + 0x1f8, struct.pack('<I', s.created if s.count is None else s.count)); s.u.mem_write(p + 0x4f8, struct.pack('<I', s.flags))
        m = MGR_GAME
        if not s.game: m = s.zero(16); s.w(m, MGR_ENGINE)
        s.call(INITIALIZE_MODULES, p, m, s.q(p + 0x80), s.module_heap); return s.trace
    def _patch_modules(s):
        """After createModules: each module gets a copy of its method table whose prepare methods are recorded."""
        s.module_heap = s.x(1); p = s.object; n = s.i(p + 0x1f8); b = s.q(p + 0x200); s.created = n
        for i in range(n):
            m = s.q(b + 8 * i); t = s.q(m); c = s.zero(0x200); s.modules.append((m, t)); s.u.mem_write(c, bytes(s.u.mem_read(t, 0x110)))
            for o in PHASES: s.w(c + o, TRAP + (i << 9) + o)
            s.w(m, c)
        if s.count is not None: s.u.mem_write(p + 0x1f8, struct.pack('<I', s.count))
    def _arg_made(s, slot, a):
        s.args[a] = slot
        d = s.q(s.q(a) + 0x10)
        if d not in s.destroyers: s.destroyers.add(d); s.u.mem_write(d, RETURN); s.u.ctl_flush_tb(); s.hook(d, lambda: s.log('settings.destroy', s.args.get(s.x(0), '?')))
    def run(s):
        """ModuleSystem::prepare, start to end."""
        u = s.u; s.destroyers = set(); s.heap_table = s._table(TRAP + 0x20000); gs = s.zero(0x100); s.w(gs, s._table(TRAP + 0x30000)); s.w(G_GAME_SYSTEM, gs)
        layers = s.zero(0x100); u.mem_write(layers + 0x20, struct.pack('<I', 1)); s.w(s.q(G_LAYERS), layers)
        jm = s.zero(0x400); s.call(JOB_MANAGER, jm); s.call(JOB_MANAGER_INIT, jm, s.heap); s.job_manager = jm
        gsys = s.gsys = s.zero(0x800); s.w(gsys + 0xd0, jm); s.w(s.q(G_GSYS), gsys)
        ares = s.ares = s.zero(0x100); s.w(s.q(G_ARES), ares)
        # loading threads and the two that serve them. The game asks for two, and the second one runs on core 0 (0x7102af6f1c); prepare looks for that
        t = s.zero(0x100); s.w(t, s._table(STUB + 0xf000)); u.mem_write(t + 0xb0, struct.pack('<I', 1)); l = s.zero(0x20); s.w(l, t, t); s.w(ares + 0x50, l, t, t); s.set_loader()
        if s.heap_db is not None:
            db = s.zero(0x100); s.w(db, s.put(s.heap_db)); s.call(HEAP_DB_INIT, db); s.w(s.q(G_HEAP_DB), db)
        p = s.object = s.zero(0x600); s.call(CONSTRUCT, p, 0)
        s.make_heap(0, 'top'); s.w(p + 0x80, s.x(0)); 
        s._files(); s.trace.clear()
        param = s.zero(0x10); u.mem_write(param + 8, bytes([s.flags >> 4 & 1]))
        s.hook(TASK_PARAMETER, lambda: s.ret(param)); u.mem_write(TASK_PARAMETER, RETURN)
        u.mem_write(p + 0x4f8, struct.pack('<I', s.flags & ~0x10))
        s._watch_manager(); s.call(PREPARE, p); return s
    def _files(s):
        """What the boot code before ModuleSystem reads: the region mask and the address table."""
        u = s.u
        if s.mask is not None:
            text = s.put(s.mask + b'\0')
            def load(): u.mem_write(s.x(1) + 0x30, struct.pack('<I', len(s.mask))); s.ret(text)
            s.hook(FILE_LOAD, load)
            for a in (FILE_LOAD, FILE_UNLOAD): u.mem_write(a, RETURN)
            s.w(s.q(G_FILE_DEVICES), s.zero(0x10)); s.call(REGION_CREATE, s.heap)
        t = s.zero(0x40); s.call(BYML_ITER, t + 8, s.put(s.addresses)) if s.addresses else None; s.w(s.q(G_ADDRESSES), t)
    def watch_jobs(s):
        """Records the calls that register jobs and dependencies, by graph, for the tables. Call before run()."""
        s.calls = []; inside = [0]; names = lambda g: next((n for n, o in GRAPHS.items() if s.q(s.object + o) == g), '?')
        def job():
            if inside[0]: return
            user, has, o, pr, n, core = struct.unpack('<BB6xQ4xHH5xB2x', s.u.mem_read(s.x(1), 0x20)); s.calls.append((names(s.x(0)), 'job', user if has else None, pr, core))
        def group(n):
            if inside[0]: return
            s.calls.append((names(s.x(0)), 'group', s.u.mem_read(s.x(1), 1)[0], n, s.x(2) & 0xffff)); inside[0] = 1; s.hook(s.u.reg_read(UC_ARM64_REG_LR), lambda: inside.__setitem__(0, 0))
        def other(n): inside[0] or s.calls.append((names(s.x(0)), n, s.x(1) & 0xffff, s.x(2) & 0xffff))
        s.hook(REGISTER_JOB, job)
        for a, n in GROUPS.items(): s.hook(a, lambda n=n: group(n))
        for a, n in ((ADD_USER_DEPENDENCY, 'user'), (ADD_DEPENDENCY, 'id'), (BY_PARENT_USER, 'fromUser'), (BY_DEPENDENT_USER, 'toUser')): s.hook(a, lambda n=n: other(n))
    def manager_calls(s): return [c for c in s.calls if c[0] in ('system', 'background')] + s.calls[s.setup_from:]
    def watch_creation(s):
        """Records the order in which createModules puts the modules in their slots."""
        s.stores = []; t = s.q(MGR_GAME) if s.game else MGR_ENGINE; h = []
        s.hook(s.q(t + 0x20), lambda: h.append(s.u.hook_add(UC_HOOK_MEM_WRITE, lambda u, ty, a, n, v, ud: n == 8 and v and s.stores.append(a), begin=HEAP, end=HEAP + HEAP_SIZE)) if not h else None)
        s.hook(s.q(t + 0x28), lambda: h and h[0] and (s.u.hook_del(h[0]), h.__setitem__(0, 0)))
        s.hook(s.q(t + 0x58), lambda: hasattr(s, 'setup_from') or setattr(s, 'setup_from', len(s.calls)))
        s.calc_priority = s.call(s.q(t + 0x40), 0) & 0xffff
    def creation_order(s):
        b = s.q(s.object + 0x200); out = []
        for a in s.stores:
            if b <= a < b + 8 * s.created and (a - b) // 8 not in out: out.append((a - b) // 8)
        return out
    def stage_ids(s): return {struct.unpack('<H', s.u.mem_read(s.job_manager + 0x1a8 + 0x10 * i, 2))[0]: (i // 2, 'end' if i & 1 else 'begin') for i in range(14)}
    def _watch_manager(s):
        t = s.q(MGR_GAME) if s.game else MGR_ENGINE
        s.hook(s.q(t + 0x28), s._patch_modules)
        s.answers = {}
        for o, n in ((0x48, 'defer'), (0x50, 'consume')):
            a = s.q(t + o)
            if getattr(s, n) is None: setattr(s, n, s.call(a, 0) & 0xffffffff)
            s.answers[a] = lambda n=n: getattr(s, n)
            s.u.mem_write(a, code(0x52800000 | (getattr(s, n) & 0xffff) << 5, 0xd65f03c0))
        a = s.q(t + 0x68); s.hook(a, lambda: s._arg_call())
    def _arg_call(s):
        slot = s.x(1) & 0xff; s.log('settings', slot); lr = s.u.reg_read(UC_ARM64_REG_LR)
        if lr not in s.returns: s.returns[lr] = 1; s.hook(lr, lambda: s.x(0) and s._arg_made(s.slot, s.x(0)))
        s.slot = slot
    # --- what came out ---
    def graph(s, off):
        """A job graph: jobs (id, priority, count, kind, core, held, tag, name, user id), dependencies, dependencies by user id."""
        g = s.q(s.object + off); jobs, u = [], s.u; ids = struct.unpack('<256H', u.mem_read(g + 0x70, 512)); user = {v: i for i, v in enumerate(ids) if v != 0xffff}
        for i in range(s.i(g + 8)):
            r = s.q(s.q(g + 0x10) + 8 * i); a, pr, n, k, c, o, tag = struct.unpack('<HHHBBQi', u.mem_read(r, 20))
            jobs.append((a, pr, n, k, c & 0x1f, c >> 5, tag, s.cstr(s.q(o + 8)) if s.q(o + 8) else '', user.get(a)))
        dep = [struct.unpack('<HH', u.mem_read(s.q(s.q(g + 0x38) + 8 * i), 4)) for i in range(s.i(g + 0x30))]
        ud = [tuple(u.mem_read(s.q(s.q(g + 0x58) + 8 * i), 3)) for i in range(s.i(g + 0x50))]
        return jobs, dep, ud, (s.i(g + 0xc), s.i(g + 0x34), s.i(g + 0x54))

GRAPHS = {'system': 0x4c8, 'background': 0x4d0, 'gsysCalc': 0x4d8, 'gsysDraw': 0x4e0}
def unpack(path):
    import zstandard
    with open(path, 'rb') as f: d = f.read()
    return zstandard.ZstdDecompressor().decompress(d, max_output_size=1 << 24) if path.endswith('.zs') else d
def romfs_files(romfs):
    """The romfs files that the startup reads."""
    s = romfs + '/System/'
    return dict(heap_db=unpack(s + 'HeapSize/Product.Nin_NX_NVN.HeapDef.byml.zs'), addresses=unpack(s + 'AddressTable/Product.121.Nin_NX_NVN.atbl.byml.zs'), mask=unpack(s + 'RegionLangMask.txt'))
