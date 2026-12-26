# Runs the exe's startup and job graphs on many cases and writes what came out, for tools/MSysEngineSharp.Verify.
# usage: reference.py <image prefix> <romfs> <output .txt.gz>
import gc, gzip, random, time
from bootexe import *

G_REGION = 0x7104638cb8     # pointer to sead::RegionLanguageMgr::sInstance
GRAPH_NEW, GRAPH_CLEAR = 0x71007f55d4, 0x710232d588
STAGE_FLAGS = 35            # how many jobs of the calculation graph are stages of gsys; the drawing graph has 5
OPS = {'user': ADD_USER_DEPENDENCY, 'dep': ADD_DEPENDENCY, 'fromUser': BY_PARENT_USER, 'toUser': BY_DEPENDENT_USER}

def used(seed, sizes={}, names={}):
    """Made-up use of a module's heap. Below 0: near the size in the file, to meet the limits. The checker has the same formula."""
    if seed == 0: return lambda slot, phase: 0
    def f(slot, phase):
        phase = next(o for o, n in PHASES.items() if n == phase)
        if seed < 0: n = sizes.get(names[slot], 0); return 5 if n < 0x109 else (n, n - 0x108, n - 0x109, 0, n - 1, 5)[(slot * 31 + phase // 8 - seed) % 6]
        v = (slot * 7919 + phase * 104729 + seed * 15485863) % 1000003; return 0 if v % 3 == 0 else v % 4096 if v % 3 == 1 else v
    return f

def write_graph(out, e, name, g, stages=0):
    jobs, dep, ud, cap = g; out.append('graph %s %d %d %d' % (name, *cap))
    for i, j in enumerate(jobs):
        flags = '%x' % e.i(e.q(e.q(e.q(e.q(e.object + GRAPHS[name]) + 0x10) + 8 * i) + 8) + 0x10) if i < stages else '-'
        out.append('job\t' + '\t'.join(map(str, ('-' if x is None else x for x in j))) + '\t' + flags)
    out += ['dep %d %d' % d for d in dep] + ['user %d %d %d' % d for d in ud]

def full(out, name, files, game=True, **o):
    gc.collect(); e = BootExe(game=game, **files, **o); e.run(); m = files.get('mask')     # (an emulator is only freed by gc)
    out.append('full\t%s\t%d\t%d\t%d\t%d\t%d\t%s' % (name, game, files.get('heap_db') is not None, files.get('addresses') is not None, e.loader, e.flags, '-' if m is None else m.hex() or 'empty'))
    out += ['t ' + t for t in e.trace]
    for n, a in GRAPHS.items(): write_graph(out, e, n, e.graph(a), {'gsysCalc': STAGE_FLAGS, 'gsysDraw': 5}.get(n, 0))
    out += ['hash %d %d %s' % (i, e.i(m + 0x18) & 0xffffffff, e.cstr(e.q(m + 8))) for i, (m, t) in enumerate(e.modules)]
    if game: a = {s: x for x, s in e.args.items()}; out += ['value\t2\t%s' % e.cstr(e.q(a[2] + 0x108)), 'value\t14\t%s' % e.cstr(e.q(a[14] + 0x18)), 'value\t22\t%d' % e.b(a[22] + 0x5c)]
    c = e.q(e.object + 0x4e8); out.append('calc %08x %08x' % (e.i(c) & 0xffffffff, e.i(c + 4) & 0xffffffff))

def sizes(trace):
    out = {}
    for t in trace:
        if t.startswith('heap '): _, n, k = t.split(' '); out.setdefault(n, int(k))
    return out

def order(out, files, n, seed):
    """initializeModules with made-up answers of the manager, module counts and heap use."""
    r = random.Random(seed); e = None
    for i in range(n):
        game = r.random() < .6
        if i % 40 == 0: pair = {}; e = x = None; gc.collect()
        if game not in pair: pair[game] = {}
        db = r.random() < .8
        if db not in pair[game]: x = pair[game][db] = BootExe(game=game, **{**files, 'heap_db': files['heap_db'] if db else None}); x.run(); x.sizes = sizes(x.trace) if db else {}
        e = pair[game][db]; top = e.created
        e.defer = r.choice([255, 255, 0, 1, 2, 3, 4, 5, 9, 9, top - 1, top, r.randrange(top)]); e.consume = r.choice([0, 0, 0, 1, 1, 2]); e.flags = r.choice([0x10, 0x10, 0, 8, 0x18])
        e.count = r.choice([None, None, 0, 1, 2, 3, 4, 5, 9, 10, r.randrange(top)]); e.loader = r.random() < .5; s = r.choice([0, r.randrange(1, 1 << 20), -r.randrange(1, 7), -r.randrange(1, 7)]); e.used = used(s, e.sizes, [e.cstr(e.q(m + 8)) for m, t in e.modules])
        t = e.initialize_modules()
        out.append('order\t%d\t%d\t%d\t%d\t%d\t%d\t%d\t%d' % (game, db, e.loader, e.flags, e.defer, e.consume, top if e.count is None else e.count, s)); out += ['t ' + x for x in t]

def graphs(out, n, seed):
    """Random calls to a graph with little room."""
    r = random.Random(seed); e = BootExe(); name = e.put(b'x\0'); job = e.zero(0x20); e.w(job + 8, name); e.object = e.zero(0x600)
    for i in range(n):
        g = e.zero(0x270); cap = e.zero(16); jobs, links = r.choice([1, 3, 8, 20, 40]), r.choice([1, 4, 10, 30, 60]); e.u.mem_write(cap, struct.pack('<HH', jobs, links)); e.call(GRAPH_NEW, g, e.heap, cap)
        out.append('ops %d %d' % (jobs, links)); users = r.choice([4, 12, 256])
        for _ in range(r.randrange(1, 90)):
            k = r.choices(['job', *OPS, 'clear'], [10, 8, 3, 2, 2, .15])[0]
            if k == 'job':
                a = e.zero(0x20); has = r.random() < .7; u = r.randrange(users) if has else 0; v = (r.randrange(65536), r.randrange(65536), r.randrange(256), r.choice([255, 255, 0, 1, 2]), r.randrange(8), r.randrange(-5, 1 << 20))
                pr, count, kind, core, held, tag = v; e.u.mem_write(a, struct.pack('<BB6xQIHHiBB', u, has, job, kind, pr, count, tag, held, core))
                got = e.call(REGISTER_JOB, g, a) & 0xffff; out.append('o job %s %d %d %d %d %d %d %d' % (u if has else '-', *v, got))
            elif k == 'clear': e.call(GRAPH_CLEAR, g); out.append('o clear')
            else: a, b = r.randrange(users), r.randrange(users); e.call(OPS[k], g, a, b); out.append('o %s %d %d' % (k, a, b))
        e.w(e.object + 0x4c8, g); write_graph(out, e, 'system', e.graph(0x4c8))

if __name__ == '__main__':
    prefix, romfs, path = sys.argv[1:4]; P.load_image(prefix); f = romfs_files(romfs); t0 = time.time(); out = []; m = f['mask']; first = m.index(b'\r')
    full(out, 'the game', f, loader=True); full(out, 'the engine alone', f, game=False)
    for game in (True, False):
        full(out, 'no heap sizes', {**f, 'heap_db': None}, game); full(out, 'no bootup pack', f, game, flags=0); full(out, 'no actorPrepare', f, game, flags=0x18)
    full(out, 'one loading thread', f)
    full(out, 'no address table', {**f, 'addresses': None}); full(out, 'no region file', {**f, 'mask': None}, loader=True)
    for x in (b'', b'TWzh', b'TWzh USen', b'USen TWzh', b'JPja TWzh', b'USen XXxx'): full(out, 'languages', {**f, 'mask': x + m[first:]})
    for x in (b'JPja\r\n', b'JPja\r\nNormal\r\n', b'JPja\r\nNormal\r\n100\r\nx', b'JPja\r\nNormal\r\nabc', b'#a\nJPja\nNormal\n#110\n120\nx\n', b'TWzh\nNormal\n'): full(out, 'lines', {**f, 'mask': x})
    print('full runs %.0f s' % (time.time() - t0)); order(out, f, 1000, 1); print('orders %.0f s' % (time.time() - t0)); graphs(out, 3000, 2); print('graphs %.0f s' % (time.time() - t0))
    with gzip.GzipFile(path, 'wb', mtime=0) as z: z.write(('\n'.join(out) + '\n').encode('utf8'))
    print(len(out), 'lines', os.path.getsize(path), 'bytes')
