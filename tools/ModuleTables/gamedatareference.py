# Runs the flag store of the TotK 1.2.1 exe itself (gmd::GameDataMgr) under Unicorn on the game's own list of flags and writes what comes out, for tools/MSysEngineSharp.Verify --gamedata.
# usage: gamedatareference.py <image prefix> <GameDataList.Product.110.byml that Verify --file wrote> <output .txt.gz> [cases] [seed]
#
# What is real: reading the list, all stores, setting, adding, both kinds of getters, structs, expressions, resets and calc. The log of changes, which the game has for some types only, is on for all.
# Every case picks a few flags, structs and expressions and does 60 things with them, all by chance; the values stay from one case to the next. MSysEngineSharp.Verify picks the same ones, from the same numbers.
import sys, os, struct, gzip, time
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema'))
import ppexe as P
from ppexe import *

CONSTRUCT, INITIALIZE_DATA, CALC = 0x71012fe44c, 0x7100c3a62c, 0x7100ee9704
STORE = ['Bool', 'BoolArray', 'Int', 'IntArray', 'Float', 'FloatArray', 'Enum', 'EnumArray', 'Vector2', 'Vector2Array', 'Vector3', 'Vector3Array', 'String16', 'String16Array', 'String32', 'String32Array', 'String64', 'String64Array',
         'Binary', 'BinaryArray', 'UInt', 'UIntArray', 'Int64', 'Int64Array', 'UInt64', 'UInt64Array']
SIZE = dict(Bool=0x18, BoolArray=0x40, Int=0x28, IntArray=0x40, Float=0x28, FloatArray=0x40, Enum=0x38, EnumArray=0x50, Vector3=0x40, Vector3Array=0x48, String64=0x108, String64Array=0x90, UInt=0x28, UIntArray=0x40, UInt64=0x30, String32=0xa8)
base = lambda t: 8 + 0x60 * STORE.index(t)
STRUCT, EXP, KEY = 0xc08, 0xc30, 0xc58
# The symbol list calls some of the add functions "set"; their requests have a 1 as the kind, and calc adds these.
# type: (get, get "Direct", set, add); the place in an array is the last argument
ONE = dict(
    Bool=(0x7100d45810, 0x71007dce38, 0x7100b20a48, 0), BoolArray=(0x710126dd10, 0x71007d91e0, 0, 0), Int=(0x71010cd5bc, 0x7100f39b90, 0x7100b51b08, 0x71015c3ae8), IntArray=(0x7100db4598, 0x71012f1e7c, 0x71018e9cfc, 0x7101901e08),
    Float=(0x7100d7d620, 0x7100b95770, 0x7100b964fc, 0x7101990124), FloatArray=(0x71019d8cf4, 0x7101a89d94, 0, 0x710199019c), Enum=(0x7100d4447c, 0x7100f92f04, 0x7100d451b0, 0), EnumArray=(0x7100877edc, 0, 0, 0),
    Vector3=(0x71010bcac0, 0, 0x7100decdec, 0x7101990fd8), Vector3Array=(0, 0, 0, 0x7101991050), String64=(0x7100e41aa0, 0x710164a364, 0x7100fcd7d8, 0), String64Array=(0, 0, 0, 0),
    UInt=(0x7101068290, 0, 0x710110a95c, 0), UIntArray=(0x71019da89c, 0, 0, 0), UInt64=(0x710110f380, 0, 0x7101b597d4, 0), Bool64bitKey=(0x71013f3300, 0, 0x71015b6e38, 0))
SET_ARRAY = dict(IntArray=0x710080f188, FloatArray=0x7100b9660c, Vector3Array=0x7100decf20, BoolArray=0x71007abb6c, EnumArray=0x710080fa74, String64Array=0x7100b65f48, UIntArray=0x710080ff30)        # of the store
GET_STRUCT, GET_STRUCT_INDEX, GET_MEMBER, GET_MEMBER_INDEX = 0x7100ddbb04, 0x7100cbae34, 0x710080e6c4, 0x7100942fe8
IN_STRUCT = dict(Bool=(0x7100ba7238, 0x71007ab63c), Int=(0x7100882864, 0x710080eb0c), Enum=(0x7100bad788, 0x710080f2f0), UInt=(0x7100e5d638, 0x710080e7f4), Vector3=(0x7100bdf940, 0x71009f2534), String64=(0x7100d44600, 0x7100c12e4c))
BOOLS_IN_STRUCT = 0x7100f27028, 0x71015b07fc
ITER, KEYED = 0x7100dd5a20, 0x710075aa4c                                                 # byaml::ByamlIter: constructor, tryGetIterByKey
GET_EXP, GET_EXP_DIRECT = 0x71008773c8, 0x71007d72c8
KINDS = ['Bool', 'BoolArray', 'Int', 'IntArray', 'Float', 'FloatArray', 'Enum', 'EnumArray', 'Vector3', 'Vector3Array', 'String64', 'String64Array', 'UInt', 'UIntArray', 'UInt64', 'Bool64bitKey']
TEXTS = ['', 'a', 'Weapon_Sword_001', 'Npc_Zelda', 'x' * 63, 'y' * 64, 'z' * 90]
FLOATS = [0.0, -0.0, 1.0, -1.5, 100.25, 1e-8, 3e38, float('nan')]

class Script:
    def __init__(s, seed): s.x = seed & 0xffffffff
    def next(s, n): s.x = (s.x * 1664525 + 1013904223) & 0xffffffff; return (s.x >> 8) % n

class GameData(P.Exe):
    def __init__(s, data):
        super().__init__(); s.register(); u = s.u
        s.mgr = s.alloc(0xd40); s.call(CONSTRUCT, s.mgr); s.w(s.mgr + 0xce0, s.put(struct.pack('<Q', s.put(struct.pack('<16Q', *[s.callback] * 16)))))     # the thread that saves: only asked for its priority
        s.file = s.put(data + bytes(16))
        arg = bytearray(0x12c); struct.pack_into('<33i', arg, 0, *[4096] * 33); struct.pack_into('<33i', arg, 0x84, *[4096] * 33); arg[0x108:0x12c] = b'\1' * 0x24
        end = '>' if data[:2] == b'BY' else '<'; root = struct.unpack_from(end + 'I', data, 12)[0]
        s.it = s.alloc(32); s.call(ITER, s.it, s.file); d = s.alloc(32); s.call(KEYED, s.it, d, s.put(b'Data\0'))
        s.call(INITIALIZE_DATA, s.mgr, d, s.heap, s.heap, 1, s.put(bytes(arg)))
        s.o, s.o2, s.h, s.h2 = s.alloc(0x100), s.alloc(0x100), s.alloc(32), s.alloc(32)
        s.flags = {t: s.table(base(t), SIZE[t]) for t in KINDS if t in STORE}
        n, a = s.i(s.mgr + KEY), s.q(s.mgr + KEY + 8); s.flags['Bool64bitKey'] = [(s.q(a + 16 * k), 1) for k in range(n)]        # sorted by hash
        s.structs = s.table(STRUCT, 0x20); s.exps = s.table(EXP, 0x18)
    def u32(s, a): return s.i(a) & 0xffffffff
    def table(s, o, size):
        """[(hash, address)] of a store in the order of the file."""
        a = s.mgr + o; n = s.i(a + 8); at = s.q(a + 0x10); m, cap = s.q(a + 0x18), s.i(a + 0x24); out = [(0, 0)] * n
        raw = struct.unpack('<%dI' % (2 * cap), s.u.mem_read(m, 8 * cap))
        for k in range(cap):
            if raw[2 * k]: out[raw[2 * k + 1]] = (raw[2 * k], at + size * raw[2 * k + 1])
        return out
    def count(s, t, a):
        o = dict(BoolArray=0x20, IntArray=0x20, FloatArray=0x20, EnumArray=0x20, UIntArray=0x20, Vector3Array=0x28, String64Array=0x70).get(t); return s.i(a + o) if o else 1
    def choices(s, t, a): o = 0x28 if t == 'Enum' else 0x40; return struct.unpack('<%dI' % s.i(a + o), s.u.mem_read(s.q(a + o + 8), 4 * s.i(a + o)))
    def fcall(s, f, value, *a): s.u.reg_write(UC_ARM64_REG_S0, struct.unpack('<I', struct.pack('<f', value))[0]); return s.call(f, *a)

    # what is written
    def shown(s, t, a):
        t = t.replace('Array', ''); r = lambda n, f: struct.unpack('<' + f, s.u.mem_read(a, n))
        if t in ('Bool', 'Bool64bitKey'): return str(s.b(a))
        if t == 'Int': return str(r(4, 'i')[0])
        if t in ('Enum', 'UInt'): return '%08x' % r(4, 'I')[0]
        if t == 'UInt64': return '%x' % r(8, 'Q')[0]
        if t == 'Float': return bits(r(4, 'I')[0])
        if t == 'Vector3': return ' '.join(map(bits, r(12, '3I')))
        return '"%s"' % s.cstr(s.q(a))
    def value(s, t, r, choices=()):
        """A new value: (what it is in Python, how the exe takes it)."""
        t = t.replace('Array', '')
        if t in ('Bool', 'Bool64bitKey'): return r.next(2)
        if t == 'Int': return (r.next(5) - 2 if r.next(3) else [2147483647, -2147483648, 1000000][r.next(3)]) & 0xffffffff
        if t == 'UInt': return r.next(5) if r.next(3) else [0xffffffff, 1000000][r.next(2)]
        if t == 'UInt64': return r.next(5) | r.next(3) << 40
        if t == 'Enum': return choices[r.next(len(choices))] if choices and r.next(6) else 0x1234567
        if t == 'Float': return FLOATS[r.next(8)]
        if t == 'Vector3': return s.put(struct.pack('<3f', *[FLOATS[r.next(8)] for _ in range(3)]))
        return s.put(struct.pack('<Q', s.put(TEXTS[r.next(len(TEXTS))].encode() + b'\0' * 16)))
    def got(s, t, ok): return s.shown(t, s.o) if ok & 1 else '-'

    def changes(s):
        out = []
        for t in STORE + ['Bool64bitKey']:
            b = s.mgr + (KEY if t == 'Bool64bitKey' else base(t)); key = t == 'Bool64bitKey'
            q, size, head, n, mask = (s.q(b + 0x28), s.i(b + 0x30), s.i(b + 0x34), s.i(b + 0x38), s.i(b + 0x50)) if key else (s.q(b + 0x40), s.i(b + 0x48), s.i(b + 0x4c), s.i(b + 0x50), s.i(b + 0x58))
            l = []
            for k in range(n if q else 0):
                k = (head + k) % size
                if key: l.append('%x' % s.q(q + 8 * k))
                elif 'Array' in t: h, i = struct.unpack('<Ii', s.u.mem_read(q + 8 * k, 8)); l.append('%08x:%d' % (h, i))
                else: l.append('%08x' % s.u32(q + 4 * k))
            if l or mask: out.append('%s %x [%s]' % (t, mask & 0xffffffff, ' '.join(l)))
        return ' '.join(out)

    def case(s, seed):
        r = Script(seed); m = s.mgr; pool = []; structs = []; exps = []; top = s.q(s.heap + 0x40)
        for _ in range(8): t = KINDS[r.next(len(KINDS))]; l = s.flags[t]; pool.append((t,) + l[r.next(len(l))])
        for _ in range(2):
            h, a = s.exps[r.next(len(s.exps))]; exps.append(h); n, at = s.i(a + 8), s.q(a + 0x10)
            for k in range(n):                                                                     # its flags as well
                i, v, op = struct.unpack('<IIB', s.u.mem_read(at + 12 * k, 9))
                for t in dict([(0, ('Bool', 'BoolArray')), (8, ('BoolArray', 'Bool')), (1, ('Enum', 'EnumArray')), (9, ('EnumArray', 'Enum')), (11, ('Enum', 'EnumArray')), (12, ('Enum', 'EnumArray')), (13, ('EnumArray', 'Enum')), (14, ('EnumArray', 'Enum'))]).get(op, ()):
                    if v in s.where[t]: pool.append((t,) + s.flags[t][s.where[t][v]]); break
        for _ in range(3): structs.append(s.structs[r.next(len(s.structs))])
        out = []
        for _ in range(60):
            what = r.next(16)
            if what < 5:                                                                           # set or add
                t, h, a = pool[r.next(len(pool))]; n = s.count(t, a); i = r.next(min(n, 4)) if n else 0; c = s.choices(t, a) if 'Enum' in t else ()
                add = (ONE[t][3] if r.next(3) == 0 else 0)
                if t not in ('Vector3Array', 'FloatArray') and 'Array' in t and r.next(8) == 0: i = n + 1
                v = s.value(t, r, c)
                if t in ('Float', 'FloatArray'): ok = s.fcall(add or (ONE[t][2] or SET_ARRAY[t]), v, m if add or ONE[t][2] else m + base(t), h, i)
                elif t in SET_ARRAY and not add: ok = s.call(SET_ARRAY[t], m + base(t), v, h, i)
                else: ok = s.call(add or ONE[t][2], m, v, h, i)
                out.append('%s %s %x %d %s' % ('add' if add else 'set', t, h, i, ok & 1 if 'Array' in t else ''))       # the others answer nothing
            elif what < 8:                                                                         # get
                t, h, a = pool[r.next(len(pool))]; n = s.count(t, a); i = r.next(n + 2) - 1 if 'Array' in t else 0; direct = r.next(2)
                f = ONE[t][1] if direct else ONE[t][0]
                if not f: continue
                out.append('get%s %s %x %d %s' % (['', 'Direct'][direct], t, h, i, s.got(t, s.call(f, m, s.o, h, i & 0xffffffff))))
            elif what < 11:                                                                        # expression
                h = exps[r.next(2)]; direct = r.next(2); out.append('exp%s %08x %s' % (['', 'Direct'][direct], h, s.got('Bool', s.call([GET_EXP, GET_EXP_DIRECT][direct], m, s.o, h))))
            elif what < 14:                                                                        # structs
                h, a = structs[r.next(3)]; hd = s.h; line = 'struct %08x' % h
                if r.next(2): i = r.next(s.i(a + 0x18) + 2) - 1; ok = s.call(GET_STRUCT_INDEX, m, hd, h, i & 0xffffffff); line += ' [%d]' % i
                else: ok = s.call(GET_STRUCT, m, hd, h)
                while ok & 1:
                    st = s.q(hd); line += ' (%d %d %d)' % (s.i(st + 0x18), s.i(hd + 8), s.b(hd + 0xc)); cap, mem = s.i(st + 0x14), s.q(st + 8)
                    raw = struct.unpack('<%dI' % (2 * cap), s.u.mem_read(mem, 8 * cap)); names = sorted((raw[2 * k], raw[2 * k + 1]) for k in range(cap) if raw[2 * k])
                    if not names: break
                    name, flag = names[r.next(len(names))]; line += ' %08x' % name
                    if flag in s.where['Struct']:                                                  # a struct in it
                        sub = s.structs[s.where['Struct'][flag]][1]; nx = s.h2 if hd == s.h else s.h
                        if r.next(2): i = r.next(s.i(sub + 0x18) + 2) - 1; ok = s.call(GET_MEMBER_INDEX, m, nx, hd, name, i & 0xffffffff); line += ' [%d]' % i
                        else: ok = s.call(GET_MEMBER, m, nx, hd, name)
                        hd = nx; continue
                    t = next((t for t in KINDS[:-1] if flag in s.where[t]), None); line += ' %s' % t
                    if t is None: break
                    k = t.replace('Array', ''); a = s.flags[t][s.where[t][flag]][1]
                    if t == 'BoolArray' and r.next(2):
                        i = r.next(4)
                        if r.next(2): v = r.next(2); line += ' array set %d %d' % (i, s.call(BOOLS_IN_STRUCT[1], m, v, hd, name, i) & 1)
                        else: line += ' array get %d %s' % (i, s.got(k, s.call(BOOLS_IN_STRUCT[0], m, s.o, hd, name, i)))
                        break
                    if k not in IN_STRUCT: break
                    if r.next(2): v = s.value(t, r, s.choices(t, a) if k == 'Enum' else ()); s.call(IN_STRUCT[k][1], m, v, hd, name); line += ' set'
                    else: line += ' get %s' % s.got(k, s.call(IN_STRUCT[k][0], m, s.o, hd, name))
                    break
                out.append(line)
            elif what == 14 and r.next(3) == 0: v = r.next(10); s.u.mem_write(m + 0xcb8, struct.pack('<I', s.u32(m + 0xcb8) | 1 << v)); out.append('reset %d' % v)
            else: s.call(CALC, m); out.append('calc ' + s.changes())
        s.call(CALC, m); out.append('calc ' + s.changes()); s.w(s.heap + 0x40, top)
        return out

def bits(v): return '7fc00000' if v & 0x7fffffff > 0x7f800000 else '%08x' % v
def main():
    prefix, file, output = sys.argv[1:4]; count = int(sys.argv[4]) if len(sys.argv) > 4 else 1500; first = int(sys.argv[5]) if len(sys.argv) > 5 else 1
    P.load_image(prefix); t0 = time.time(); e = GameData(open(file, 'rb').read())
    e.where = {t: {h: k for k, (h, a) in enumerate(l) if h} for t, l in e.flags.items()}; e.where['Struct'] = {h: k for k, (h, a) in enumerate(e.structs) if h}
    print('read in %.0f s' % (time.time() - t0), {t: len(l) for t, l in e.flags.items()}, len(e.structs), len(e.exps), flush=True)
    with gzip.open(output, 'wt', encoding='utf8', newline='\n') as f:
        for k in range(count):
            f.write('case %d\n' % (first + k)); f.write(''.join(l + '\n' for l in e.case(first + k)))
            if k % 100 == 99: print(k + 1, '%.0f s' % (time.time() - t0), flush=True)
    print('done', '%.0f s' % (time.time() - t0), e.unknown)

if __name__ == '__main__': main()
