# Has the exe read its two tables about actors, and writes how far away each actor is there (ActorInfo and GameActorInfo rows), for tools/MSysEngineSharp.Verify --presence.
# usage: rangesreference.py <image prefix> <romfs folder> <output .txt.gz>
import gzip, multiprocessing, os, struct, sys, time
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'BancFiles'))
import infoexe as I
from romfs import Romfs

G_TAG_MAP = 0x710462ec28
E = None
def start(prefix, *t): global E; I.P.load_image(prefix); E = I.Tables(*t)
def read(n):
    s = E; s.read(n); d = bytes(s.u.mem_read(s.info, I.SIZE)); row, game, tag = struct.unpack_from('<Q', d, 0xc8)[0], struct.unpack_from('<Q', d, 0)[0], struct.unpack_from('<i', d, 0xd0)[0]
    u = lambda a, f: struct.unpack('<' + f, s.u.mem_read(a, struct.calcsize('<' + f))); out = [n]
    out.append(' '.join('%x' % x for x in (*u(row + 0x88, 'I'), *u(row + 0x90, '3I'), *u(row + 0xa8, '3I'), *u(row + 0xb8, '2I'), *u(row + 0xe0, 'I'))) if row else '-')
    out.append(' '.join('%x' % x for x in (*u(game + 0x4c, 'I'), *u(game + 0x6c, '3I'), *u(game + 0x80, '2I'), *u(game + 0x8e, 'B'))) if game else '-')
    m, t = s.q(G_TAG_MAP), s.q(s.engine + 0x30); wide = u(t + 0x60, 'I')[0] if s.q(t + 0x68) else u(s.q(t + 0x50) + u(t + 0x58, 'I')[0], 'I')[0] >> 8; bits = s.q(t + 0x70)
    def has(o):
        i = u(m + o, 'i')[0]
        if tag < 0 or i < 0: return 0
        i += wide * tag; return u(bits + (i >> 3), 'B')[0] >> (i & 7) & 1
    return '|'.join(out + [''.join(str(has(o)) for o in (0x11c, 0x164, 0x144))])
def work(L): return [read(n) for n in L]

if __name__ == '__main__':
    t = time.time(); prefix, root, out = sys.argv[1:4]; T = Romfs(root).tables(); N = I.names(T[1])
    with multiprocessing.Pool(8, start, (prefix, *T)) as pool: got = sorted(x for l in pool.imap_unordered(work, [N[i::64] for i in range(64)]) for x in l)
    with gzip.GzipFile(out, 'wb', mtime=0) as f: f.write('\n'.join(got).encode() + b'\n')
    print(len(got), 'actors', round(time.time() - t), 's')
