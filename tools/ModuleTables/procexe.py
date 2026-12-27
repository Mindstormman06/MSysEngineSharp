# Runs the process layer of the TotK 1.2.1 exe (shaft::baseproc) under Unicorn: the manager, its lists and dependencies, requests, units,
# links, the queue of creations with its threads, the job graph of the processes, and the queue and workers that run it.
# The processes are made up: the exe's own BaseProc, with a method table whose virtual methods are recorded. What they answer, and what
# they ask for from inside, comes from the case. Everything around them is the exe's.
from frameexe import *

CREATE_INSTANCE, MGR_INITIALIZE, INIT_QUEUE = 0x710116e550, 0x71011713f0, 0x7101266154
CREATE_PROC, CTOR, PROC_TABLE, LINK_COUNT = 0x71007fd2c4, 0x7100be76e0, 0x71045fc830, 0x7104722270
REQUEST_CREATE, UPDATE_QUEUE, CREATE_THREAD_CALC, FROM_REQUEST = 0x7100ab9ebc, 0x7101956e4c, 0x710244a634, 0x7100cf0820
PROCESS_LISTS, CLEAR_GRAPH, REGISTER_GRAPH, SUBMIT_SYNC, BASEPROC_WORKER = 0x71008ed56c, 0x710245a748, 0x7100a87a28, 0x7100a861f4, 0x71008a5e30
TRY_ADD, TRY_REMOVE, INC_MASK, DEC_MASK = 0x7100a2c958, 0x7100f517a4, 0x7100aba248, 0x710076f104
REQUESTS = {'delete': 0x710083aa68, 'sleep': 0x710083ac04, 'wake': 0x7100aedc50, 'pause': 0x7100786948, 'unpause': 0x7100ba9e90, 'reset': 0x71015aa75c, 'push': 0x7102449170, 'release': 0x7100d5b6f0}
SET_PROC, TAKE_UNIT, CLEAR_UNIT, CLEAR_FAILED, ACQUIRE = 0x710086a288, 0x7100aba3d0, 0x7100ab91a8, 0x7100cdc49c, 0x7100d5b5fc
IS_DEPENDENT, IS_PARENT, HAS_REQUEST, HANDLE_CLEAR, HANDLE_CANCEL = 0x7100750b88, 0x71007d3c58, 0x710062d880, 0x710067da4c, 0x710119480c
HANDLE_ASKS = 0x710128ba24, 0x7101240744, 0x7100fc128c, 0x7101116550, 0x710158b5b8       # in use, creating, success, failure, cancelled
QUEUE_ASKS = 0x7101258ec4, 0x7101959878, 0x71013e61a0, 0x7101994ed0         # no requests, deleting, creating, no request to delete
PENDING, HIGHEST = 0x7101957ec4, 0x7101959a48
CONNECT, DISCONNECT, SET_LINK_MASK, LINK_VALID = 0x7100809ecc, 0x71009de880, 0x7101056900, 0x71009ee828
ALL_DELETED, REQUESTS_EMPTY = 0x7101994ed0, 0x7101258ec4
FINISH_INIT, FRAME_HEAP, EXP_HEAP = 0x7100d651b0, 0x71007fdcdc, 0x7100ed9578
ARG_END = 0x71007fd1a8
KEEP_ARCHIVE = 0x71007fd538          # ares::ReferenceThreadLocalArchive: keeps the loaded archive of the thread while a process is made
PT = 0x7800000000       # traps of this file
METHODS_P = {0x48: 'prepare', 0x50: 'postInitialize', 0x60: 'initialize', 0x68: 'heapSize', 0x70: 'onFinalize', 0x78: 'destroy1', 0x80: 'onReset', 0x88: 'preFinalize',
             0x90: 'destroy0', 0x98: 'onDeleted', 0xa0: 'isReady', 0xa8: 'isIgnitable', 0xb8: 'updateUserState', 0xc0: 'onSleep', 0xc8: 'onPause', 0xd0: 'onCancelPause', 0xd8: 'onDelete',
             0xe0: 'onRequestDelete', 0xe8: 'onRequestCancelDelete', 0xf0: 'onRequestSleep', 0xf8: 'onRequestCancelSleep', 0x100: 'onRequestPause', 0x108: 'onRequestCancelPause'}
REASON = {'onRequestDelete', 'onRequestCancelDelete', 'onRequestSleep', 'onRequestCancelSleep', 'onRequestPause', 'onRequestCancelPause'}
SILENT_P = (0x18, 0x20, 0x28, 0x30)     # category, names and icon, for tools
SIZES = {8: 'Q', 4: 'I', 2: 'H', 1: 'B'}

ACTOR_CALC, QUEUE_NEW, FAR_DELETE, PLACEMENT_CALC, G_PLACEMENT, G_CREATION = 0x7100a85380, 0x7101266750, 0x7100a88bec, 0x7100a874b8, 0x710462f748, 0x710462e3f8
ACTOR_JOBS = {a for a, n in JOBS.items() if n in ('StartBaseProc', 'EntryJobsBgGraphics', 'RunBaseProc')}

class ProcExe(FrameExe):
    LEFT_OUT = FAR_DELETE, PLACEMENT_CALC
    turns = 6       # caller, two workers of gsys, three of the processes
    asks = False    # whether all is done, after each step, and what the threads are at while something is made. For the series of requests only
    whole = False   # during a whole frame: the actor module does its part
    def run(s):
        s.procs = []; s.proc_no = {}; s.job_no = {}; s.create_threads = {}; s.executors = {}; s.posted = []; s.waiting_new = {}; s.safe = 0; s.paused = []
        first = {f: bytes(s.u.mem_read(f, 4)) for f in ACTOR_JOBS}; super().run(); s.first = first; u = s.u; u.mem_map(PT, 0x10000); u.mem_write(PT, RETURN * 0x4000); u.hook_add(UC_HOOK_CODE, s._ptrap, begin=PT, end=PT + 0xffff)
        u.mem_write(KEEP_ARCHIVE, RETURN)
        for a in (FRAME_HEAP, EXP_HEAP): u.mem_write(a, RETURN); s.hook(a, s._proc_heap)
        s.hook(CREATE_PROC, lambda: s._begin(s.x(1)))
        s.hook(FINISH_INIT, lambda: s.log('finishInitialization', s.proc_no[s.x(0)], s.x(1) & 0xffffffff))
        t = s.zero(0x200); s.w(t, *[PT + 0x500 + 8 * i for i in range(0x40)]); s.w(s.tls, t); u.mem_write(s.tls + 0xa8, struct.pack('<I', 0x77))
        # create(factory, arg): makes the process and runs the exe's constructor
        A, B = PT + 0x200, PT + 0x208; c = s.creator = s.zero(0x80); lit = lambda n, i: 0x58000009 | ((n - i) * 4 & 0xfffff) // 4 << 5
        words = [0xa9bf4ffe, lit(12, 1), 0xd63f0120, 0xaa0003f3, lit(14, 4), 0xd63f0120, 0xaa1303e0, lit(16, 7), 0xd63f0120, 0xaa1303e0, 0xa8c14ffe, 0xd65f03c0]
        u.mem_write(c, code(*words)); s.w(c + 48, A, CTOR, B); u.ctl_flush_tb()
        s.mark = s.pool, s.q(s.heap + 0x40); s.boot_heaps = {h: list(v) for h, v in s.heaps.items()}; s.settings = next(a for a, i in s.args.items() if i == ACTOR); return s
    def _vsnprintf(s):
        if b'%p' in s.u_bytes(s.x(2)): s.u.mem_write(s.x(0), b'\0'); return 0       # the name that a thread shows while it works, with an address in it
        return super()._vsnprintf()
    # --- threads: also those of the processes ---
    def _message(s):
        t = s.x(0)
        if t in s.create_threads: s.posted.append((t, s.x(1))); s.log('post', s.create_threads[t], {0x72716372: 'create', 0x7271646c: 'delete', 0x72717071: 'update'}[s.x(1)]); s.ret(1); return
        if t in s.executors: s.pending[3 + s.executors[t]] = t; s.ret(1); return
        super()._message()
    def _entry(s, t): return BASEPROC_WORKER if t >= 3 else super()._entry(t)
    # --- a manager for a case ---
    def start(s, links, jobs, deps, depq, units, ring, delq):
        """createInstance, initialize and initializeJobQueue with the game's settings, except for the sizes."""
        u = s.u; pool, heap = s.mark; now = s.q(s.heap + 0x40)
        if s.pool > pool: u.mem_write(pool, bytes(s.pool - pool + 0x100))
        if now > heap: u.mem_write(heap, bytes(now - heap))
        s.pool = pool; s.w(s.heap + 0x40, heap); s.trace.clear(); s.heaps = {h: list(v) for h, v in s.boot_heaps.items()}; s.procs = []; s.proc_no = {}; s.job_no = {}; s.posted = []; s.create_threads = {}; s.executors = {}; s.events = {}; s.waiting.clear(); s.pending.clear(); s.safe = 0
        s.refs = {}; s.handles = {}; s.links = {}; s.places = {}; s.requests = {}; s.shown = {}; s.answers = '0'; s.ai = 0; s.acts = ['-']; s.ki = 0; s.budget = 0; s.dead = set()
        s.w(G_BASEPROC, 0); s.call(CREATE_INSTANCE, s.heap); m = s.mgr = s.q(G_BASEPROC); s.w(LINK_COUNT, 0)
        a = s.zero(0x300); u.mem_write(a, bytes(u.mem_read(s.settings, 0x298))); a += 8
        s.w(a, s.heap, s.heap); u.mem_write(a + 0x10, struct.pack('<IIHHIII', links, jobs, deps, depq, units, ring, delq)); s.w(a + 0x48, 0, 0, 0); s.w(a + 0x60, 0)
        s.call(MGR_INITIALIZE, m, a); s.queue_mgr = q = s.q(m + 0x430)
        for i in range(s.i(q)): s.create_threads[s.q(s.q(q + 8) + 8 * i)] = i
        s.call(INIT_QUEUE, m, a); w = s.q(s.q(m + 0x80) + 0x10)
        for i in range(s.i(w)): t = s.q(s.q(s.q(w + 8) + 8 * i) + 8); s.executors[t] = {1: 0, 2: 1, 4: 2}[s.i(t + 0xb0)]
        for c in range(3): u.mem_write(s.q(m + 0x80) + 0x20 + 4 * c, struct.pack('<I', 0x80 + c))
        s._start_module(); s.caller_runs = s.b(w + 0xf9) & 1; s.trace.clear(); s.sizes = links, jobs, deps, depq, units, ring, delq
    # --- whole frames ---
    def _start_module(s):
        """What prepare_ and postWorkerPrepare_ of the actor module leave behind, without the managers of actors."""
        u, a = s.u, s.modules[ACTOR][0]
        for f, b in s.first.items(): u.mem_write(f, b)
        for f in s.LEFT_OUT: u.mem_write(f, RETURN)
        q = s.zero(200); caps = s.put(struct.pack('<4H', 0x200, 0x40, 0x80, 0x600)); s.call(QUEUE_NEW, q, s.heap, caps); s.w(a + 0x140, q); u.mem_write(a + 0x14c, bytes(0x17)); u.mem_write(a + 0x161, b'\3\xff\1'); u.mem_write(a + 0x128, b'\xff\xff')
        s.placement = s.zero(0x200); s.w(s.q(G_PLACEMENT), 0); u.ctl_flush_tb(); f = s.i(s.object + 0x4f8); u.mem_write(s.object + 0x4f8, struct.pack('<I', f & ~6))
        for h in s.paused: s.call(RELEASE_PAUSE, h)
        s.paused = []; s.call(PROCESS_PAUSE, s.object)
    def _turn(s, t):
        super()._turn(t); s.u.mem_write(s.tls + 0xa8, struct.pack('<I', 0x77 + t if t < 3 or not s.whole else 0x80 + t - 3))
    def _trap(s, u, a, z, ud):
        super()._trap(u, a, z, ud)
        if s.whole and a - TRAP == (ACTOR << 9) + 0x60: u.reg_write(UC_ARM64_REG_PC, ACTOR_CALC)
    def whole_frame(s, yields):
        s.yields = yields; s.ran = 0; s.budget = 12; s.whole = True; at = len(s.trace)
        try: s.go(PRESENTATION, s.info, s.framework); s.go(DRAW, s.object); s.log('calc phase'); s.go(MODULE_CALC, s.object); s.log('done')
        except Hang: s.log('hang'); raise
        finally:
            s.yields = None; s.whole = False; keep = []
            for l in s.trace[at:]:      # what the other modules and jobs do is the matter of framereference.py
                w = l.split(' ')
                if w[0] == 'calc' and w[1] != 'phase': l = 'calc %s %s' % (w[1], w[2]) if w[2] == str(ACTOR) else None
                elif w[0] in ('gsysCalc', 'actorEvent', 'GameSystem', 'sead'): l = None
                elif w[0] == 'job' and w[2] not in ('sleep', 'calc', 'StartBaseProc', 'EntryJobsBgGraphics', 'RunBaseProc'): l = None
                if l: keep.append(l)
            s.trace[at:] = keep
    def _proc_heap(s):
        p = s.waiting_heap; s.log('heap', s.x(0));
        if p: s.ret(0); return
        h = s.zero(0x100); s.w(h, s.heap_table); s.w(h + 0x38, s.parent_heap()); s.heaps[h] = ['proc', 0, 0]; s.ret(h)
    def parent_heap(s):
        if 'parent' not in s.links: h = s.zero(0x100); s.w(h, s.heap_table); s.heaps[h] = ['parent', 0, 0]; s.links['parent'] = h
        return s.links['parent']
    def _heap(s, off):
        if off in (0xa0, 0xb0): s.ret(1); return
        if off == 0x28: s.log('heap.adjust'); s.ret(0); return
        super()._heap(off)
    # --- made-up processes ---
    def answer(s): c = int(s.answers[s.ai % len(s.answers)]); s.ai += 1; return c
    def _ptrap(s, u, a, z, ud):
        k = a - PT
        if k == 0x200:      # the process is made
            n = s.creating; o = s.zero(0x240); s.procs.append(o); s.proc_no[o] = len(s.procs) - 1; assert n['no'] == s.proc_no[o]; u.reg_write(X[0], o); return
        if k == 0x208:
            o = s.x(19); n = s.creating; t = s.zero(0x118); u.mem_write(t, bytes(u.mem_read(PROC_TABLE, 0x118)))
            for f in (0x38, 0x40, *METHODS_P, *SILENT_P): s.w(t + f, PT + f)
            s.w(o, t); i = s.proc_no[o]; s.log('made', i, 'id', s.i(o + 0x10), 'link', int(s.q(o + 0x1a8) != 0))
            for j in n['jobs']:
                st, pr, iv, of, core, fl = j; l = s.zero(0x40); b = s._job(iv, of, core, (0, i, st, pr)); s.w(l + 0x10, o); u.mem_write(l + 0x20, bytes([pr, pr, fl])); s.w(l + 0x28, b); s.w(o + 0x30 + st * 0x40 + pr * 8, l)
            if n['sleepjob']: iv, of, core = n['sleepjob']; l = s.zero(0x40); s.w(l + 0x10, s._job(iv, of, core, (1, i, 0, 0))); s.w(o + 0x130, l)
            return
        if k == 0x210: s.log('factory none'); s.ret(0); s._at_work(); return
        if k in (0x38, 0x40): i = s.proc_no[s.x(0)]; s.dead.add(i); s.log('destroy', i); return
        if k in METHODS_P: return s._method(METHODS_P[k])
        if k in SILENT_P: s.ret(0); return
        if 0x500 <= k < 0x700: s.ret(0x10 if s.safe or s.whole else 0) if k == 0x560 else None; return
        if k == 0x240 + 0x38: s.log('factory delete'); return
        if k == 0x700: s.log('created', s.proc_no[s.x(1)] if s.x(1) else -1, s.x(2) & 1); s._at_work(); return
        if k == 0x740: s.log('not created'); s._at_work(); return
        if k == 0x780: v = s.answer() * 3 % 7; s.log('priority', v); s.ret(v); return
        if k == 0x7c0 + 0x38: s.log('request freed'); return
        if k in (0x718, 0x758, 0x798): return
        if k == 0x810: return s._run_job()
        raise Exception('trap %x' % k)
    def _job(s, interval, offset, core, no):
        j = s.zero(0x40); t = s.zero(0x40); s.w(t, *[PT + 0x800 + 8 * i for i in range(8)]); s.w(j, t); s.u.mem_write(j + 0x10, struct.pack('<HBBBB', 0xffff, interval, offset, core, 0)); s.job_no[j] = no; return j
    def _run_job(s):
        k, i, st, pr = s.job_no[s.x(0)]; s.log('job', s.current, 'sleep' if k else 'calc', i, *(() if k else (st, pr)), '%x' % (s.i(s.mgr + 0x424) & 0xffff00)); s._act()
        if s.pc_set: return
        if s.yields and s.yields[s.ran % len(s.yields)] == '1': s.waits = GO_ON; s.u.emu_stop()
        s.ran += 1
    def _method(s, n):
        i = s.proc_no[s.x(0)]; s.pc_set = False
        if n in REASON: v = s.x(1); s.log(n, i, s.i(v) if v >> 32 else v & 0xffffffff, *([s.x(2)] if n == 'onRequestCancelSleep' else [])); s._act(); return
        if n == 'heapSize': s.ret(0x100); return
        if n == 'updateUserState':
            f = s.x(1) & 0xffffffff; d = s.answer(); v = f & ((d & 7) << 26 | (d & 7) << 29) & 0xffffffff; s.log(n, i, '%x' % f, '%x' % v); s.u.mem_write(s.x(2), struct.pack('<I', v)); return
        if n in ('isReady', 'isIgnitable', 'preFinalize', 'prepare', 'initialize', 'postInitialize'):
            d = s.answer(); v = d < {'isReady': 6, 'isIgnitable': 7, 'preFinalize': 7}.get(n, 9)
            if n == 'postInitialize': v = 1 if v else 3
            s.log(n, i, int(v)); s.ret(int(v)); return
        s.log(n, i); s._act()
    def _act(s):
        """The process asks for something from inside the method. The exe's function returns to where the method was called."""
        s.pc_set = False
        if s.budget <= 0: return
        a = s.acts[s.ki % len(s.acts)]; s.ki += 1
        if a == '-': return
        c = s._request(a.split(':'))
        if c: s.budget -= 1; s.log('act', a); s.pc_set = True; s._jump(*c)
    def _request(s, a):
        k = a[0]; i = int(a[1]) % max(1, len(s.procs)); v = [int(x) for x in a[2:]]
        if i >= len(s.procs) or i in s.dead: return None
        p = s.procs[i]
        if k in ('dep', 'undep'):
            j = v[0] % len(s.procs)
            return None if j in s.dead or i == j else (TRY_ADD if k == 'dep' else TRY_REMOVE, s.mgr, p, s.procs[j])
        return (REQUESTS[k], s.mgr, p) if k == 'release' else (REQUESTS[k], p, *v)
    # --- the steps of a case ---
    def step(s, a):
        k, *v = a; s.budget = 6; m = s.mgr; n = lambda i: int(v[i])
        if s.safe: s.u.mem_write(m + 0x428, struct.pack('<I', 0x77))      # as during processLists
        if k == 'answers': s.answers, s.ai = v[0], 0; s.acts = v[1].split(','); s.ki = 0; return
        if k == 'req':
            c = s._request(v); s.log('r', s.call(*c) & 1 if c else '-')
        elif k == 'new': s.new(v)
        elif k == 'threads': s.run_threads()
        elif k == 'update': s.call(UPDATE_QUEUE, m)
        elif k == 'lists': s.call(PROCESS_LISTS, m); s.log('deleted', s.call(ALL_DELETED, m) & 1)
        elif k == 'limit': s.u.mem_write(m + 0x42c, struct.pack('<i', n(0)))
        elif k == 'safe': s.safe = n(0)
        elif k == 'batch': s.u.mem_write(s.q(m + 0x190 + n(0) * 0x40 + n(1) * 8) + 0x28, struct.pack('<I', n(2)))
        elif k == 'prio':       # process, stage, priority, new one
            l = s.live(n(0)) and s.q(s.procs[n(0)] + 0x30 + n(1) * 0x40 + n(2) * 8)
            if l: s.u.mem_write(l + 0x21, bytes([n(3)])); s.log('r', s.call(REQUESTS['push'], s.procs[n(0)], 24) & 1)
        elif k == 'ref':
            if s.live(n(1)): r = s.refs.setdefault(n(0), s.zero(16)); s.log('r', s.call(SET_PROC, r, s.procs[n(1)]) & 1)
        elif k == 'unref':
            r = s.refs.get(n(0)); o = s.q(r) if r else 0
            if o and s.proc_no[o] not in s.dead: s.call(SET_PROC, r, 0)
            elif r: s.w(r, 0, 0)
        elif k == 'link':       # link, process, avoid-delete kind
            l = s._link(n(0))
            if s.live(n(1)): s.log('r', s.call(CONNECT, l, s.procs[n(1)], n(2)) & 1)
        elif k == 'unlink': s.call(DISCONNECT, s._link(n(0)))
        elif k == 'linkmask': s.log('r', s.call(SET_LINK_MASK, s._link(n(0)), n(1)) & 1)
        elif k == 'valid': s.log('r', s.call(LINK_VALID, s._link(n(0))) & 1)
        elif k == 'take': s.log('r', s.call(TAKE_UNIT, s._handle(n(0))) & 1)
        elif k == 'clear': s.log('r', s.call(CLEAR_UNIT, s._handle(n(0)), n(1)) & 1)
        elif k == 'clearFailed':
            u = s.q(s._handle(n(0)))
            if u: s.log('r', s.call(CLEAR_FAILED, u) & 1)
        elif k == 'acquire':
            h = s._handle(n(0)); u = s.q(h)
            if u and s.i(u) & 0xffff == 3: o = s.call(ACQUIRE, u, n(1), 0); s.w(h, 0); s.log('acquired', s.proc_no[o] if o else -1)
        elif k == 'before':     # two processes: what runs before what
            if s.live(n(0)) and s.live(n(1)): p, o = s.procs[n(0)], s.procs[n(1)]; s.log('before', *(s.call(f, *x) & 1 for f, x in ((IS_DEPENDENT, (p, o)), (IS_DEPENDENT, (o, p)), (IS_PARENT, (o, p)), (HAS_REQUEST, (p, o)), (HAS_REQUEST, (o, p)))))
        elif k == 'status': s.log('status', *(s.call(f, s._handle(n(0))) & 1 for f in HANDLE_ASKS))
        elif k == 'letHandle': s.call(HANDLE_CANCEL if n(1) else HANDLE_CLEAR, s._handle(n(0)))
        elif k == 'graph': s.graph_step(v)
        elif k == 'run': s.run_graph(v[0])
        elif k == 'frame': s.whole_frame(v[0])
        elif k == 'physics':    # process, stage and priority of its job
            i, st, pr = n(0), n(1), n(2); o = s.procs[i] if i >= 0 and s.live(i) and s.q(s.procs[i] + 0x30 + st * 0x40 + pr * 8) else 0; a = s.modules[ACTOR][0]; s.w(a + 0x158, o); s.u.mem_write(a + 0x160, bytes([st, pr]))
        elif k == 'skip': s.w(s.q(G_PLACEMENT), s.placement if n(0) else 0); s.u.mem_write(s.placement + 0x11c, struct.pack('<I', 0x20000 * n(0)))
        elif k == 'hold': h = int(v[0], 16); s.paused.append(h); s.log('r', s.call(REQUEST_PAUSE, h) & 1)
        elif k == 'letGo': h = int(v[0], 16); s.log('r', s.call(RELEASE_PAUSE, h) & 1); h in s.paused and s.paused.remove(h)
        else: raise Exception(k)
        s.show()
    def live(s, i): return i < len(s.procs) and i not in s.dead
    def _link(s, i):
        if i not in s.links: l = s.links[i] = s.zero(0x20); s.u.mem_write(l + 0x10, struct.pack('<iBBB', -1, 1, 0, 0))
        return s.links[i]
    def _handle(s, i): return s.handles.setdefault(i, None) or s.handles.__setitem__(i, s.zero(16)) or s.handles[i]
    def new(s, v):
        """no of the request, how (direct, or kind of queue), priority, heap fails, starts asleep, factory gives none, parent, dependent, handle, jobs, sleep job, place, handle for the place"""
        no, how, pr, noheap, asleep, none, par, dep, handle, jobs, sl, place, over = v; r = s.zero(0x170); u = s.u; f = s.zero(16); name = s.put(b'P%s\0' % no.encode()); t = lambda o: (lambda q: (s.w(q, *[PT + o + 8 * i for i in range(8)]), q)[1])(s.zero(0x40))
        s.w(f, t(0x240)); s.w(r, f, 0, PT + 0x210 if none == '1' else s.creator); s.w(r + 0x18, name, 0x40, 0, 0, 0x1000); u.mem_write(r + 0x18 + 0x28, bytes([int(asleep), 0, 0, 0, 1]))
        for o, x in ((0x60, par), (0x68, dep)):        # as the copy of the argument does it (0x7100cf09bc): the request holds the process
            p = s.procs[int(x)] if int(x) >= 0 and s.live(int(x)) else 0; d = s.q(p + 0x1a8) if p else 0
            if d: s.call(INC_MASK, d + 0x50, 2); s.w(r + 0x18 + o, p)
        h = s.q(s._handle(int(handle))) if handle != '-' else 0
        if place != '-':        # a place for links that is kept. Only for one process at a time.
            if place not in s.places: d = s.places[place] = s.zero(0x60); u.mem_write(d + 0x48, struct.pack('<i', -1)); u.mem_write(d + 0x58, b'\1')
            d = s.places[place]
            if not s.q(d + 0x40): l = s.zero(0x18); s.w(l + 8, d, s.q(s._handle(int(over)))); s.w(r + 0x18 + 0x18, l)
        s.w(r + 0x98, h); s.w(r + 0xa0, name); u.mem_write(r + 0xa8, struct.pack('<I', 0x40)); s.w(r + 0xf0, t(0x700)); s.w(r + 0x110, t(0x740)); s.w(r + 0x140, t(0x780)); u.mem_write(r + 0x138, struct.pack('<Ii', 0, int(pr)))
        d = s.zero(16); s.w(d, t(0x7c0)); s.w(r + 0x160, d)
        info = dict(noheap=noheap == '1', jobs=[[int(x) for x in j.split('.')] for j in jobs.split(',')] if jobs != '-' else [], sleepjob=[int(x) for x in sl.split('.')] if sl != '-' else None); s.requests[r] = info
        if how == 'direct': o = s.call(FROM_REQUEST, s.mgr, r); s.log('gives', s.proc_no[o] if o else -1); s.call(ARG_END, r + 0x18)
        else: s.log('r', s.call(REQUEST_CREATE, s.queue_mgr, r, int(how)) & 1)
    def _begin(s, r): s.creating = {**s.requests[r], 'no': len(s.procs)}; s.waiting_heap = s.creating['noheap']
    def _highest(s): q = s.queue_mgr; return max([s.i(s.q(s.q(q + 8) + 8 * i) + 0x158) for i in range(s.i(q))])
    def _at_work(s): s.log('at work', s._highest()) if s.asks else None
    def run_threads(s):
        """The threads for creating and deleting take their messages, in the order in which they were sent."""
        while s.posted: t, m = s.posted.pop(0); s.log('thread', s.create_threads[t]); s.call(CREATE_THREAD_CALC, t, m)
    def graph_step(s, v):
        """stages, sleep jobs, process (-1: none), stage and priority of its job, mode, split. The exe reads from address 0 if the process has no job there, and takes an old number if the stage of the job is not in the graph."""
        mask, sleep, p, st, pr, mode, split = map(int, v); o = s.procs[p] if p >= 0 and mask >> st & 1 and s.live(p) and s.q(s.procs[p] + 0x30 + st * 0x40 + pr * 8) else 0; info = s.zero(0x40); s.call(CLEAR_GRAPH, s.mgr)
        u = s.u; u.reg_write(UC_ARM64_REG_SP, STACK + 0x1fe000); s.sp_args = struct.pack('<iII', -1, mode, split)
        r = s.call_stack(REGISTER_GRAPH, [s.mgr, info, mask, sleep, o, st, pr, 0xffffffff], [mode, split]); s.log('end', r & 0xffff); g = s.q(s.q(s.mgr + 0x80))
        base = {s.q(s.mgr + 0x88 + 0x40 * a + 8 * b): 'g%d.%d' % (a, b) for a in range(4) for b in range(8)}; base[s.q(s.mgr + 0x188)] = 'end'
        base.update({s.q(s.mgr + 0x190 + 0x40 * a + 8 * b): 's%d.%d' % (a, b) for a in range(4) for b in range(8)}); base.update({j: ('z%d' % n[1] if n[0] else 'p%d.%d.%d' % n[1:]) for j, n in s.job_no.items()})
        for i in range(s.i(g + 8)):
            a, f, n, kd, c, j, tag = struct.unpack('<HHHBBQi', u.mem_read(s.q(s.q(g + 0x10) + 8 * i), 20)); s.log('node', a, base[j], '%x' % f, n, kd, '%x' % c, tag)
        s.log('edges', *('%d>%d' % struct.unpack('<HH', u.mem_read(s.q(s.q(g + 0x38) + 8 * i), 4)) for i in range(s.i(g + 0x30))))
    def call_stack(s, f, regs, stack):
        for i, v in enumerate(regs): s.u.reg_write(X[i], v)
        sp = STACK + 0x1ff000 - 0x40; s.w(sp, *stack); s.u.reg_write(UC_ARM64_REG_SP, sp); s.u.reg_write(UC_ARM64_REG_LR, RET); s.u.emu_start(f, RET); return s.x(0)
    def run_graph(s, yields):
        s.yields = yields; s.ran = 0; s.budget = 12
        try: s.go(SUBMIT_SYNC, s.mgr, 7); s.log('done')
        except Hang: s.log('hang'); raise
        finally: s.yields = None
    # --- state ---
    def list(s, head, at):
        """The processes of an intrusive list, in order."""
        out = []; a = s.q(head + 8)
        while a != head: out.append(s.proc_no[a - at]); a = s.q(a + 8)
        return out
    def show(s):
        m, u = s.mgr, s.u; now = {}; L = lambda v: '[%s]' % ' '.join(map(str, v))
        for i, p in enumerate(s.procs):
            if i in s.dead: continue
            d = bytes(u.mem_read(p, 0x218)); st, fl, f2 = struct.unpack_from('<III', d, 0x24); link = struct.unpack_from('<Q', d, 0x1a8)[0]; head, n = struct.unpack_from('<ii', d, 0x1cc); cap = struct.unpack_from('<i', d, 0x1c8)[0]
            unit = struct.unpack_from('<Q', d, 0x1b8)[0]; ring = [struct.unpack_from('<H', d, 0x1d4 + 2 * ((head + k) % cap))[0] for k in range(n)]
            now['p%d' % i] = '%d %x %x ref %d mask %s unit %s deps %s' % (st, fl, f2 & 7, struct.unpack_from('<i', d, 0x1b0)[0], '%x' % s.q(link + 0x50) if link else '-', s.unit(unit), L(ring))
        now['active'] = L(s.list(m + 0x68, 0x188)); now['deleting'] = L(s.list(m + 0x388, 0x188)); now['requests'] = '%d %s %s %s' % (s.i(m + 0x408), *(L(s.list(m + o, 0x198)) for o in (0x3c0, 0x3d8, 0x3f0)))
        b = s.q(m + 0x2d0); calc = []
        for st in range(4):
            for pr in range(8):
                h = b + st * 0xc0 + pr * 0x18; a = s.q(h + 8); e = []
                while a != h: e.append(s.proc_no[s.q(a + 0x10)]); a = s.q(a + 8)
                assert len(e) == s.i(h + 0x10)
                if e: calc.append('%d.%d%s' % (st, pr, L(e)))
        now['calc'] = ' '.join(calc); h = m + 0x2d8; a = s.q(h + 8); e = []
        while a != h: e.append(s.job_no[s.q(a + 0x10)][1]); a = s.q(a + 8)
        now['asleep'] = L(e); n = s.i(m + 0x300); d = s.q(m + 0x308); now['dependencies'] = ' '.join('%d>%d' % tuple(s.proc_no[x] for x in struct.unpack('<QQ', u.mem_read(s.q(d + 8 * i), 16))) for i in range(n))
        now['frame'] = '%d count %d calc %d %d' % (s.i(m + 0x418), s.i(m + 0x41c), s.i(s.modules[ACTOR][0] + 0x154), s.i(s.modules[ACTOR][0] + 0x150)); q = s.queue_mgr; now['queue'] = 'delete %d create %d %d %d' % (s.i(q + 0xa8) - s.i(q + 0xac), s.i(q + 0x60) - s.i(q + 0x64), s.i(q + 0xbc), s.i(q + 0x90) - s.i(q + 0x94))
        pool = s.q(0x7104722238); now['units'] = ' '.join('%d.%x:%s' % (s.i(pool + 0x30 * i) & 0xffff, s.i(pool + 0x30 * i) >> 16 & 0xffff, s.no(s.q(pool + 0x30 * i + 8))) for i in range(s.sizes[4]))
        now['handles'] = ' '.join('%d:%s' % (i, s.unit(s.q(h))) for i, h in sorted(s.handles.items()))
        for i, l in sorted((k, v) for k, v in s.links.items() if k != 'parent'): now['l%d' % i] = '%d %d %d' % (s.i(l + 0x10), s.b(l + 0x15), s.b(l + 0x16))
        if s.asks: now['busy'] = '%d%d%d%d of %d highest %d' % (*(s.call(f, m) & 1 for f in QUEUE_ASKS), s.call(PENDING, m) & 0xffffffff, (s.call(HIGHEST, m) & 0xffffffff ^ 0x80000000) - 0x80000000)
        for k, v in now.items():
            if s.shown.get(k, '') != v: s.log('=', k, v)
        s.shown = now
    def no(s, p): return s.proc_no.get(p, -1) if p else -1
    def unit(s, a): return (a - s.q(0x7104722238)) // 0x30 if a else '-'
