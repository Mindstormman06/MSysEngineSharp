# Runs frames, job graphs and tables in the exe on many cases and writes what came out, for tools/MSysEngineSharp.Verify --frames.
# usage: framereference.py <image prefix> <romfs> <output .txt.gz>
# A case is a head line, lines "> ..." that say what is put in, and the lines that the exe answered.
import base64, gc, gzip, random, time
from frameexe import *

def bits(f): return '%08x' % struct.unpack('<I', struct.pack('<f', f))[0]
def names_of(e): m = e.object + 0x450; b = e.q(m + 8); return [e.i(b + 0x20 * i + 8) & 0xffffffff for i in range(e.i(m))]

class Case:
    """Does an action in the exe and writes it down."""
    def __init__(s, e, out): s.e, s.out = e, out
    def do(s, line):
        e = s.e; a = line.split(' '); k = a[0]; s.out.append('> ' + line); e.trace.clear(); n = lambda i: int(a[i])
        if k in ('pause', 'release'): e.log('r', e.pause(int(a[1], 16), k == 'pause'))
        elif k == 'rate': e.log('r', e.rate(n(1), n(2)))
        elif k == 'rateOff': e.log('r', e.rate(n(1), 0, False))
        elif k == 'hold': e.log('r', e.rate(n(1)))
        elif k == 'letGo': e.log('r', e.rate(n(1), None, False))
        elif k == 'process': e.go(PROCESS_PAUSE, e.object)
        elif k == 'controllers': e.go(CONTROLLER_PAUSE, e.object)
        elif k == 'fix': e.fix_interval(n(1))
        elif k == 'multiplier': e.u.mem_write(e.q(G_VFR) + 0x108, struct.pack('<I', int(a[1], 16)))
        elif k == 'option': e.option = n(1)
        elif k == 'update': e.go(VFR_UPDATE, e.q(G_VFR), n(1)); s.time()
        elif k == 'at': m = e.q(G_STEP); e.actions[a[1], n(2)] = {'pause': lambda: (REQUEST_PAUSE, int(a[4], 16)), 'release': lambda: (RELEASE_PAUSE, int(a[4], 16)), 'rate': lambda: (SET_FRAMES, m, n(4), 0, n(5)), 'hold': lambda: (SET_ON, m, n(4))}[a[3]]()
        elif k == 'frame': e.frame(n(1)); e.actions.clear()
        else: raise Exception(line)
        s.out += e.trace
    def time(s): e = s.e; v = e.q(G_VFR); e.log('time', e.words(v, 4)); e.log('rates', e.words(v + 0x88, 32)); e.log('cores', *(e.words(v + 0x10 + 0x28 * i, 2) for i in range(3)))

def pause_hash(r, known): return '%08x' % (r.choice(known) if r.random() < .95 else r.randrange(1 << 32))
def rate_line(r):
    i = r.choice([*range(17), *range(17), -1, 17, 40]); k = r.random()
    return 'rate %d %d' % (i, r.choice([0, 1, 2, 3, 5, 10, 60, 254, 255, 300])) if k < .5 else 'hold %d' % i if k < .7 else 'letGo %d' % i if k < .92 else 'rateOff %d' % i

def frames(out, tables, files, cases, length, seed):
    r = random.Random(seed)
    for i in range(cases):
        gc.collect(); other = i % 10 == 9; game = i % 10 != 4; t = dict(tables)
        if i % 2 or not game and i % 20 == 14:        # other tables than the game's
            t[STEP_TABLE] = byml({'CellList': cells_of(r, 'rate', TARGETS, ALL_TYPES, unset=.1)})[0]; t[PAUSE_TABLE] = byml({'CellList': cells_of(r, 'pause', r.sample(CAN_PAUSE, r.choice([len(CAN_PAUSE), 60, 12])), COLUMNS[:r.choice([1, 5, 22])], unset=.1)})[0]
            if other: t[OTHER_PAUSE_TABLE] = t.pop(PAUSE_TABLE)
        e = FrameExe(t, game=game, **files); e.run(); known = names_of(e) or [1]; c = Case(e, out); out.append('frames\t%d\t%s\t%s' % (2 if other else game, *('-' if t == tables else base64.b64encode(t[n]).decode() for n in (OTHER_PAUSE_TABLE if other else PAUSE_TABLE, STEP_TABLE)))); held = []; busy = r.choice([.1, .3, .6])
        if game and i: c.do('option 1')
        for _ in range(length):
            if r.random() < busy: h = pause_hash(r, known); held.append(h); c.do('pause ' + h)
            if held and r.random() < busy: c.do('release ' + (held.pop(r.randrange(len(held))) if r.random() < .9 else pause_hash(r, known)))
            if game and r.random() < .4: c.do(rate_line(r))
            if r.random() < .05: c.do('option %d' % r.randrange(2))
            if r.random() < .04: c.do('fix %d' % r.randrange(2))
            if r.random() < .03: c.do('multiplier ' + bits(r.choice([1, 1, .5, 2, .1, 25, 40])))
            if r.random() < .03: c.do(r.choice(['process', 'controllers']))
            for _ in range(r.choice([0, 0, 1, 2])):
                k = r.choice(['pause', 'release'] + ['rate', 'hold'] * game); w, slot = r.choice(['calc', 'calc', 'gsysCalc']), r.randrange(77 if game else 41)
                if (w, slot) != ('calc', ACTOR): c.do('at %s %d %s %s' % (w, slot, k, pause_hash(r, known) if k in ('pause', 'release') else str(r.randrange(17)) + (' %d' % r.randrange(20) if k == 'rate' else '')))
            c.do('frame %d' % r.choice([0, -5, 100000, 320000, 500000, 624000, 625000, 640000, 700000, 1000000, r.randrange(2000000)]))
        print('frames', i, end='\r')

def start_times(out, e):
    out.append('times'); v = e.q(G_VFR); e.u.mem_write(v + 0x88, struct.pack('<2I', 0x3f800000, 0x7fc00000) * 16); e.u.mem_write(v + 0x108, struct.pack('<f', 1)); m = e.q(e.q(G_STEP) + 0x10)
    for i in range(17): e.u.mem_write(m + 0x50 * i + 8, bytes(4))

def times(out, e, cases, length, seed):
    """Only the frame time, with the game's time rates."""
    r = random.Random(seed); c = Case(e, out)
    for _ in range(cases):
        start_times(out, e)
        for _ in range(length):
            for _ in range(r.choice([0, 0, 1, 2])): c.do(rate_line(r))
            if r.random() < .05: c.do('multiplier ' + bits(r.choice([1, 1, .5, 2, .1])))
            c.do('update %d' % r.choice([1, 2, 2, 2, 3, 4, 0, r.randrange(20)]))

def long_rates(out, e):
    """Rates that last as long as they can."""
    c = Case(e, out)
    for i, frames in ((0, 300), (4, 255), (11, 254)): start_times(out, e); c.do('rate %d %d' % (i, frames)); [c.do('update 2') for _ in range(258)]

def presents(out, e, cases, length, seed, fix=0):
    """Only the present interval, with other limits. fix: how often it is fixed or let go in between."""
    r = random.Random(seed)
    for _ in range(cases):
        lo = r.randrange(1, 4); hi = lo + r.randrange(4); margin = bits(r.choice([.05, .05, 0, .5, -.3])); up, down, cur = r.randrange(5), r.randrange(8), r.randrange(lo, hi + 1); out.append('present\t%d\t%d\t%s\t%d\t%d\t%d' % (lo, hi, margin, up, down, cur))
        e.u.mem_write(e.info, struct.pack('<IIIIIII', lo, hi, int(margin, 16), up, down, cur, cur) + bytes(9))
        t = [r.choice([r.randrange(-3, 1), r.randrange(250000, 350000), r.randrange(1, 320000 * hi + 320000), 320000 * r.randrange(1, 6) + r.randrange(-3, 4)]) for _ in range(length)]
        if fix: t = [r.choice(['on', 'off']) if r.random() < fix else x for x in t] + ['on', 'off']
        out.append('> ' + ' '.join(map(str, t))); a = []
        for x in t:
            if x in ('on', 'off'): e.fix_interval(x == 'on')
            else: e.w(e.framework + 0x118, x & 0xffffffffffffffff); e.go(PRESENTATION, e.info, e.framework)
            a.append('%d/%d/%d/%d' % tuple(e.i(e.info + 0x14 + 4 * k) for k in range(4)))
        out.append(' '.join(a))

def queues(out, tables, files, cases, seed, middle=False):
    """Random job graphs; a job may let the other workers go first. middle: many jobs that take others out of the middle of the queue."""
    r = random.Random(seed); e = None; hangs = 0
    for _ in range(cases):
        if e is None: gc.collect(); e = FrameExe(tables, **files); e.run()
        n = r.choice([0, 1, 2, 5, 10, 20, 40]); cores, pr, many = r.choice([0, .3, .8]), r.choice([1, 3, 300]), r.choice([0, .3]); p = r.choice([0, .2, .5, .9])
        jobs = [(r.randrange(pr), r.randrange(1, 6) if r.random() < many else 1, r.choice([0, 0, 1, 2]) if r.random() < many + .1 else 0, r.randrange(3) if r.random() < cores else 255) for _ in range(n)]
        if middle: n = r.randrange(12, 40); p = r.choice([.5, .9]); jobs = [(r.randrange(300), r.randrange(2, 8), 1, 255) if r.random() < .5 else (r.randrange(300), 1, 0, 255) for _ in range(n)]
        order = list(range(n)); r.shuffle(order); deps = [(order[a], order[b]) for a, b in (sorted(r.sample(range(n), 2)) for _ in range(r.choice([0, n // 2, n, 2 * n]) if n > 1 else 0))]
        y = ''.join('1' if r.random() < p else '0' for _ in range(37)); out.append('queue\t' + y); out += ['> job %d %d %d %d' % j for j in jobs] + ['> dep %d %d' % d for d in deps]; e.trace.clear(); ok = e.queue(jobs, deps, y); out += e.trace
        if not ok: e = None; hangs += 1
    return hangs

def cells_of(r, kind, rows, cols, hole=0, unset=0):
    cells = {}
    for x in rows:
        for y in cols:
            if r.random() < hole: continue
            c = {'$type': 'engine__system__PauseCell' if kind == 'pause' else 'engine__framework__SpStepRateCell', 'RowKey': x, 'ColumnKey': y}
            if r.random() >= unset: c['IsPause' if kind == 'pause' else 'SpStepRate'] = r.random() < .4 if kind == 'pause' else (0xd2, struct.unpack('<I', struct.pack('<f', r.choice([1, .5, .1, .05, 0, 2, r.random()])))[0])
            cells['%s___%s' % (x, y)] = c
    return cells

CUSTOM = ['Custom_' + n for n in ('PhysicsUpdateWorld', 'GSys', 'GSysAndController', 'GSysPauseMenu', 'Controller_Player', 'Controller_X', 'ActorCalc')]
COLUMNS = ('AutoBuilderPause ClickPause DebugPause EventBancChangePause EventDisableController EventDisableController_Camera EventPlayMovie EventSetupOrRestore GameOverPause GamePause GamePauseWithoutEvent '
           'LoadingPause PostGamePause PreGamePause ResetGimmick ResetGimmickFromScript ReverseRecorderPause SceneBeginning SceneTransition SystemPauseWhileLoading UpdateBancResource UpdateResourcePause').split()
ALL_TYPES = ('HitStop Guard Bow PreAvoid Avoid AvoidAttack Scope EventSlow1 EventSlow2 EventSlow3 EventSlow4 ReverseRecorder GanondorfAvoid DragonDarkness RaumiGuard ThinFilmBoardHit Shattered').split()
TARGETS, TYPES = ['Default', 'Player', 'Camera', 'DeathTimer', 'PouchActor', 'Cloth'], ['HitStop', 'Guard', 'Bow', 'PreAvoid', 'Avoid', 'AvoidAttack', 'Scope', 'EventSlow1', 'ReverseRecorder', 'GanondorfAvoid', 'Shattered']
def made_up_tables(out, e, cases, seed):
    r = random.Random(seed)
    table = lambda kind, rows, cols: cells_of(r, kind, rows, cols, r.choice([0, 0, 0, 0, .02, .4]), r.choice([0, .2]))
    for _ in range(cases):
        kind = r.choice(['pause', 'rate']); big = r.choice([3, 8, 20, 150 if kind == 'pause' else 20])
        if kind == 'pause': rows = ['Row%d' % i for i in r.sample(range(999), r.randrange(big + 1))]; cols = ['Col%d' % i for i in r.sample(range(999), r.randrange(8))]
        else: rows = r.sample(TARGETS, r.randrange(7)) + ['Row%d' % i for i in range(r.choice([0, 0, 2, 14]))]; cols = r.sample(TYPES, r.randrange(1, 11)) + ['Col%d' % i for i in range(r.choice([0, 0, 0, 3]))]
        doc = lambda cells: byml({'CellList': cells} if cells is not None else {'TableType': 'x'})[0]
        own = table(kind, rows, cols) if r.random() < .9 else None; parent = None
        if r.random() < .3:
            parent = doc(table(kind, r.sample(rows, len(rows) // 2 + (len(rows) > 1)) if rows else [], cols) if r.random() < .8 else None)
            d = {'$parent': 'Work/System/CombinationDataTable/P.pp__CombinationDataTableData.gyml'}
            if own is not None: d['CellList'] = own
            data = byml(d)[0]
        else: data = doc(own)
        out.append('table\t%s\t%s\t%s' % (kind, base64.b64encode(data).decode(), base64.b64encode(parent).decode() if parent else '-')); e.trace.clear()
        # a table without one of its cells makes the game crash: it reads from address 0
        try: (e.pause_table if kind == 'pause' else e.step_table)(data, parent); out += e.trace
        except Exception as x:
            if not re.search(r'access 4[238] ', str(x)): raise
            out.append('crash')

if __name__ == '__main__':
    prefix, romfs, path = sys.argv[1:4]; quick = len(sys.argv) > 4; P.load_image(prefix); f = romfs_files(romfs); t = table_files(romfs); t0 = time.time(); out = []; k = 10 if quick else 1
    def note(n): print('%s: %d lines, %.0f s' % (n, len(out), time.time() - t0))
    e = FrameExe(t, **f); e.run(); assert not e.missing, e.missing
    CAN_PAUSE = CUSTOM + sorted({e.cstr(e.q(m + 8)) for m, t in e.modules}); option = e.b({s: a for a, s in e.args.items()}[ACTOR] + 0x288); out += ['option\t%d' % option]
    made_up_tables(out, e, 600 // k, 1); note('tables'); e = FrameExe(t, **f); e.run(); times(out, e, 200 // k, 60, 2); note('times'); presents(out, e, 1000 // k, 60, 3); presents(out, e, 300 // k, 60, 6, .1); long_rates(out, e); note('intervals')
    print('without an end:', queues(out, t, f, 4000 // k, 4) + queues(out, t, f, 1000 // k, 7, True)); note('graphs'); frames(out, t, f, 80 // k, 40, 5); note('frames')
    with gzip.GzipFile(path, 'wb', mtime=0) as z: z.write(('\n'.join(out) + '\n').encode('utf8'))
    print(os.path.getsize(path), 'bytes')
