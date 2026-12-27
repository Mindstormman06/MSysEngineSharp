# Runs actors of the exe on random series of steps and writes what came out, for tools/MSysEngineSharp.Verify --actors.
# usage: actorreference.py <image prefix> <romfs> <output .txt.gz> [cases] [seed]
import gzip, random, time
from actorexe import *

def floats(*v): return struct.pack('<%df' % len(v), *v).hex()
def turn(r):
    """A rotation: often a simple one."""
    k = r.random()
    if k < .2: return (1, 0, 0, 0, 1, 0, 0, 0, 1)
    if k < .35: return r.choice([(-1, 0, 0, 0, 1, 0, 0, 0, -1), (-1, 0, 0, 0, -1, 0, 0, 0, 1), (1, 0, 0, 0, -1, 0, 0, 0, -1), (0, 0, 1, 0, 1, 0, -1, 0, 0)])
    q = [r.gauss(0, 1) for _ in range(4)] if k < .8 else [1, r.gauss(0, .02), r.gauss(0, .02), 0]; n = sum(x * x for x in q) ** .5; w, x, y, z = (a / n for a in q)
    return (1 - 2 * (y * y + z * z), 2 * (x * y - w * z), 2 * (x * z + w * y), 2 * (x * y + w * z), 1 - 2 * (x * x + z * z), 2 * (y * z - w * x), 2 * (x * z - w * y), 2 * (y * z + w * x), 1 - 2 * (x * x + y * y))
def spot(r, near=None): return tuple((near[i] if near else 0) + r.choice([0, 0, r.uniform(-.1, .1), r.uniform(-4, 4), r.uniform(-300, 300)]) for i in range(3))
def request(r, inside):
    k = r.choices(['delete', 'sleep', 'wake', 'pause', 'unpause', 'reset', 'push', 'mask', 'unmask', 'dep', 'undep'], [2, 5, 9, 4, 7, 2, 1, 9, 9, 6, 2])[0]; i = r.randrange(1000)
    name = lambda: r.choice([0x11111111, 0x22222222, 0xa0b0c0d0, 0x33333333, 0x44444444, 0x55555555, 0x66666666, 0x77777777, 0x88888888, 0x99999999])
    v = {'mask': lambda: [name(), sum(1 << b for b in (2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 16, 17, 18, 20) if r.random() < r.choice([0, .1, .4]))], 'unmask': lambda: [name()], 'dep': lambda: [r.randrange(1000)], 'undep': lambda: [r.randrange(1000)], 'delete': lambda: [r.choice([0, 0, 1, 2, 3, 3, 3, 4, 5, 6, 8])], 'sleep': lambda: [r.randrange(11)], 'wake': lambda: [r.choice([1 << r.randrange(11), 0x7ff, 0x7ff]), 0], 'pause': lambda: [r.randrange(6)], 'unpause': lambda: [0x3f], 'reset': lambda: [], 'push': lambda: [r.choice([27, 28, 29, 30, 31])]}[k]()
    return ':'.join(map(str, [k, i, *v]))
ALL = (0, 1, 2, 8, 10, 13, 14, 16, 17, 18, 19, 22, 23)
def case(e, out, r, length):
    size = (40, 20, 60, 60, 8, 16, 16); e.start(*size); e.shown_a = {}; e.moved = (0,) * 12; out.append('case\t' + ' '.join(map(str, size))); calm = r.choice(['01234', '0123456', '012345678', '0', '34567']); talk = r.choice([0, 0, 0, .1, .4]); no = 0; places = []; bonds = []; loose = []; quiet = r.random() < .3
    def do(*a):
        a = [str(x) for x in a]; e.trace.clear(); out.append('> ' + ' '.join(a))
        try: e.step(a)
        finally: out.extend(e.trace)
    for _ in range(r.choice([0, 1, 3])): do('raterow', r.randrange(6), floats(r.choice([.5, .25, 2, .1, 0, 1.5])))
    for t in range(length):
        if t % 8 == 0: do('answers', ''.join(r.choice(calm) for _ in range(r.choice([3, 7, 13, 29]))), ','.join(request(r, True) if r.random() < talk else '-' for _ in range(r.choice([3, 5, 11]))))
        for a, b in bonds:
            if r.random() < .8: do('pair', a, b)
        n = len(e.procs)
        if t % 3 == 0:
            for j in range(n):
                if e.live(j) and r.random() < .4: do('asks', j, r.randrange(2))
        for j in range(n):
            if e.live(j) and r.random() < .06:
                if r.random() < .15: do(*r.choice([('force', j, floats(*spot(r, places[j]), *turn(r)), r.randrange(2)), ('teleport', j, floats(*spot(r, places[j]), *turn(r))), ('direct', j, floats(r.choice([1, 2, .5, 3])), floats(*spot(r, places[j]), *turn(r))), ('homepos', j, floats(*spot(r))), ('unignore', j), ('skip', j, r.randrange(2)), ('use', j, r.randrange(2))]))
                else: b = r.choice([.05, .3, .5]); far = r.random() < .5; do('lod', j, '%x' % sum(1 << x for x in (17, 19, 39, 53, 62) if r.random() < b * (.3 if x == 53 else 1)), '%x' % (sum(1 << x for x in (1, 2, 4, 5, 7, 8, 10, 11, 12, 13) if r.random() < b) | (6 if far else 0)), r.choice([0, 4]), r.choice([1, 1, 1, 0, 2, 3]), r.choice([0, 0, 0, 1]), '%x' % sum(1 << x for x in (3, 17) if r.random() < .3))
        k = r.random(); i = r.randrange(n) if n else 0
        live = [j for j in range(n) if e.live(j)]
        if loose and k < .5 and all(e.live(j) for j in loose):      # begin together
            if len(loose) > 1 and r.random() < .8: do('simul', len(loose), ','.join(map(str, loose)))
            loose = []
        if k < (.4 if n < 4 else .03) or loose:
            comps = [c for c in ALL if r.random() < r.choice([.3, .6, .95])]; comps = [c for c in ALL if c in comps or c == 14 and 13 in comps]; flags = 0x400000 if r.random() < .4 else sum(1 << b for b, p in ((5, .2), (6, .6), (13, .5), (22, .4), (26, .08), (29, .05), (11, .3), (7, .05), (0, .05), (12, .3), (30, .3)) if r.random() < p)
            at = spot(r); places.append(at); do('actor', no, ','.join(map(str, comps)) or '-', r.choice([2, 3, 3, 3, 4]) | r.choice([0, 8]), '%x' % flags, r.choice([-1, -1, -1, r.randrange(18), -2147483648]), int(r.random() < .7), r.choice(['-', '-', '-', '%d.%d' % (r.randrange(5), r.randrange(2))]),
               r.choice(['-', '-', '-', r.randrange(2)]), r.choice(['Obj', 'Obj', 'Obj', 'Player']), r.choice([0, 0, 0, 1, 2, 5]), int(r.random() < .15), r.choice([0, 0, 0, 1, 2, 3]), floats(*at, *turn(r)))
            if len(e.procs) > no and (loose or r.random() < .25): loose.append(no)
            if len(loose) > 3: loose = loose[:3]; do('simul', 3, ','.join(map(str, loose))); loose = []
            no = len(e.procs)
        elif k < .70: do('frame', '0')
        elif k < .73: do('threads')
        elif k < .77: do('req', *request(r, False).split(':'))
        elif not n: continue
        elif k < .83:
            c = r.randrange(4); near = places[i] if r.random() < .5 else None; m = int(r.random() < .6)
            if c < 3: do('pos', i, floats(*spot(r, near)), m)
            if c > 1: do('rot', i, floats(*turn(r)), m)
        elif k < .84: do('scale', i, floats(*r.choice([(1, 1, 1), (2, 2, 2), (1, .5, 1)])))
        elif k < .85: do('home', i, floats(*spot(r), *turn(r)))
        elif k < .89: do('mask', i, r.choice(['11111111', '22222222', 'a0b0c0d0']), '%x' % sum(1 << b for b in (2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 16, 17, 18, 20) if r.random() < r.choice([.1, .1, .5])))
        elif k < .92: do('unmask', i, r.choice(['11111111', '22222222', 'a0b0c0d0']))
        elif k < .93: do('pre', i, '%x' % (1 << r.choice([29, 6, 13, 7, 30, 11, 12])))
        elif k < .94: do('bits', i, '%x' % (1 << r.choice([23, 23, 25, 20, 21, 24, 0, 18])))
        elif k < .95: do('state', i, *r.choice([('1ff0000', '1fe0000'), ('0', '1ff0000'), ('3c0', '40'), ('3c0', '0'), ('f000', '1000'), ('f000', '0')]))
        elif k < .96: do('fades', i, r.choice([4, 4, 4, 0x24, 0x14, 0xc, 0, 0x2c, 0x1c]))
        elif k < .965: do('xlink', i, r.choice([4, 0, 0x84, 0x80, 8]))
        elif k < .97: do('event', i, r.randrange(2))
        elif k < .98: do(r.choice(['fadeDelete', 'fadeSleep', 'fadePause', 'cancelFade', 'fadePause', 'cancelFade']), i, r.choice([0, 1, 3, 5]))
        elif k < .982:
            if len(live) > 1: q = r.sample(live, min(len(live), r.choice([2, 2, 3]))); q and r.random() < .5 and bonds.append(q[:2]) or do('tie', r.randrange(3), ','.join(map(str, q)))
            if len(bonds) > 5: bonds = bonds[2:]
        elif k < .984: do(*r.choice([('farpause', i, r.randrange(2)), ('pair', i, r.randrange(n))]))
        elif k < .99: do('wake', i, r.choice([0x7ff, 0x7ff, 8]), r.choice([0, 1, 2, 3, 4, 7, 8, 16, 24, 32, 0x43, 0x47, 0x41, 0x42, 0x44, 0x60, 0x19, 0x12]), floats(*spot(r, places[i]), *turn(r), 2, 1, 1))
        elif k < .992:
            if r.random() < .7: [do('pre', j, '10') for j in live if r.random() < .6 and not e.i(e.q(e.procs[j] + 0x370) + 0x98) & 0x10]
            do('judge', r.choice([-1, -1, -1, r.randrange(18), -2147483648]), r.randrange(3))
        elif k < .994: do('interval', r.choice([1, 2, 2, 3, 4]))
        elif k < .995:
            do(*r.choice([('force', i, floats(*spot(r, places[i]), *turn(r)), r.randrange(2)), ('teleport', i, floats(*spot(r, places[i]), *turn(r))), ('direct', i, floats(r.choice([1, 2, .5, 3])), floats(*spot(r, places[i]), *turn(r))), ('homepos', i, floats(*spot(r))),
                          ('unignore', i), ('skip', i, r.randrange(2)), ('use', i, r.randrange(2)), ('use', i, 1)]))
        elif k < .996: do('moved', floats(*spot(r), *turn(r)))
        else: do(r.choice(['hold', 'hold', 'letGo']), r.choice(['0c05d321', '0c05d321', '4a02340c', '2d67e2da']))

if __name__ == '__main__':
    P.load_image(sys.argv[1]); R = sys.argv[2]; T, F = table_files(R), romfs_files(R); e = ActorExe(T, **F); e.run(); cases = int(sys.argv[4]) if len(sys.argv) > 4 else 500; r = random.Random(int(sys.argv[5]) if len(sys.argv) > 5 else 4); t = time.time(); out = []
    for i in range(cases):
        case(e, out, r, r.choice([20, 60, 120]))
        if i % 20 == 0: print(i, len(out), '%.0f s' % (time.time() - t), end='\r')
    with gzip.open(sys.argv[3], 'wt', encoding='utf8', newline='\n', compresslevel=9) as z: z.write('\n'.join(out) + '\n')
    print('%d cases, %d lines, %.0f s' % (cases, len(out), time.time() - t))
