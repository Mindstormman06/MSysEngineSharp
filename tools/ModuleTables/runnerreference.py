# Runs AI files of the game in the exe's own AI runner and writes what came out, for tools/MSysEngineSharp.Verify --runner.
# usage: runnerreference.py <image prefix> <folder that Verify --aifiles wrote> <output .txt.gz> [cases] [seed] [calls of each expression function] [made-up files]
# A case is a head line with the seed of the stand-ins and the files, lines "> ..." that say what is done, and the lines of runnerexe.py.
import gzip, random, time
import runnerexe as R
from runnerexe import *
import base64, madeai


def functions(e, r, times):
    """Calls every function of expressions that needs nothing but its memory, with numbers by chance and with odd ones: a line with the name, the seed of the random numbers, the memory before and after."""
    out = []; m = e.expressions; n = e.i(m); a = e.q(m + 8); floats = [0.0, -0.0, 1.0, -1.0, .5, 2.0, 1e-20, -1e-20, 1e20, 3e38, 1e-40, float('inf'), float('-inf'), 100.0, 360.0]
    for k in range(n):
        x = e.q(a + 8 * k); name = e.cstr(e.q(x)); f, o = e.q(x + 8), e.q(x + 16)
        if name.startswith(('GetBB', 'Actor', 'StepRate', 'IsEnter')): continue
        ints = name.split('(')[-1].split(',')[-1].strip(' )') == 'Int'
        for t in range(times):
            e.clear(); w = [struct.pack('<i', r.choice([0, 1, -1, 5, 100, 2**31 - 1, -2**31, r.randrange(-1000, 1000)])) if ints else struct.pack('<f', r.choice(floats) if r.random() < .25 else r.uniform(-1, 1) * 10 ** r.randrange(-3, 5)) for _ in range(10)]
            if t % 5 == 0 and not ints: w[3:6] = w[0:3]
            seed = r.randrange(1 << 32); v = seed; s = []
            for j in range(1, 5): v = ((v ^ v >> 30) * 0x6c078965 + j) & 0xffffffff; s.append(v)
            e.u.mem_write(e.random, struct.pack('<4I', *s)); at = e.keep(b''.join(w)); c = e.keep(bytes(0x40))
            e.call(f, at, c) if f else e.call(e.q(e.q(o) + 0x10), o, at, c)
            out.append('function\t%s\t%d\t%s\t%s' % (name, seed, b''.join(w).hex(), bytes(e.u.mem_read(at, 40)).hex()))
    return out

# settings of the nodes without a name and how far they go: the files of the game use few of the combinations, so some cases change them (the same bytes on both sides)
SETTINGS = {'CalculateTiming': 2, 'IsNoSelectWhenChildBusy': 2, 'IsNoSelectIfSameInstance': 2, 'PlugJudgeType': 4, 'JudgeTiming': 3, 'PlayPolicy': 2, 'ResultPolicy': 2, 'BusyPolicy': 3, 'IsUpdateNextInFrame': 2,
    'IsLoop': 2, 'NumLoop': 4, 'ChildStateSyncPolicy': 2, 'IsAcceptNoConnect': 2}

def changes(d, r):
    """(offset, new word) for a file."""
    f = File(d); out = []
    for k in range(f.count):
        n = f.nodes + 0x3c * k
        if not struct.unpack_from('<H', d, n)[0]: continue
        for t, name, q in f.params(f.i(n + 0x14), f.props, PSIZE, (0, 1), 8, 0):
            top = SETTINGS.get(f.str(name))
            if top and f.i(q + 4) & 0xfe7fffff == 0 and r.random() < .4: out.append((q + 8, r.randrange(top)))
    # an attachment that runs for each of its nodes
    for a in range(f.i(0x40) - f.i(0x3c) >> 4 if f.i(0x18) else 0):
        if r.random() < .3: out.append((f.i(f.i(0x3c) + 0x10 * a + 4), r.randrange(2)))
    return out

def patched(d, l):
    d = bytearray(d)
    for at, v in l: struct.pack_into('<I', d, at, v)
    return bytes(d)

def main():
    prefix, folder, output = sys.argv[1:4]; count = int(sys.argv[4]) if len(sys.argv) > 4 else 0; r = random.Random(int(sys.argv[5]) if len(sys.argv) > 5 else 1)
    where = dict(l.rstrip('\n').split('\t') for l in open(os.path.join(folder, 'index.txt'), encoding='utf8')); read = lambda p: open(os.path.join(folder, p.replace('/', '_')), 'rb').read()
    # all root files once, then files of any kind that have a command, by chance
    all_files = sorted(where); names = [p for p in all_files if '.root.' in p]; r.shuffle(names); others = [p for p in all_files if '.root.' not in p]; r.shuffle(others); names += others[:len(others) // 4]
    # and three times more those with a kind of node that few files have
    kinds = lambda d: {struct.unpack_from('<H', d, 0x74 + 0x18 * struct.unpack_from('<i', d, 0xc)[0] + 0x3c * k)[0] for k in range(struct.unpack_from('<i', d, 0x10)[0])}
    rare = [p for p in all_files if kinds(read(p)) & {5, 6, 10, 20, 400}] * 3; r.shuffle(rare); names += rare
    # two entries of a blackboard with one name and an attachment that wants the second; an expression with an input that a root file cannot have
    names += ['AI/GeneralCounterWithTurnOnMovingPlatform.actionseq.root.ainb', 'AI/_LocalModule_c0c88ab744a8.module.ainb'] * 8
    if count: names = names[:count]
    names += [None] * (int(sys.argv[7]) if len(sys.argv) > 7 else 3000)
    P.load_image(prefix); e = RunnerExe(); out = functions(e, r, int(sys.argv[6]) if len(sys.argv) > 6 else 200); bad = {}; t0 = time.time(); done = 0
    for path in names:
        own = madeai.made(r) if path is None else None; path = path or 'Made.root.ainb'; found = [path]
        def find(n, c):
            p = (c or path.split('/')[0]) + '/' + n; found.append(p); return read(p) if p in where else None
        root = own or read(path); f = File(root); start = len(out)
        files = e.order(root, find)
        if files is None: bad[path] = 'a module is missing'; continue
        seed = r.randrange(1 << 32); change = r.randrange(2)
        edits = [changes(d, r) if r.random() < .8 else [] for d in files] if r.random() < .5 else [[] for _ in files]; files = [patched(d, l) for d, l in zip(files, edits)]
        out.append('case\t%d\t%s' % (seed, '\t'.join('%s|%s%s' % (p, '=' + base64.b64encode(own).decode() if own else where[p], ''.join('|%x=%x' % x for x in l)) for p, l in zip(found, edits))))
        def do(what, action): out.append('> ' + what); e.log = []; action(); out.extend(e.log)
        try:
            e.open(files, seed, change); boards = [(k, x) for k, (x, _) in enumerate(e.files) if x.h[8]]; length = r.choice([6, 9, 14]); every = r.choice([0, 0, 3, 5]); script = Script(seed ^ 0x5a5a5a5a)
            for t in range(length):
                if t == 0 or every and t % every == 0:
                    name = r.choice(f.commands) if f.commands and r.random() < .95 else r.choice(['', 'NoSuchCommand']); now = int(r.random() < .3); do('command %d %s' % (now, name), lambda: e.set_command(name, now))
                if boards and r.random() < .5:
                    k, x = r.choice(boards); b = x.h[8]; entries = [(kind, x.str(x.i(b + 0x30 + 8 * j) & 0x3fffff)) for kind, at in enumerate((3, 0, 2, 1, 4)) for j in range(struct.unpack_from('<H', x.d, b + 8 * kind + 2)[0], struct.unpack_from('<H', x.d, b + 8 * kind + 2)[0] + struct.unpack_from('<H', x.d, b + 8 * kind)[0])]
                    if entries:
                        kind, name = r.choice(entries); kind = (3, 0, 2, 1, 4)[kind]; v = script.value(kind, e.strings, e.limits); v = v if v != '' else 'text'; do('set %d %d %s %s' % (k, kind, name, text(bits(v) if kind == 2 else [bits(z) for z in v] if kind == 4 else v, kind)), lambda: e.set_board(k, kind, name, v))
                if r.random() < .15 and any(e.shared.values()):
                    kind, name, file = r.choice([k for k, x in e.shared.items() if x]); v = script.value(kind, e.strings, e.limits) if kind != 5 else 0
                    if kind != 5: do('shared\t%d\t%s\t%s\t%s' % (kind, name, file, text(bits(v) if kind == 2 else [bits(z) for z in v] if kind == 4 else v, kind)), lambda: e.write(kind, e.shared[(kind, name, file)], v))
                if boards and r.random() < .3:
                    k, x = r.choice(boards); b = x.h[8]; j = r.randrange(5); T, B = ('String', 'Int', 'Float', 'Bool', 'Vector3F')[j], (3, 0, 2, 1, 4)[j]; c, a = struct.unpack_from('<2H', x.d, b + 8 * j)
                    if c and r.random() < .5: do('ask\t%d\tGetBBCode%s( %s, Int )\t#%d' % (k, T, T, (i := r.choice([*range(c), c, 999]))), lambda: e.ask(k, 'GetBBCode%s( %s, Int )' % (T, T), i))
                    else: name = x.str(x.i(b + 0x30 + 8 * (a + r.randrange(c))) & 0x3fffff) if c and r.random() < .8 else 'NoSuchEntry'; do('ask\t%d\tGetBB( %s, String )\t%s' % (k, T, name), lambda: e.ask(k, 'GetBB( %s, String )' % T, name))
                frames = r.choice([1, 1, 1, .5, 2, 1.25]); do('calc %08x' % bits(frames), lambda: (e.calc(frames, struct.unpack('<f', struct.pack('<f', frames / 30))[0]), e.state()))
                if r.random() < .1: do('leave', lambda: (e.leave(), e.state()))
            do('values', e.values); do('leave', lambda: (e.leave(), e.state())); done += 1
        except Exception as x: bad[path] = str(x)[:200]; del out[start:]
    with gzip.open(output, 'wt', encoding='utf8', newline='\n') as g: g.write('\n'.join(out) + '\n')
    print('%d cases, %d lines, %.0f s; %d left out: %s; not known: %s' % (done, len(out), time.time() - t0, len(bad), list(bad.items())[:8], e.unknown))

main()
