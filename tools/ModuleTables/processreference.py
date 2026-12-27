# Runs the process layer of the exe on random series of requests and writes what came out, for tools/MSysEngineSharp.Verify --processes.
# usage: processreference.py <image prefix> <romfs> <output .txt.gz> [cases] [seed]
# A case is a head line with the sizes, lines "> ..." that say what is done, and the lines that the exe answered.
import gzip, random, time
from procexe import *

def pick(r, n): return r.randrange(n) if n else -1
def request(r, inside):
    """One thing that can be asked of a process. Inside a method it is written with ':'."""
    k = r.choices(['delete', 'sleep', 'wake', 'pause', 'unpause', 'reset', 'push', 'release', 'dep', 'undep'], [3, 7, 9, 5, 6, 2, 2, 1, 4, 3])[0]; i = r.randrange(1000)
    v = {'delete': lambda: [r.choice([0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 8, 9])], 'sleep': lambda: [r.randrange(11)], 'wake': lambda: [r.choice([1 << r.randrange(11), 0x7ff, 0x7ff, r.randrange(0x800)]), 0], 'pause': lambda: [r.randrange(6)],
         'unpause': lambda: [r.choice([1 << r.randrange(6), 0x3f, 0x3f])], 'reset': lambda: [], 'push': lambda: [r.choice([26, 27, 28, 29, 30, 31, 25])], 'release': lambda: [], 'dep': lambda: [r.randrange(1000)], 'undep': lambda: [r.randrange(1000)]}[k]()
    return ':'.join(map(str, [k, i, *v]))

def jobs(r):
    out = {}
    for _ in range(r.choice([0, 1, 1, 2, 3, 5])): st, pr = r.choice([0, 0, 1, 2, 3]), r.randrange(8); out[st, pr] = '%d.%d.%d.%d.%d.%d' % (st, pr, r.choice([1, 1, 1, 1, 2, 3, 0]), r.randrange(3), r.choice([255, 255, 255, 0, 1, 2]), r.choice([1, 1, 1, 1, 0, 3, 5, 9, 2]))
    return ','.join(out.values()) or '-'

def case(e, out, r, length):
    small = r.random() < .3; low = r.choice([16, 16, 16, 4, 0])
    size = (r.choice([3, 6]) if small else 40, r.choice([6, 8, 20]), r.choice([2, 30]) if small else 60, r.choice([2, 20]) if small else 60, r.choice([1, 4]) if small else 8, r.choice([3, 5]) if small else 16, r.choice([1, 5, 8]) if small else 16)
    e.start(*size); out.append('case\t' + ' '.join(map(str, size))); no = 0; hurry = r.choice([.02, .1, .25]); stubborn = r.choice(['', '', '9', '69', '7788']); talk = r.choice([0, 0, .1, .4]); places = r.choice([0, 0, .3]); batches = r.random() < .25; whole = r.random() < .4; held = r.random() < .3
    def do(*a):
        a = [str(x) for x in a]; e.trace.clear(); out.append('> ' + ' '.join(a))
        try: e.step(a)
        finally: out.extend(e.trace)
    if batches:
        for _ in range(12): do('batch', r.randrange(4), r.randrange(8), r.choice([2, 2, 3, 5]))
    for t in range(length):
        n = len(e.procs); k = r.random()
        if t % 8 == 0: do('answers', ''.join(r.choice('01234' * 4 + '5678' + stubborn * 3) for _ in range(r.choice([3, 7, 13]))), ','.join(request(r, True) if r.random() < talk else '-' for _ in range(r.choice([3, 5, 11]))))
        if k < (.35 if n < 12 else .1):
            handle = '-'
            if r.random() < .5: handle = r.randrange(5); do('take', handle)
            how = r.choice(['direct', 'direct', '0', '1', '1', '2', '3']); do('new', no, how, r.choice([-1, 0, 0, 1, 2, 5]), int(r.random() < .05), int(r.random() < .3), int(r.random() < .04), pick(r, n) if r.random() < .3 else -1, pick(r, n) if r.random() < .2 else -1, handle, jobs(r), '%d.%d.%d' % (r.choice([1, 1, 2, 0]), r.randrange(2), r.choice([255, 255, 1])) if r.random() < .5 else '-', *((r.randrange(2), r.randrange(5)) if how == 'direct' and r.random() < places else ('-', 0))); no += 1
        elif k < .60: do('req', *request(r, False).split(':'))
        elif whole and (k < .78 or k >= .95):
            c = r.random(); used = [(i, st, pr) for i, p in enumerate(e.procs) if e.live(i) for st in range(4) for pr in range(8) if e.q(p + 0x30 + st * 0x40 + pr * 8)]
            if c < .1 and used: do('physics', *r.choice([u for u in used if u[1:] == (1, 0)] * 3 + used))
            elif c < .13: do('physics', -1, r.randrange(3), r.randrange(8))
            elif c < .17: do('skip', r.randrange(2))
            elif c < .22 and held: h = r.choice(['2d67e2da', '2d67e2da', '0c05d321']); do(r.choice(['hold', 'letGo']), h)
            try: do('frame', ''.join(r.choice('001') for _ in range(5)))
            except Hang: return True        # the queue of the frame is left as it was in the middle
        elif k < .78: do('lists')
        elif k < .84: do('threads')
        elif k < .85: do('update')
        elif k < .91:
            c = r.choice([0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8]); i = r.randrange(4); p = pick(r, n)
            if n:
                if c < 2: do('link', i, p, r.choice([0, 0, 1, 2, 4, 8, 16, 32, 64, 127]))
                elif c == 2: do('linkmask', i, r.choice([0, 1, 4, 24]))
                elif c == 3: do('unlink', i)
                elif c == 4: do('valid', i)
                elif c == 5: do('ref', i, p)
                elif c == 6: do('unref', i)
                elif c == 7: do('prio', p, r.randrange(4), r.randrange(8), r.randrange(8))
                else: do('safe', r.randrange(2))
        elif k < .94:
            i = r.randrange(5); do(*r.choice([('clear', i, 0), ('clear', i, 1), ('clearFailed', i), ('acquire', i, r.randrange(2)), ('take', i)]))
        elif k < .95: do(*r.choice([('limit', r.choice([-1, -1, 0, 1, 2])), ('batch', r.randrange(2), r.randrange(8), r.choice([1, 2, 3]))]))
        elif k < .955: do('letHandle', r.randrange(5), r.randrange(2))
        else:
            mode = r.choice([0, 0, 0, 1, 2]); do('graph', r.choice([15, 15, 1, 2, 5, 10, 14]), r.randrange(2), pick(r, n) if r.random() < .5 else -1, r.randrange(4), r.randrange(8), mode, r.randrange(8))
            try: do('run', ''.join(r.choice('001') for _ in range(5)))
            except Hang: return
        if n and r.random() < .15: do('before', pick(r, n), pick(r, n))
        if r.random() < .06: do('status', r.randrange(5))
        if r.random() < hurry: do('lists'); do('threads')

# The pauses are DebugPause, which stops the actor module, and ResetGimmick, which does not. No pause of the game stops "Custom_ActorCalc".

# What random requests hardly ever reach. Many links to one process, up to where their counters begin again; and processes that nobody wants but that cannot be deleted yet.
def aimed(e, out, r, kind):
    size = (400, 20, 60, 60, 8, 16, 16); e.start(*size); out.append('case\t' + ' '.join(map(str, size)))
    def do(*a):
        a = [str(x) for x in a]; e.trace.clear(); out.append('> ' + ' '.join(a))
        try: e.step(a)
        finally: out.extend(e.trace)
    def new(no, handle='-'): do('new', no, 'direct', 0, 0, 0, 0, -1, -1, handle, '-', '-', '-', 0)
    if kind == 0:
        new(0); do('lists'); mask = r.choice([1, 2, 4, 8, 16, 32, 64, 127]); reason = [0, 3, 4, 6, 8]
        for i in range(253): do('link', i, 0, mask)
        for i in range(253, 259):
            for x in r.sample(reason, 2): do('req', 'delete', 0, x)
            do('lists'); do('link', i, 0, r.choice([mask, 127]))
        for i in r.sample(range(259), 8): do('unlink', i); do('req', 'delete', 0, r.choice(reason)); do('lists')
        for i in range(259): do('unlink', i)
    else:
        for i in range(5): do('take', i); new(i, i); do('link', i, i, r.choice([32, 32, 32, 34, 0]))
        do('lists')
        for i in range(5): do('clear', i, r.choice([1, 1, 1, 0]))
        for _ in range(25):
            i = r.randrange(5); do(*r.choice([('unlink', i), ('take', i), ('take', i), ('clear', i, 1), ('clear', i, 0), ('link', i, i, 32), ('lists',), ('threads',), ('req', 'delete', i, 0)]))
    for _ in range(3): do('lists'); do('threads')

if __name__ == '__main__':
    P.load_image(sys.argv[1]); R = sys.argv[2]; T, F = table_files(R), romfs_files(R); ProcExe.asks = True; e = ProcExe(T, **F); e.run(); again = 0; cases = int(sys.argv[4]) if len(sys.argv) > 4 else 3000; r = random.Random(int(sys.argv[5]) if len(sys.argv) > 5 else 3); t = time.time(); out = []
    for i in range(cases):
        if i % 20 == 7: aimed(e, out, r, i // 20 % 2)
        elif case(e, out, r, r.choice([10, 40, 80, 150])): e = ProcExe(T, **F); e.run(); again += 1
        if i % 50 == 0: print(i, len(out), '%.0f s' % (time.time() - t), end='\r')
    with gzip.open(sys.argv[3], 'wt', encoding='utf8', newline='\n', compresslevel=9) as z: z.write('\n'.join(out) + '\n')
    print('%d cases, %d lines, %d fresh starts, %.0f s' % (cases, len(out), again, time.time() - t))
