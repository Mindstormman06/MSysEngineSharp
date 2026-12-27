# Runs the rules of the exe for which actors are there on random cases and writes what came out, for tools/MSysEngineSharp.Verify --presence.
# usage: judgereference.py <image prefix> <output .txt.gz> [cases] [seed]
import gzip, random, time
from judgeexe import *

HASHES = [0x91d23958400ff1b9, 0xb3b35910830a7a39, 0xbdc498f0b697e4fd, 0xd96d392bfe06391f, 0xe13465e8025641b1, 0xeed3f3ccb08202ab, 0x297d1f5578fa3632, 0x38948616355060a4, 0x6e921180739f3878, 0x6df24fd8024a31a9, 0x084605cd93612695, 0x39d722343a4a5761,
          0x3d26c2653580ccd7, 0x37ecab662853c6c8, 0x820ebd3a4220e1a1, 0x8604b52f4b35cf71, 0xbb794ca8aefdf634, 0xc7544dc7db03b651, 0xd062ae92a2b77ee9, 0xe54c71b6571927ca, 0x1e44f53fc86752db, 0x677e6e1f91a31b21, 0x0a32f292b2ebde00, 0x2a2f549d51c60e14,
          0x66467aa1050d2e78, 0x8931ec285c2c165b, 0x9cf29a477eec1e9b, 0xafc5da39c0bf4105, 0x2dcb61013cfa2441, 0x33a1817ca1677b09, 0x4bca95ea90165c8d, 0x6b3dec21ef58c088, 0x857647e98c4027bb, 0x903d11eea863ae92, 0xd6e50a904b1498d6, 0xfc783ba7bb02c688, 0x1b44d9a943d70c69, 0x4203e9b9491e6037, 0x43d812b60deb2394, 0x7ebe5af32bfb9e28, 0x78d79dafe1f7d51e]
GROUPS = [0x8af4c5713d0351b4, 0x8bbd47dd19001fc3, 0x8eee41e0c26a3cba, 0x932a7b64fafd2c39, 0x99efba867886cf82, 0x9b6e6a3398155c5a, 0xa25336ad962842ec, 0xa8b5b16e86ccf2dd, 0xabfc94b7c0c4208e, 0xb4589528c9a9c626, 0xb5b9ea981fa81dd7, 0xc3d672820e4e2404,
          0xd59d62ab06c53faf, 0xd64de67a29512141, 0xe3f15c150453ad77, 0xe51e30d29c0fe63c, 0xedc3f71f1d3819ed, 0xf34d5334b9a66575, 0xfa34b615d44df73a, 0x1f6ef2490518b77, 0x6a431e96be2c9f9, 0xb1cfa455c95edd2, 0xe0ec203b53a367e, 0x19dd814dc286562d,
          0x1a321b39676e7c02, 0x2c96430b3bb616f4, 0x3a94c206eca28474, 0x4551096a7b51975f, 0x46162a0aefaefdd3, 0x4d5ce69c466969bb, 0x4eb5dbeab7e57e23, 0x539fcf6bb1dde1c2, 0x55a988563133e3f0, 0x583e0aa62be6a369, 0x62221189492c3b57, 0x698bd067d852c1ac,
          0x6fa5965797e47fbf, 0x708fe15fab333f3f, 0x7229336c94199210, 0x725dadc7b1896638, 0x7aed2d1dddfcb475]
ASKS = ['create', 'calc', 'delete', 'load', 'unload', 'state0', 'state1', 'radius', 'distance', 'shows', 'near', 'priority', 'back', 'format']

def make(r):
    p = lambda x: r.random() < x; ch = r.choice; j = lambda *a: ','.join(str(x) for x in a); bits = lambda *t: sum(1 << b for b, x in t if p(x)); n = lambda a, b: round(r.uniform(a, b), 2); v = {}
    small = p(.5); size = 100 if small else 1000; rad = lambda: ch([n(0, size), n(0, size), size, size, 0, -1, 10 * size]) if p(.8) else n(0, size); kind = lambda: ch([1, 1, 1, 0, 0, 2, 3, 4, 5, 6, 8, 9, 10])
    off = lambda: ch([0, 5, 10, 10, 45, 100, -1 if p(.3) else 20])
    v['row'] = '-' if p(.06) else j(r.randrange(9) if p(.7) else 1, rad(), kind(), off(), off(), rad(), kind(), rad(), kind(), off())
    v['game'] = '-' if p(.1) else j(ch([2, 2, 1, 1, 0, 0, 6, 3, 4, 5]), r.randrange(32) if p(.12) else 0, r.randrange(4096) if p(.15) else 0, r.randrange(2048) if p(.15) else 0, ch([500, 1500, 2500, -3]) if p(.2) else 0, ch([0, 0, 0, 5, 30, 150, 250, 500.0]), int(p(.1)))
    v['info'] = bits((0, .5), (1, .2), (3, .1), (4, .1), (6, .15), (7, .3), (8, .2), (9, .2), (13, .5), (15, .05), (17, .5), (20, .2), (21, .2), (24, .15), (28, .05), (29, .05), (27, .1)); v['name'] = ch([0, 0, 0, 1, 2]); v['tags'] = j(int(p(.5)), int(p(.1)), int(p(.1)), int(p(.2)), int(p(.2)))
    fl = bits((0, .02), (1, .04), (2, .03), (3, .3), (5, .1), (6, .5), (7, .02), (9, .02), (11, .5), (12, .4), (13, .4), (14, .2), (15, .3), (19, .3), (21, .1), (22, .06), (23, .06)) | 0x10
    field = ch([(0, 0, 0, 0), (3, 2, 2, 1), (4, 0, 2, 2), (1, 5, 3, 3)]); holes, caves, cols, rows = field; sky = r.randrange(6); total = holes * 2 + 2 + cols * rows * 4 + sky * 2 + caves * 2 + 20
    first = [0, holes * 2, holes * 2 + 2, holes * 2 + 2 + cols * rows * 4, holes * 2 + 2 + cols * rows * 4 + sky * 2, holes * 2 + 2 + cols * rows * 4 + sky * 2 + caves * 2]
    entity = 0x3ff if p(.12) else min(r.randrange(total) if p(.4) else r.choice(first) + r.randrange(5), 0x3fe)
    judge = bits((0, .2), (1, .3), (2, .4), (3, .3), (8, .2), (9, .1), (10, .4), (11, .3), (13, .1), (18, .15)) | entity << 22; v['pre'] = j(fl, judge, bits((0, .1), (1, .3), (2, .1), (3, .1), (4, .15), (6, .15), (9, .2), (11, .3), (15, .2)))
    v['hash'] = ch(HASHES) if p(.35) else 0 if p(.05) else r.getrandbits(64); v['presence'] = ch([0, 77]); v['extra'] = ch(['nan', 'nan', 0, 5, -5, 50, n(0, size), 300]); v['kinds'] = r.randrange(8) if p(.4) else 1
    y = ch([0, 0, 100, 235, -40, -60, -500, -700, -950, -1100]) + n(-20, 20); x, z = (n(-300, -200), n(-1100, -950)) if y < -500 and p(.5) else (n(-3000, 3000), n(-3000, 3000)); at = (x, round(y, 2), z); v['at'] = j(*at)
    v['turn'] = '1,0,0,0,1,0,0,0,1' if p(.7) else j(*(n(-1, 1) for _ in range(9))); v['scale'] = j(*(ch([1, 1, 2, .5, 3, n(.1, 4), 12, 150]) for _ in range(3))) if p(.5) else '1,1,1'; v['found'] = r.randrange(3); v['search'] = v['last'] = r.randrange(3)
    dist = [float(q) for q in v['row'].split(',')] if v['row'] != '-' else [100] * 10; reach = lambda: max(1, ch([dist[1], dist[5], dist[7], dist[1] + dist[3], dist[5] + dist[4], dist[7] + dist[9]]) + ch([0, 0, 40, -250, 120, 50, 100]) + r.uniform(-20, 20)) * ch([1, 1, 1, .5, 2])
    def near(o, d, flat=.5):
        a, h = r.uniform(0, 6.2832), 0 if p(flat) else r.uniform(-1, 1); import math; c = math.sqrt(1 - h * h); return (round(o[0] + d * c * math.cos(a), 2), round(o[1] + d * h + (r.uniform(-300, 300) if p(.2) else 0), 2), round(o[2] + d * c * math.sin(a), 2))
    v['places'] = ';'.join('-' if p(.15 if k == 0 else .6) else j(*near(at, reach() if p(.8) else 5000)) for k in range(6)); v['turned'] = r.randrange(64); v['rules'] = j(int(p(.06)), int(p(.4)), int(p(.4)), 0)
    v['ignores'] = int(p(.3)); v['time'] = ch([n(0, 86400), r.randrange(24) * 3600 + ch([0, 10, 299, 300, 301, 3599]), 86400, n(86400, 200000)]); v['weather'] = '%d,%s,%d,%s' % (int(p(.8)), ch('-01'), r.randrange(12), ch([-20, -10, -5, 0, 20, 40, 45, 50, 80])); v['rate'] = ch([0, .5, 1, 2])
    v['culled'] = int(p(.08)); v['hides'] = int(p(.5)); v['area'] = int(p(.2)); v['known'] = ch(['-', '-', 0, 0, 1, 1, 2, 3]); v['fairies'] = ch(['-', 0, 2, 3, 5]); v['gone'] = ch(['-', 0, 0, 1]) if v['hash'] else '-'; v['bool'] = ch(['-', 0, 1]); v['far'] = int(p(.7)); v['partners'] = r.randrange(4)
    v['maps'] = '-' if p(.1) else j(bits((0, .9), (11, .6), (12, .3), (15, .15), (16, .3), (17, .3), (20, .15)), holes, caves, cols, rows, ch([0, 0, 0, 1, 6, 1 << 13, 1 << 13 | 4]), ch([0, 0, 0, 8, 4]), ch([-150, -80, at[1] + 20, at[1] - 20])); v['skies'] = ','.join('%d%d%d' % (p(.5), p(.7), p(.4)) for _ in range(sky)) or '-'
    home = near(at, 1) if p(.5) else near(at, 30); aa = near(home, ch([0, 1, 1.4, 1.5, 20, 100])); v['actorAt'], v['home'] = j(*aa), j(*home); v['hole'] = '-' if p(.4) else j(*(round(c - r.uniform(-5, 50), 2) for c in aa), *(round(c + r.uniform(-5, 50), 2) for c in aa))
    f = 0xffff0000 if p(.15) else ch([1, 2, 3, 4, 4, 5, 6, 7, 8]) | r.randrange(max(sky, 1)) << 16; v['actor'] = j(int(p(.2)) << 12, f, ch([0, 0, 31, 93])); v['keepers'] = ';'.join('%d:%s:%d' % (ch([1, 0x80, 0x800000, 0x200000, 0x400000]) if p(.2) else 0x10, '-' if p(.1) else 4 if p(.6) else r.randrange(12) | ch([0, 0, 16, 32]), r.randrange(16) | 12 * p(.5)) for _ in range(r.randrange(1, 9))) if p(.25) else '-'; v['leftOut'] = ch([0, 0xffff, 0x101, 0x707, 1])
    v['group'] = '-' if p(.7) else j(int(p(.3)), ch([0, 1, 2, 3, 4, 5, 6, 9, 255]), int(p(.4))); v['ai'] = '-' if p(.5) else ch(GROUPS) if p(.5) else r.getrandbits(64)
    link = lambda k, to: '%s.%d.%d.%d.%d.%d.%d' % (k, to, bits((0, .1), (7, .1), (21, .05)) | 0x10, bits((9, .1)), bits((20, .7), (27, .3)), r.getrandbits(64), ch([0, 0, 9])); l = []
    if p(.5): l.append(link('Reference', int(p(.4))))
    for _ in range(r.randrange(3) if p(.4) else 0): l.append(link('StackInfo', 1))
    if p(.1): l.append('StackInfo.1.-.0.0.0.0')
    r.shuffle(l); v['links'] = ';'.join(l) or '-'
    return {k: str(x) for k, x in v.items()}

def main():
    P.load_image(sys.argv[1]); count, seed = int(sys.argv[3]) if len(sys.argv) > 3 else 4000, int(sys.argv[4]) if len(sys.argv) > 4 else 7; r = random.Random(seed); e = JudgeExe(); out = []; t = time.time()
    for k in range(count):
        v = make(r); out.append('case ' + ' '.join('%s=%s' % q for q in v.items())); e.case(v); asks = [(a,) for a in ASKS] + [('range', r.choice([0, 5, 30]), r.randrange(2)), ('view', r.choice([0, 10]))] + ([('flag',)] if v['maps'] != '-' else []); r.shuffle(asks)
        for a in asks: out.append('> ' + ' '.join(map(str, a)) + '\t' + e.ask(*a))
        if k % 500 == 499: print(k + 1, 'cases', round(time.time() - t), 's', flush=True)
    with gzip.GzipFile(sys.argv[2], 'wb', mtime=0) as f: f.write('\n'.join(out).encode() + b'\n')

if __name__ == '__main__': main()
