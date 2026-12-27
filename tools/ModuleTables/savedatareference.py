# Runs the writing and loading of save files of the TotK 1.2.1 exe itself (gmd::GameDataMgr) under Unicorn and writes what comes out, for tools/MSysEngineSharp.Verify --savedata.
# usage: savedatareference.py <image prefix> <GameDataList.Product.110.byml that Verify --file wrote> <output .txt.gz> [made-up lists] [seed] [steps with the game's own list]
#
# What is real: reading the list with its "MetaData", all stores with their second copies, calc, asking for a save and for a load, and what the thread does for each message. The thread itself is not there:
# its messages wait, and are done one by one at times chosen by chance, so that new values and resets come before, during and after the writing. The buffers are zeroed before the game gets them.
# The files that come out are loaded again, into the same list and into other ones that share some hashes (as other types, as arrays instead of single flags), and also after a few numbers in them were changed.
import sys, os, struct, gzip, time, random, base64, zlib, gc
sys.dont_write_bytecode = True
import gamedatareference as G
from gamedatareference import *

META, REQUEST_SAVE, REQUEST_LOAD, THREAD = 0x7102415f80, 0x7100c2e9b8, 0x7101730eec, 0x7102414620
IS_CHANGED = dict(Int=0x710241fadc, IntArray=0x7100cdba8c, Enum=0x71024212a4, EnumArray=0x71008d567c)
LOADED = []

class SaveData(G.GameData):
    def __init__(s, data, room=4096, notes=None):
        super().__init__(data, room, notes); u = s.u; s.messages = []; s.size_of_file = len(data)
        code = s.put(struct.pack('<4I', *[0xd65f03c0] * 4)); table = s.q(s.q(s.mgr + 0xce0)); s.w(table + 0x18, code)          # sendMessage of the thread
        u.hook_add(UC_HOOK_CODE, lambda u, *_: s.messages.append(u.reg_read(X[1])), begin=code, end=code)
        d = s.alloc(32); s.call(KEYED, s.it, d, s.put(b'MetaData\0')); s.call(META, s.mgr, d, s.heap)
        a = s.q(s.mgr + KEY + 8); s.flags['Bool64bitKey'] = [(h, a + 16 * k) for k, (h, _) in enumerate(s.flags['Bool64bitKey'])]
        s.count_files, s.entries = s.i(s.mgr + 0xcc0), s.q(s.mgr + 0xcc8)
    def entry(s, k): return s.entries + 0x80 * k
    def meta(s):
        o = ['%x' % s.u32(s.mgr + 0xcb0)]; h = s.q(s.mgr + 0xcd8)
        for k in range(s.count_files): e = s.entry(k); o.append('%s:%x:%x:%x' % (s.cstr(s.q(e)), s.u32(e + 0x50), s.u32(e + 0x54), s.u32(h + 4 * k)))
        return 'meta ' + ' '.join(o)
    def raw(s, t, v):
        """What was given to a setter, as hex."""
        t = t.replace('Array', '')
        if t in ('Bool', 'Bool64bitKey', 'Int', 'UInt', 'Enum'): return struct.pack('<I', v).hex()
        if t == 'UInt64': return struct.pack('<Q', v).hex()
        if t == 'Float': return struct.pack('<f', v).hex()
        if t in ('Vector2', 'Vector3'): return bytes(s.u.mem_read(v, 8 if t == 'Vector2' else 12)).hex()
        if t == 'Binary': n = s.i(v + 8); return bytes(s.u.mem_read(s.q(v), n)).hex() if n else '.'
        a = s.q(v)
        if t[0] == 'S': return s.u_bytes(a).hex() or '.'
        b = b''
        while b[-2:] != b'\0\0' or len(b) & 1: b += bytes(s.u.mem_read(a + len(b), 2))
        return b[:-2].hex() or '.'
    def set(s, t, h, i, v, add):
        m = s.mgr
        if t in ('Float', 'FloatArray'): s.fcall(add or (ONE[t][2] or SET_ARRAY[t]), v, m if add or ONE[t][2] else m + base(t), h, i)
        elif t in PUSH: s.call(PUSH[t], m + base(t), s.put(struct.pack('<QQ', s.q(v), h)))
        elif t in SET_ARRAY and not add: s.call(SET_ARRAY[t], m + base(t), v, h, i)
        else: s.call(add or ONE[t][2], m, v, h, i)
    def get(s, t, h, a, i):
        m = s.mgr
        if t in GET_OF_STORE: return s.got(t, s.call(GET_OF_STORE[t], m + base(t), s.o, h, i))
        if t in IN_MEMORY: return s.shown(t, s.q(a + IN_MEMORY[t]) + (8 if t == 'Vector2Array' else 12) * i if 'Array' in t else a + IN_MEMORY[t])
        f = ONE[t][0] or ONE[t][1]; return s.got(t, s.call(f, m, s.o, h, i))
    def state(s): return '%d %d %x [%s]' % (s.i(s.mgr + 0xd0c), s.b(s.mgr + 0xd10), s.u32(s.mgr + 0xcb4), ' '.join('%d%d%d' % (s.b(s.entry(k) + 0x78) & 1, s.b(s.entry(k) + 0x78) >> 1 & 1, s.b(s.entry(k) + 0x7a)) for k in range(s.count_files)))

    def steps(s, r, files, count, whole):
        """files: [bytes], all files so far. whole: they are written out."""
        kinds = [t for t in KINDS if s.flags[t]]; saved = {t: [x for x in s.flags[t] if x[0] and s.saves(t, x[1]) >= 0] for t in kinds}; pool = []; out = []; m = s.mgr; targets = {}
        for _ in range(14):
            t = r.choice(kinds); l = saved[t] if saved[t] and r.random() < .8 else [x for x in s.flags[t] if x[0]]
            pool.append((t,) + r.choice(l))
        for _ in range(count):
            what = r.random()
            if what < .34:
                t, h, a = r.choice(pool); n = s.count(t, a); i = r.randrange(min(n, 40)) if n and 'Array' in t else 0; c = s.choices(t, a) if 'Enum' in t else ()
                add = ONE[t][3] if r.random() < .3 else 0; v = s.value(t, Script(r.getrandbits(32)), c); s.set(t, h, i, v, add); out.append('set %s %x %d %d %s' % (t, h, i, add != 0, s.raw(t, v)))
            elif what < .40: v = r.randrange(10); s.u.mem_write(m + 0xcb8, struct.pack('<I', s.u32(m + 0xcb8) | 1 << v)); out.append('reset %d' % v)
            elif what < .62: s.call(CALC, m); out.append('calc = %s | %s' % (s.changes(), s.state()))
            elif what < .74:
                k = r.randrange(s.count_files + (r.random() < .05)); size = max(s.u32(s.entry(j) + 0x50) for j in range(s.count_files)); at = s.alloc(size + 16); s.u.mem_write(at, bytes(size)); ok = s.call(REQUEST_SAVE, m, at, k) & 1
                if ok: targets[k if k < s.count_files else 0] = at, size
                out.append('save %d = %d' % (k, ok))
            elif what < .90:
                if not s.messages: continue
                w = s.messages.pop(0); s.call(THREAD, m, 0, w); out.append('thread = %d %d' % (w & 0xff, w >> 32 if w & 0xff == 1 else 0))
                if w & 0xff == 1:
                    k = w >> 32; at, size = targets[k]; b = bytes(s.u.mem_read(at, size)); files.append(b); n = len(b.rstrip(b'\0'))
                    out.append('file %x %s' % (s.u32(s.entry(k) + 0x58), b[:n].hex() if whole else ' '.join('%08x' % zlib.crc32(b[j:j + 0x4000]) for j in range(0, size, 0x4000))))
            elif what < .95 and files:
                k = len(files) - 1 - min(r.randrange(len(files)), r.randrange(len(files))); b = bytearray(files[k]); changes = damage(r, b) if r.random() < .5 else []; i = r.randrange(s.count_files); ok = s.call(REQUEST_LOAD, m, s.put(bytes(b) + bytes(4096)), i) & 1
                out.append('load %d %d %s = %d' % (i, k, ' '.join('%x:%x' % c for c in changes), ok))
            elif what < .97:
                t = [x for x in pool if x[0] in IS_CHANGED]
                if not t: continue
                t, h, a = r.choice(t); i = r.randrange(s.count(t, a) + 1); s.u.mem_write(s.o, b'\0'); ok = s.call(IS_CHANGED[t], m + base(t), h, i, s.o) if 'Array' in t else s.call(IS_CHANGED[t], m + base(t), h, s.o)
                out.append('changed %s %x %d = %s' % (t, h, i, s.b(s.o) if ok & 1 else '-'))
            else: t, h, a = r.choice(pool); i = r.randrange(s.count(t, a)) if s.count(t, a) else 0; out.append('get %s %x %d = %s' % (t, h, i, s.get(t, h, a, i)))
        return out
    def idle(s):
        """Until nothing waits any more, so that the memory of the files can be used again."""
        out = []
        for _ in range(4):
            while s.messages: s.call(THREAD, s.mgr, 0, w := s.messages.pop(0)); out.append('thread = %d %d' % (w & 0xff, w >> 32 if w & 0xff == 1 else 0))
            s.call(CALC, s.mgr); out.append('calc = %s | %s' % (s.changes(), s.state()))
        return out
    def saves(s, t, a):
        if t == 'Bool64bitKey': return struct.unpack('b', s.u.mem_read(a + 0xd, 1))[0]
        return s.i(a + (0x14 if 'Array' in t else 0x10))
    def all(s):
        out = []
        for t in KINDS:
            for h, a in s.flags[t]:
                if h: out.append('all %s %x = %s' % (t, h, ', '.join(s.get(t, h, a, i) for i in range(s.count(t, a)))))
        return out

def parts(b):
    """[(place, type, first number of the entry)] of a file that is in order; type -1 for the 0 and the type in front of a part."""
    at = 0x20; out = []
    while True:
        out.append((at, -1)); t = struct.unpack_from('<I', b, at + 4)[0]; at += 8
        if t == 0x20: out.append((at, 0x20)); return out
        while struct.unpack_from('<I', b, at)[0]: out.append((at, t)); at += 8
def damage(r, b):
    """Changes up to three numbers, never so that a length or a place is not one any more: the game would write or read somewhere in its memory."""
    l = parts(b); done = []
    def put(at, v): struct.pack_into('<I', b, at, v); done.append((at, v))
    for _ in range(r.randrange(1, 4)):
        at, t = r.choice(l); w = struct.unpack_from('<I', b, at + 4)[0]; what = r.randrange(9)
        if what == 0: put(*r.choice([(0, 5), (4, r.getrandbits(32)), (8, r.choice([0x20, 0, 0x24, 0x28, 0x60, at])), (8, 0xffffffff)]))
        elif what < 4 and t >= 0 and t != 0x20: put(at, r.choice([0, r.randrange(1, 40), struct.unpack_from('<I', b, r.choice(l)[0])[0]]))        # the hash
        elif what == 4 and t == -1: put(at + r.choice([0, 4]), r.choice([0, 7, 0x21, 0x20])); break
        elif what == 5 or t == 0x20: put(l[-1][0], r.choice([0x179ec2d, 7, struct.unpack_from('<I', b, l[-1][0])[0]])); (put(l[-1][0] + 4, 0) if r.random() < .2 else 0)
        elif t in (1, 3, 5, 7, 9, 11, 13, 15, 17, 21, 23, 25, 27, 29, 31): put(w, r.choice([0, 1, 2, 3, 0xffffffff, 100 if t in (3, 5, 7, 13) else 1]))                                       # how many
        elif t in (12, 14, 16): [put(w + 4 * k, 0x78787878) for k in range(4 << (t - 12) // 2)]                                   # a text without an end
        elif t == 18: put(w, r.choice([0, 1, 0xffffffff]))
        elif t in (2, 4, 6, 20): put(at + 4, r.getrandbits(32))
    return done

def meta(seed):
    def f(U):
        r = random.Random(seed ^ 0x77); n = r.choice([2, 2, 3, 1]); hashes = [0x11111111, 0x22222222, 0x33333333]; names = ['slot_', 'option', 'x' * 70]
        d = dict(FormatVersion=U(r.getrandbits(31)), SaveDirectory=names[:n], SaveDataSize=[U(0x10000)] * (n + (r.random() < .1)), SaveDataOffsetPos=[U(r.choice([0x700, 0x704, 0x800])) for _ in range(n)], SaveTypeHash=[U(h) for h in hashes[:n]])
        if r.random() < .1: d.pop('FormatVersion')
        return d
    return f

def one(job):
    """One made-up list, on its own: a few files of other lists come first."""
    prefix, seed = job; r = random.Random(seed); files = []; out = []
    if not LOADED: P.load_image(prefix); LOADED.append(1)
    try:
        for k in range(3):
            kinds = [t for t in STORE if r.random() < .8]; data, _ = made(seed * 3 + k, kinds + [t for t in ('Bool', 'BoolArray', 'Enum', 'EnumArray') if t not in kinds], meta(seed * 3 + k)); notes = None if r.random() < .5 else ([r.choice([4096, 0, 1, 2, 3, -1]) for _ in range(33)], [int(r.random() < .8) for _ in range(33)])            # how many changes each type can note, and whether it does
            e = None; gc.collect(); e = SaveData(data, 4096, notes); index_of(e)                  # the memory of the one before is only given back by the collector
            out += ['list ' + base64.b64encode(data).decode() + (' ' + ' '.join('%d:%d' % x for x in zip(*notes)) if notes else ''), e.meta()] + e.steps(r, files, 90, True) + e.all()
        return out, None
    except Exception as x: return None, 'list %d left out: %s' % (seed, str(x)[:200])
def index_of(e): e.flags = {t: e.flags.get(t, []) for t in KINDS}

def main():
    import multiprocessing as M
    prefix, file, output = sys.argv[1:4]; lists = int(sys.argv[4]) if len(sys.argv) > 4 else 300; first = int(sys.argv[5]) if len(sys.argv) > 5 else 1; own = int(sys.argv[6]) if len(sys.argv) > 6 else 400; t0 = time.time(); bad = 0
    with gzip.open(output, 'wt', encoding='utf8', newline='\n') as f:
        jobs = [(prefix, first + k) for k in range(lists)]
        def write(k, o):
            nonlocal bad
            lines, why = o
            if why: bad += 1; print(why, flush=True); return
            f.write('case %d\n' % (first + k)); f.write(''.join(l + '\n' for l in lines))
        if lists < 5: [write(k, one(j)) for k, j in enumerate(jobs)]
        else:
            with M.Pool(8) as p:
                for k, o in enumerate(p.imap(one, jobs, 2)): write(k, o)
        print('%d lists, %d left out, %.0f s' % (lists, bad, time.time() - t0), flush=True)
        if own:
            P.load_image(prefix); e = SaveData(open(file, 'rb').read()); print('read, %.0f s' % (time.time() - t0), flush=True)
            f.write('case own\nlist\n%s\n' % e.meta()); r = random.Random(first); top = e.q(e.heap + 0x40)
            for k in range(own // 100):
                f.write('case own %d\n' % k); f.write(''.join(l + '\n' for l in e.steps(r, [], 100, False) + e.idle())); e.w(e.heap + 0x40, top)
    print('done %.0f s' % (time.time() - t0), flush=True)
if __name__ == '__main__': main()
