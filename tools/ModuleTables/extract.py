# Writes the data tables of MSysEngineSharp out of the exe: usage: extract.py <image prefix> <romfs> <engine data folder> <game data folder>
import time
from bootexe import *

def modules(e, lo, hi, order):
    out = ['# TotK 1.2.1. slot, place in the order in which they are made, name (getClassName), its method table in the exe, methods that do something']
    for i in range(lo, hi):
        m, t = e.modules[i]; own = [n for o, n in METHODS.items() if e.q(t + o) != IMODULE.get(o) and P.img[e.q(t + o) - BASE:][:4] != RETURN]
        out.append('\t'.join(map(str, (i, order.index(i), e.cstr(e.q(m + 8)), '%x' % t, ','.join(own)))))
    return out

def jobs(calls, stage):
    out = []
    for g, k, *v in calls:
        if g == 'gsysCalc':
            if k == 'user': out.append(('calcSetup', 'user', *v))
            elif k == 'toUser': out.append(('calcSetup', 'stage', *stage[v[0]], v[1]))
            else: raise Exception((g, k, v))
        elif k == 'job': out.append((g, 'job', v[0], v[1], 'any' if v[2] == 0xff else v[2]))
        elif k == 'group': assert v[2] == 0xffff; out.append((g, 'group', v[0], v[1]))
        else: assert k == 'user', k; out.append((g, 'user', *v))
    return out

def settings(prefix, files):
    """The settings objects. Memory is filled with two values in turn, to tell what the exe leaves unset."""
    runs = []
    for fill in (0xcd, 0xa5):
        e = BootExe(fill=fill, **files); sizes = {}; al = e.alloc_aligned
        def alloc(n, a, e=e, sizes=sizes, al=al): r = al(n, a); sizes[r] = n; return r
        e.alloc_aligned = alloc; e.run(); runs.append((e, sizes, sorted((s, a) for a, s in e.args.items())))
    (e, sizes, la), (f, _, lb) = runs; out = ['# TotK 1.2.1, game::module::ModuleMgr::getModuleCreateArg 0x71012b79c4. slot, offset in the settings, kind, value. What the exe leaves unset is not listed.']
    code_end = 0x7103600000; inimg = lambda v: BASE <= v < BASE + len(P.img)
    def text(v):
        try: return e.u_bytes(v).decode('utf8') if inimg(v) or HEAP <= v < HEAP + HEAP_SIZE else None
        except (UnicodeDecodeError, UcError): return None
    good = lambda t: t is not None and all(c.isprintable() for c in t)
    for (slot, a), (_, b) in zip(la, lb):
        n = sizes[a]; p, q = (bytes(x.u.mem_read(y, n)) for x, y in ((e, a), (f, b))); unset = [x == 0xcd and y == 0xa5 for x, y in zip(p, q)]
        row = lambda o, k, *v: out.append('\t'.join(map(str, (slot, '%#x' % o, k, *v)))); o = 0; skip = []; last = None
        out.append('%d\tsize\t%#x' % (slot, n))
        while o < n:
            r = next((r for r in skip if r[0] <= o < r[1]), None)
            if r: o = min(n, (r[1] + 3) & ~3) if r[1] % 4 else r[1]; continue
            v = struct.unpack_from('<Q', p, o)[0] if o % 8 == 0 and o + 8 <= n else 0; count = struct.unpack_from('<I', p, o - 8)[0] if o >= 8 else 0
            if not any(unset[o:o + 8]) and (inimg(v) or HEAP <= v < HEAP + HEAP_SIZE):
                if a <= v < a + n: cap = struct.unpack_from('<I', p, o + 8)[0]; row(o, 'text', text(v)); skip.append((v - a, v - a + cap))
                elif v < code_end and inimg(v): row(o, 'function', '%x' % v)
                elif v in sizes: row(o, 'numbers', *struct.unpack('<%dI' % (sizes[v] // 4), e.u.mem_read(v, sizes[v])))
                elif not inimg(v): row(o, 'text', text(v)) if good(text(v)) and text(v) else row(o, 'object')
                elif inimg(e.q(v)) and e.q(v) < code_end: row(o, 'class', '%x' % v)
                elif inimg(e.q(v)) and good(text(e.q(v))): row(o, 'texts', *[text(e.q(v + 8 * i)) for i in range(count)])
                elif good(text(v)): row(o, 'text', text(v))
                else: row(o, 'numbers', *struct.unpack('<%dI' % count, e.u.mem_read(v, 4 * count)))
                o += 8; continue
            if not any(unset[o:o + 4]): row(o, 'u32', struct.unpack_from('<I', p, o)[0]); o += 4
            else:
                for i in range(o, o + 4):
                    if not unset[i]: row(i, 'u8', p[i])
                o += 4
    return out

if __name__ == '__main__':
    prefix, romfs, engine, game = sys.argv[1:5]; P.load_image(prefix); files = romfs_files(romfs); t0 = time.time(); got = {}
    for g in (True, False):
        e = BootExe(game=g, **files); e.watch_jobs(); e.watch_creation(); e.run(); got[g] = e, jobs(e.manager_calls(), e.stage_ids())
        print('game' if g else 'engine', len(e.modules), 'modules', '%.0f s' % (time.time() - t0))
    e, all_jobs = got[True]; b, base = got[False]; order = e.creation_order(); assert order[:len(b.modules)] == b.creation_order() and sorted(order) == list(range(len(e.modules)))
    shared, own, changed = [], [], {}
    for part in ('system', 'background', 'calcSetup'):
        x, y = ([r for r in l if r[0] == part] for l in (all_jobs, base)); assert [r[:3] if r[1] == 'job' else r for r in x[:len(y)]] == [r[:3] if r[1] == 'job' else r for r in y]
        for r, s in zip(x, y):
            if r != s: assert s[3:] == (0x80, 'any'); changed[r[2]] = r[3:]
        shared += y; own += x[len(y):]
    n = len(b.modules); lines = lambda l: ['\t'.join(map(str, r)) for r in l]
    head = '# TotK 1.2.1, the calls that register jobs, in order. graph, then: job slot priority core | user parent-slot dependent-slot | group id name (a set-up job, then one job per core) | stage number begin/end slot'
    def write(folder, name, l):
        with open(os.path.join(folder, name), 'w', encoding='utf8', newline='\n') as f: f.write('\n'.join(l) + '\n')
    limits = lambda e: ['limits\t%d\t%d' % (e.i(e.q(e.object + 0x4c8) + 0xc) - 0x23, e.i(e.q(e.object + 0x4c8) + 0x34) - 0x69), 'calcPriority\t%d' % e.calc_priority, 'defer\t%d' % (e.defer & 0xff), 'consume\t%d' % e.consume]
    write(engine, 'Modules-1.2.1.txt', modules(e, 0, n, order)); write(game, 'GameModules-1.2.1.txt', modules(e, n, len(e.modules), order))
    write(engine, 'Jobs-1.2.1.txt', [head] + limits(b) + lines(shared)); write(game, 'GameJobs-1.2.1.txt', [head, '# "change": what the manager of the game changes in a job of the engine (formatJobArg)'] + limits(e) + ['change\t%d\t%d\t%s' % (k, *v) for k, v in sorted(changed.items())] + lines(own))
    write(game, 'ModuleSettings-1.2.1.txt', settings(prefix, files)); print('%.0f s' % (time.time() - t0))
