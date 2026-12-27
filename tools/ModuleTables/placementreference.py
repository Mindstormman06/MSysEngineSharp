# Runs the placement of the exe on random series of steps and writes what came out, for tools/MSysEngineSharp.Verify --placement.
# usage: placementreference.py <image prefix> <romfs> <output .txt.gz> [cases] [seed]
import gzip, random, time
from placementexe import *

class Crash(Exception): pass        # the game would have crashed here: something that cannot happen in it

def case(e, out, r, length):
    n1, n2 = r.choice([1, 2, 4]), r.choice([0, 1, 2]); sets = lambda n: ';'.join('%d.%d.%d' % (r.choice([2, 6, 14, 30]), r.randrange(3), r.choice([1, 3, 6])) for _ in range(n)) or '-'; side = r.choice([(-200, -160, 200, 160), (-100, -100, 100, 100), (0, 0, 300, 100), (-250, 10, 90, 170), (-5000, -4000, 5000, 4000)])
    v = [','.join(map(str, side)), r.choice([20, 40, 80]), 400, r.choice(['60,30,10', '8,4,2', '3', '100,3,1']), r.choice([0, 2, 40]), r.choice([5, 5, 0, -1, 30.5]), r.choice([1, 1, 0, 2, 5, 9]), r.choice([0, 256, 256, 3]), sets(n1), sets(n2), r.choice([0, 3, 40, 40]), r.choice([0, 1, 4]), r.choice([0, 1, 4, 4]), ','.join(str(r.choice([0, 0, 1, 2, 3])) for _ in range(4)), r.choice([0, 1])]
    v = [str(x) for x in v]; out.append('case\t' + ' '.join(v)); e.begin(v); out.extend(e.trace); all_sets = [x.split('.') for x in ';'.join(x for x in v[8:10] if x != '-').split(';')]; cap = [int(x[0]) for x in all_sets]; kinds = [int(x[1]) for x in all_sets]; aicap = [int(x[2]) for x in all_sets]
    members = {i: [] for i in range(len(cap))}; ngroups = {i: 0 for i in range(len(cap))}; pres = []; dyn = []; actors = 0; links = 0; bound = {}; span = max(side[2] - side[0], side[3] - side[1]); calm = r.choice(['01234', '0123456', '0123456789', '0', '3456789'])
    def do(*a):
        a = [str(x) for x in a]; e.trace.clear(); out.append('> ' + ' '.join(a))
        try: e.step(a)
        except Exception as x: out.pop(); raise Crash(str(x))
        out.extend(e.trace)
    def spot(near=None): return tuple(round((near[i] if near else 0) + (r.uniform(-8, 8) if near and r.random() < .6 else r.uniform(side[i] - 20, side[i + 2] + 20) if not near else r.uniform(-60, 60)), 2) for i in range(2))
    def one():
        f = sum(1 << b for b, p in ((0, .05), (1, .05), (6, .7), (7, .08), (11, .5), (12, .1), (13, .5), (20, .05), (21, .15), (27, .1), (31, .1), (9, .04), (23, .03)) if r.random() < p); places.append(spot(r.choice(places) if places and r.random() < .5 else None))
        return ['%x' % f, r.choice([1, 1, 1, 3, 5, 7, 2, 0]), r.choice([0, 10, 25, 60, 200, -1, span * 3, round(r.uniform(1, span), 2)]), '%s,%s' % places[-1], r.randrange(4), int(r.random() < .5), int(r.random() < .3), r.choice([0, 0, 0, 7])]
    places = []; at = [None] * 3
    def fill(i):
        nonlocal links
        first = len(e.pre)
        for _ in range(r.randint(1, cap[i])): do('pre', i, *one())
        mine = list(range(first, len(e.pre))); members[i] = mine; pres.extend(mine); free = mine[:]; r.shuffle(free); ngroups[i] = 0
        while free and ngroups[i] < aicap[i] and r.random() < .6: k = r.randint(1, 4); g, free = free[:k], free[k:]; do('group', i, r.randrange(8), r.choice(['100', '100', '100', '101', '110', '000']), ','.join(map(str, g + ([-1] if r.random() < .05 else [])))); ngroups[i] += 1
        free = mine[:]; r.shuffle(free)
        while len(free) > 1 and r.random() < .5: k = r.randint(2, 3); g, free = free[:k], free[k:]; do('sim', i, ','.join(map(str, g)))
        while len(mine) > 1 and links < 50 and r.random() < .6: do('link', *r.sample(mine, 2), r.choice(['Reference', 'Reference', 'Other'])); links += 1
        if r.random() < .9: do('publish', i)
    turned = False; ai = 0
    for t in range(length):
        if t % 6 == 0: do('answers', ''.join(r.choice(calm) for _ in range(r.choice([3, 7, 13, 29]))))
        k = r.random(); alive = [p for i in members for p in members[i]] + dyn; p = r.choice(alive) if alive else None
        if ai == 0 and k < .06 or t == 1: do('take', r.choice(kinds)); i = next((i for i, l in enumerate(out[::-1]) if l.startswith('gives')), None); g = int(out[-1 - i].split()[1]) if i is not None else -1; g >= 0 and fill(g); do('mode', 0, '4800')
        elif k < .22: i = r.randrange(3); at[i] = spot(at[i]) if r.random() < .85 else None; do('place', i, *(at[i] or ('-',)))
        elif k < .42: do('calc')
        elif k < .62: do('thread')
        elif k < .64: do('forbid', r.choice([0, 0, 1]))
        elif k < .655: do('around', r.randrange(2))
        elif k < .67: do('mode', *r.choice([('20000', '20000'), ('20000', '0'), ('c0000', '40000'), ('c0000', '0'), ('100000', '100000'), ('100000', '0'), ('0', '10000'), ('0', '4800'), ('0', '800'), ('0', '100'), ('0', '20')]))
        elif k < .675: do('first')
        elif k < .68: do('interval', r.choice([300, 3, 0, 20]))
        elif k < .685: do('waits', r.randrange(2))
        elif k < .69: do('partner', r.choice([0, 1, 2, 3]))
        elif k < .70: used = [i for i in members if members[i]]; i = r.randrange(len(cap)); do(*r.choice([('invalid', i), ('delete', i, 1), ('delete', i, 0), ('finish', i)]), ); do('mode', 0, '100')
        elif k < .705: do('forget')
        elif k < .74: do('frame')
        elif k < .85: do('ai', ai, int(r.random() < .15)); ai = (ai + 1) % 3
        elif k < .855: do('noturn', 0 if turned else 1); turned = not turned
        elif k < .856: do('room', r.choice([0, 1, 2, 3, 1024, 1024]))
        elif k < .86: dyn.append(len(e.pre)); do('dyn', *one())
        elif k < .87: do('together', r.randrange(2))
        elif p is None: continue
        elif k < .92:
            q = e.pre[p]
            if r.random() < .8:
                if e.q(q + 0x20) > 3 or e.pf(q) & 0x40000 or r.random() < .1:
                    o = e.q(q + 0x20) & ~3; no = e.ano[o] if o else actors; actors += not o; do('actor', p, no, r.choice([2, 3, 4, 4, 4, 5, 6, 6, 7, 9]), r.choice(['0', '0', '100000', '400000']), '%x' % sum(1 << b for b in (1, 2, 3) if r.random() < .6), r.choice([0, 0, 0, 0, 1, 2]), int(r.random() < .05))
            elif e.q(q + 0x20) > 3 or r.random() < .2: do('gone', p, r.choice(['0', '80']))
        elif k < .93:
            busy = [x for x in alive if e.q(e.pre[x] + 0x20) > 3]
            if busy:
                p = r.choice(busy); n = len(e.pre); ways = r.choice([INFO_KINDS[e.infos.index(e.q(e.pre[p] + 0x18))]] * 5 + [0, 1, 2, 3, 4, 7]) | r.choice([0, 0, 0x20])
                do('leaves', p, '%x' % r.choice([1 << 26, 1 << 26, 1 << 27, 1 << 27, 1 << 28, 1 << 28, 1 << 29, 1 << 30, 1 << 31, 3 << 26, 3 << 27, 3 << 29, r.randrange(1, 64) << 26]), ways, '%x' % r.getrandbits(22), '%x' % r.choice([0, 0x1000, r.getrandbits(16)]), r.choice(['nan', '12.5', '0']))
                dyn.extend(range(n, len(e.pre)))
        elif k < .945: do('flag', p, *('%x' % (1 << r.choice([0, 1, 7, 7, 9, 10, 13, 20, 21, 25, 27, 6])) if r.random() < .6 else '0' for _ in range(2)))
        elif k < .95: do('turn', p)
        elif k < .965: do('remake', p, r.choice([0, 1, 2]))
        elif k < .98: do('enable', p, r.choice([0, 1, 2]))
        elif k < .984: do('allow', p)
        elif k < .987: do('mesh', p, r.randrange(2))
        elif k < .99: do('register', p)
        elif e.groups_ai: i = r.randrange(len(e.groups_ai)); do(*r.choice([('ask', i), ('logic', i, r.choice(['00', '01', '10', '11']))]))
        for i in members:
            if members[i] and not e.d(e.sets[i] + 0x10): members[i] = []

if __name__ == '__main__':
    P.load_image(sys.argv[1]); R = sys.argv[2]; T, F = table_files(R), romfs_files(R); e = PlacementExe(T, **F); e.run(); cases = int(sys.argv[4]) if len(sys.argv) > 4 else 500; r = random.Random(int(sys.argv[5]) if len(sys.argv) > 5 else 7); t = time.time(); out = []; ended = 0; why = {}
    for i in range(cases):
        try: case(e, out, r, r.choice([30, 90, 200]))
        except Crash as x: ended += 1; why[str(x)[-40:]] = why.get(str(x)[-40:], 0) + 1
        if i % 20 == 0: print(i, len(out), '%.0f s' % (time.time() - t), flush=True)
    with gzip.open(sys.argv[3], 'wt', encoding='utf8', newline='\n', compresslevel=9) as z: z.write('\n'.join(out) + '\n')
    print('%d cases, %d lines, %.0f s; %d ended early %s' % (cases, len(out), time.time() - t, ended, why))
