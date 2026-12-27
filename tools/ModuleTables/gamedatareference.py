# Runs the flag store of the TotK 1.2.1 exe itself (gmd::GameDataMgr) under Unicorn on the game's own list of flags and writes what comes out, for tools/MSysEngineSharp.Verify --gamedata.
# usage: gamedatareference.py <image prefix> <GameDataList.Product.110.byml that Verify --file wrote> <output .txt.gz> [cases] [seed] [made-up lists]
#
# What is real: reading the list, all stores, setting, adding, both kinds of getters, structs, expressions, resets and calc. The log of changes, which the game has for some types only, is on for all.
# Every case picks a few flags, structs and expressions and does 60 things with them, all by chance; the values stay from one case to the next. MSysEngineSharp.Verify picks the same ones, from the same numbers.
import sys, os, struct, gzip, time, random, base64
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema'))
import ppexe as P
from ppexe import *

CONSTRUCT, INITIALIZE_DATA, CALC = 0x71012fe44c, 0x7100c3a62c, 0x7100ee9704
STORE = ['Bool', 'BoolArray', 'Int', 'IntArray', 'Float', 'FloatArray', 'Enum', 'EnumArray', 'Vector2', 'Vector2Array', 'Vector3', 'Vector3Array', 'String16', 'String16Array', 'String32', 'String32Array', 'String64', 'String64Array',
         'Binary', 'BinaryArray', 'UInt', 'UIntArray', 'Int64', 'Int64Array', 'UInt64', 'UInt64Array', 'WString16', 'WString16Array', 'WString32', 'WString32Array', 'WString64', 'WString64Array']
SIZE = dict(Bool=0x18, BoolArray=0x40, Int=0x28, IntArray=0x40, Float=0x28, FloatArray=0x40, Enum=0x38, EnumArray=0x50, Vector3=0x40, Vector3Array=0x48, String64=0x108, String64Array=0x90, UInt=0x28, UIntArray=0x40, UInt64=0x30, String32=0xa8,
            Vector2=0x30, Vector2Array=0x48, String16=0x78, Binary=0x48, BinaryArray=0x60, UInt64Array=0x48, WString16=0xa8, WString16Array=0x70)
base = lambda t: 8 + 0x60 * STORE.index(t)
STRUCT, EXP, KEY = 0xc08, 0xc30, 0xc58
# The symbol list calls some of the add functions "set"; their requests have a 1 as the kind, and calc adds these.
# type: (get, get "Direct", set, add); the place in an array is the last argument
ONE = dict(
    Bool=(0x7100d45810, 0x71007dce38, 0x7100b20a48, 0), BoolArray=(0x710126dd10, 0x71007d91e0, 0, 0), Int=(0x71010cd5bc, 0x7100f39b90, 0x7100b51b08, 0x71015c3ae8), IntArray=(0x7100db4598, 0x71012f1e7c, 0x71018e9cfc, 0x7101901e08),
    Float=(0x7100d7d620, 0x7100b95770, 0x7100b964fc, 0x7101990124), FloatArray=(0x71019d8cf4, 0x7101a89d94, 0, 0x710199019c), Enum=(0x7100d4447c, 0x7100f92f04, 0x7100d451b0, 0), EnumArray=(0x7100877edc, 0, 0, 0),
    Vector3=(0x71010bcac0, 0, 0x7100decdec, 0x7101990fd8), Vector3Array=(0, 0, 0, 0x7101991050), String64=(0x7100e41aa0, 0x710164a364, 0x7100fcd7d8, 0), String64Array=(0, 0x7101a8917c, 0, 0),
    UInt=(0x7101068290, 0, 0x710110a95c, 0), UIntArray=(0x71019da89c, 0, 0, 0), UInt64=(0x710110f380, 0, 0x7101b597d4, 0), Bool64bitKey=(0x71013f3300, 0, 0x71015b6e38, 0),
    Vector2=(0, 0, 0x710199d728, 0), String32=(0x71012f1ed4, 0, 0x7100a13d58, 0))
SET_ARRAY = dict(IntArray=0x710080f188, FloatArray=0x7100b9660c, Vector3Array=0x7100decf20, BoolArray=0x71007abb6c, EnumArray=0x710080fa74, String64Array=0x7100b65f48, UIntArray=0x710080ff30)        # of the store
# Of the store as well. These kinds have no function of the manager, or only one for structs. The last ones put the value into the queue without looking for the flag.
ONE['Vector2Array'] = (0, 0, 0x710199d728, 0)                                     # setVector2 of the symbol list looks among the arrays first, with an index
SET_ARRAY |= dict(Vector2Array=0x7102421764, UInt64Array=0x7102427248, BinaryArray=0x71024257ec, WString16Array=0x7102427cc0, Binary=0x7102425774); PUSH = dict(String16=0x7100d262f0, WString16=0x7100bb2d70)
ONE |= {t: (0, 0, 0, 0) for t in ('String16', 'Binary', 'BinaryArray', 'UInt64Array', 'WString16', 'WString16Array')}
GET_OF_STORE = dict(UInt64Array=0x710110f4d0, Binary=0x71024251ac, BinaryArray=0x7102425224, WString16=0x710119944c, WString16Array=0x7102427804)
IN_MEMORY = dict(Vector2=0x20, String16=0x38, Vector2Array=0x30, Vector3Array=0x30)                         # no function reads these: the place of the value, or of the pointer to all values, in the flag
HALT, WAITING = 0x7100b747c0, 0x20                                                             # sead::system::Halt; GameDataStoreBase::getChangeRequestValue
GET_STRUCT, GET_STRUCT_INDEX, GET_MEMBER, GET_MEMBER_INDEX = 0x7100ddbb04, 0x7100cbae34, 0x710080e6c4, 0x7100942fe8
IN_STRUCT = dict(Bool=(0x7100ba7238, 0x71007ab63c), Int=(0x7100882864, 0x710080eb0c), Enum=(0x7100bad788, 0x710080f2f0), UInt=(0x7100e5d638, 0x710080e7f4), Vector3=(0x7100bdf940, 0x71009f2534), String64=(0x7100d44600, 0x7100c12e4c), UInt64=(0x71011d83ec, 0x710080fbe0),
                 WString16=(0x71011d84e8, 0x7100bb2b54), Vector2=(0, 0x710199d7a0), Float=(0x7100a5dc84, 0x710080f584), String16=(0x7101aeef74, 0x7100d260cc), Binary=(0x7101750758, 0x71016d6168))
ADD_IN_STRUCT = dict(Int=0x71015d6930, Float=0x7101990210)
BOOLS_IN_STRUCT = 0x7100f27028, 0x71015b07fc
ITER, KEYED = 0x7100dd5a20, 0x710075aa4c                                                 # byaml::ByamlIter: constructor, tryGetIterByKey
CHANGED = dict(Int=(0x71019e2648, 0x71019e275c), Enum=(0x71019e2314, 0x71019e2428)); CHANGED_IN_STRUCT = 0x7100ebaf2c
GET_EXP, GET_EXP_DIRECT = 0x71008773c8, 0x71007d72c8
def other(t, k):
    """The kind with "Array" for one without it and the other way round, if the exe has that function (number k in ONE) for it: these look among both kinds of flags."""
    o = t[:-5] if t.endswith('Array') else t + 'Array'; return o if o != 'Vector2' and ONE.get(o, (0, 0, 0, 0))[k] else None
KINDS = ['Bool', 'BoolArray', 'Int', 'IntArray', 'Float', 'FloatArray', 'Enum', 'EnumArray', 'Vector3', 'Vector3Array', 'String64', 'String64Array', 'UInt', 'UIntArray', 'UInt64',
         'Vector2', 'Vector2Array', 'String16', 'String32', 'Binary', 'BinaryArray', 'UInt64Array', 'WString16', 'WString16Array', 'Bool64bitKey']
TEXTS = ['', 'a', 'Weapon_Sword_001', 'Npc_Zelda', 'x' * 63, 'y' * 64, 'z' * 90, 'x' * 15, 'y' * 16, 'x' * 31, 'y' * 32, '\u00e9' * 40]
BYTES = [b'', b'\0', b'abc', b'abd', b'abcd', bytes(range(100))]
FLOATS = [0.0, -0.0, 1.0, -1.5, 100.25, 1e-8, 3e38, float('nan'), 1e-39, -3e-39, 1.5e-38, -1.4e-38, 1.0000001]

class Script:
    def __init__(s, seed): s.x = seed & 0xffffffff
    def next(s, n): s.x = (s.x * 1664525 + 1013904223) & 0xffffffff; return (s.x >> 8) % n

class GameData(P.Exe):
    def __init__(s, data, room=4096, notes=None):
        super().__init__(); s.register(); u = s.u
        s.mgr = s.alloc(0xd40); s.call(CONSTRUCT, s.mgr); s.w(s.mgr + 0xce0, s.put(struct.pack('<Q', s.put(struct.pack('<16Q', *[s.callback] * 16)))))     # the thread that saves: only asked for its priority
        s.file = s.put(data + bytes(16))
        arg = bytearray(0x12c); struct.pack_into('<33i', arg, 0, *[room] * 33); struct.pack_into('<33i', arg, 0x84, *[4096] * 33); arg[0x108:0x12c] = b'\1' * 0x24
        if notes: struct.pack_into('<33i', arg, 0x84, *notes[0]); arg[0x108:0x108 + 33] = bytes(notes[1])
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
        o = dict(BoolArray=0x20, IntArray=0x20, FloatArray=0x20, EnumArray=0x20, UIntArray=0x20, Vector3Array=0x28, String64Array=0x70, Vector2Array=0x28, BinaryArray=0x20, UInt64Array=0x28, WString16Array=0x50).get(t); return s.i(a + o) if o else 1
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
        if t == 'Vector2': return ' '.join(map(bits, r(8, '2I')))
        if t == 'Binary': at, n, room = r(20, 'Qi4xi'); return '%s of %d' % (bytes(s.u.mem_read(at, n)).hex() if n else '', room)
        if t == 'WString16':
            a = s.q(a); b = b''
            while b[-2:] != b'\0\0' or len(b) & 1: b += bytes(s.u.mem_read(a + len(b), 2))
            return '"%s"' % b[:-2].decode('utf-16-le', 'replace')
        return '"%s"' % s.cstr(s.q(a))
    def value(s, t, r, choices=()):
        """A new value: (what it is in Python, how the exe takes it)."""
        t = t.replace('Array', '')
        if t in ('Bool', 'Bool64bitKey'): return r.next(2)
        if t == 'Int': return (r.next(5) - 2 if r.next(3) else [2147483647, -2147483648, 1000000][r.next(3)]) & 0xffffffff
        if t == 'UInt': return r.next(5) if r.next(3) else [0xffffffff, 1000000][r.next(2)]
        if t == 'UInt64': return r.next(5) | r.next(3) << 40
        if t == 'Enum': return choices[r.next(len(choices))] if choices and r.next(6) else 0x1234567
        if t == 'Float': return FLOATS[r.next(13)]
        if t == 'Vector3': return s.put(struct.pack('<3f', *[FLOATS[r.next(13)] for _ in range(3)]))
        if t == 'Vector2': return s.put(struct.pack('<2f', *[FLOATS[r.next(13)] for _ in range(2)]))
        if t == 'Binary': b = BYTES[r.next(6)]; return s.put(struct.pack('<Qi', s.put(b + bytes(8)), len(b)))
        if t == 'WString16': return s.put(struct.pack('<Q', s.put(TEXTS[r.next(len(TEXTS))].encode('utf-16-le') + b'\0' * 16)))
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
                v = s.value(t, r, c); o = other(t, 3 if add else 2) if r.next(4) == 0 else None
                if o:                                                                              # with the function for the other kind
                    if 'Array' in o: i = r.next(3) - 1
                    f = ONE[o][3 if add else 2]; ok = s.fcall(f, v, m, h, i & 0xffffffff) if 'Float' in t else s.call(f, m, v, h, i & 0xffffffff)
                    out.append('%s %s as %s %x %d %s' % ('add' if add else 'set', t, o, h, i, ok & 1 if 'Array' in o else '')); continue
                if t in ('Float', 'FloatArray'): ok = s.fcall(add or (ONE[t][2] or SET_ARRAY[t]), v, m if add or ONE[t][2] else m + base(t), h, i)
                elif t in PUSH: s.call(PUSH[t], m + base(t), s.put(struct.pack('<QQ', s.q(v), h)))
                elif t in SET_ARRAY and not add: ok = s.call(SET_ARRAY[t], m + base(t), v, h, i)
                else: ok = s.call(add or ONE[t][2], m, v, h, i)
                out.append('%s %s %x %d %s' % ('add' if add else 'set', t, h, i, ok & 1 if 'Array' in t else ''))       # the others answer nothing
            elif what < 8:                                                                         # get
                t, h, a = pool[r.next(len(pool))]; n = s.count(t, a); i = r.next(n + 2) - 1 if 'Array' in t else 0; direct = r.next(2); o = other(t, direct) if r.next(4) == 0 else None
                if o:
                    if 'Array' in o: i = r.next(3) - 1
                    out.append('get%s %s as %s %x %d %s' % (['', 'Direct'][direct], t, o, h, i, s.got(t, s.call(ONE[o][direct], m, s.o, h, i & 0xffffffff)))); continue
                if t in GET_OF_STORE or t in IN_MEMORY:
                    if direct: continue
                    if t in GET_OF_STORE: v = s.got(t, s.call(GET_OF_STORE[t], m + base(t), s.o, h, i & 0xffffffff))
                    elif 'Array' in t: v = s.shown(t, s.q(a + IN_MEMORY[t]) + (8 if t == 'Vector2Array' else 12) * i) if 0 <= i < n else '-'
                    else: v = s.shown(t, a + IN_MEMORY[t])
                    out.append('get %s %x %d %s' % (t, h, i, v)); continue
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
                    if r.next(2) or k == 'Vector2':
                        v = s.value(t, r, s.choices(t, a) if k == 'Enum' else ()); add = k in ADD_IN_STRUCT and r.next(3) == 0; f = ADD_IN_STRUCT[k] if add else IN_STRUCT[k][1]; line += [' set', ' add'][add]
                        if k == 'Float': s.fcall(f, v, m, hd, name)
                        elif k == 'Binary': s.call(f, m, s.q(v), s.i(v + 8), hd, name)
                        else: s.call(f, m, v, hd, name)
                    elif k == 'Binary': buf, z = s.alloc(0x40000), s.alloc(8); line += ' get %s' % (bytes(s.u.mem_read(buf, s.i(z))).hex() if s.call(IN_STRUCT[k][0], m, buf, 0x40000, z, hd, name) & 1 else '-')
                    else: line += ' get %s' % s.got(k, s.call(IN_STRUCT[k][0], m, s.o, hd, name))
                    break
                out.append(line)
            elif what == 15 and r.next(2):                                                         # what waits for the next calc
                t, h, a = pool[r.next(len(pool))]
                if t == 'Bool64bitKey': continue
                i = r.next(s.count(t, a) + 2) - 1 if 'Array' in t else 0; b = m + base(t); out.append('waiting %s %x %d %s' % (t, h, i, s.got(t, s.vcall(b, WAITING, s.o, h, i & 0xffffffff))))
            elif what == 14 and r.next(3) == 0: v = r.next(10); s.u.mem_write(m + 0xcb8, struct.pack('<I', s.u32(m + 0xcb8) | 1 << v)); out.append('reset %d' % v)
            else:
                s.call(CALC, m); out.append('calc ' + s.changes())
                for t, h, a in pool:
                    f = CHANGED.get(t.replace('Array', ''))
                    if f: out.append('changed %s %x %s' % (t, h, ' '.join(str(x & 1) for x in (s.call(f[0], m, h), *(s.call(f[1], m, h, i) for i in (0, 1, 0xffffffff))))))
                for h, a in structs:
                    for i in range(min(s.i(a + 0x18), 3)):
                        if not s.call(GET_STRUCT_INDEX, m, s.h, h, i) & 1: continue
                        st = s.q(s.h); cap = s.i(st + 0x14); raw = struct.unpack('<%dI' % (2 * cap), s.u.mem_read(s.q(st + 8), 8 * cap))
                        for name, flag in sorted((raw[2 * k], raw[2 * k + 1]) for k in range(cap) if raw[2 * k]):
                            if flag in s.where['Int'] or flag in s.where['IntArray']: out.append('changed %x %d %x %d' % (h, i, name, s.call(CHANGED_IN_STRUCT, m, s.h, name) & 1))
        s.call(CALC, m); out.append('calc ' + s.changes()); s.w(s.heap + 0x40, top)
        return out

    def starts(s):
        """The start values of all arrays."""
        out = []; m = s.mgr
        for t in KINDS:
            if 'Array' not in t: continue
            for h, a in s.flags[t]:
                v = []
                for i in range(s.count(t, a)):
                    if t in IN_MEMORY: v.append(s.shown(t, s.q(a + IN_MEMORY[t]) + (8 if t == 'Vector2Array' else 12) * i))
                    elif t in GET_OF_STORE: v.append(s.got(t, s.call(GET_OF_STORE[t], m + base(t), s.o, h, i)))
                    else: v.append(s.got(t, s.call(ONE[t][0] or ONE[t][1], m, s.o, h, i)))
                out.append('start %s %x %s' % (t, h, ', '.join(v)))
        return out
    def full(s):
        """How many new values each kind takes until the game stops."""
        out = []; stopped = []; hook = s.u.hook_add(UC_HOOK_CODE, lambda u, *_: (stopped.append(1), u.reg_write(UC_ARM64_REG_PC, P.RET), u.emu_stop()), begin=HALT, end=HALT)
        for t in KINDS:
            if t in PUSH or t in STORE and s.i(s.mgr + base(t) + 0x28) > 100: continue
            h, a = s.flags[t][0]; r = Script(1); stopped.clear(); n = 0
            while True:
                v = s.value(t, r, ()); m = s.mgr
                if t in ('Float', 'FloatArray'): s.fcall(ONE[t][2] or SET_ARRAY[t], v, m if ONE[t][2] else m + base(t), h, 0)
                elif t in SET_ARRAY: s.call(SET_ARRAY[t], m + base(t), v, h, 0)
                else: s.call(ONE[t][2], m, v, h, 0)
                if stopped: break
                n += 1
            out.append('full %s %d' % (t, n))
        s.u.hook_del(hook); return out
    def rooms(s): return ['room %s %d' % (t, s.i(s.mgr + base(t) + 0x28)) for t in STORE if s.i(s.mgr + base(t) + 8)]

def made(seed, kinds=None, meta=None):
    """A small list with what the game's own does not have: every step of the expressions, expressions that are broken, arrays in the structs of an array, start values of all kinds, two flags with one hash."""
    kinds = kinds or KINDS[:-1]; r = random.Random(seed); U = lambda v: (0xd3, v & 0xffffffff); I = lambda v: (0xd1, v & 0xffffffff); L = lambda v: (0xd5, struct.pack('<Q', v)); F = lambda v: (0xd2, struct.unpack('<I', struct.pack('<f', v))[0]); data = {}; H = {}; used = {}
    hashes = lambda: r.choice([r.getrandbits(32) | 1, r.randrange(1, 40)]); names = ['', 'a', 'Npc_Zelda', 'x' * 15, 'y' * 16, 'x' * 40, 'z' * 63, 'z' * 64, '\u00e9' * 9]; words = [r.getrandbits(32) | 1 for _ in range(6)]
    value = dict(Bool=lambda: r.random() < .5, Int=lambda: I(r.choice([0, 1, -1, 5, 2147483647])), Float=lambda: F(r.choice([0, 1, -1.5, 1e-39])), Enum=lambda: U(r.choice(words)), UInt=lambda: U(r.choice([0, 1, 7, 0xffffffff])), UInt64=lambda: L(r.choice([0, 1, 1 << 40])),
                 Vector2=lambda: dict(x=F(r.choice([0, 1])), y=F(r.choice([0, -2]))), Vector3=lambda: dict(x=F(r.choice([0, 1])), y=F(r.choice([0, -2])), z=F(3)), String16=lambda: r.choice(names), String32=lambda: r.choice(names), String64=lambda: r.choice(names), WString16=lambda: r.choice(names))
    for t, like in (('WString32', 'WString16'), ('WString64', 'WString16')): value[t] = value[like]
    value['Int64'] = lambda: (0xd4, struct.pack('<q', r.choice([0, 1, -5, 1 << 40])))
    def flag(t):
        while True:
            twin = t[:-5] if t.endswith('Array') else t; h = r.choice(H[t]) if H.get(t) and r.random() < .05 else r.choice(H[twin]) if H.get(twin) and r.random() < .3 else hashes()
            if used.get(h, t) == t or r.random() < .7 and t == used[h] + 'Array': break
        H.setdefault(t, []).append(h); used.setdefault(h, t); return dict(Hash=U(h), ResetTypeValue=I(r.choice([0, 1, 0x10, 0x11, 0x150, 0x3ff])), SaveFileIndex=I(r.choice([-1, 0, 1])))
    for t in kinds:
        one = t.replace('Array', ''); data[t] = l = []
        for _ in range(r.randrange(1, 5)):
            f = flag(t); l.append(f)
            if one == 'Enum': c = words[:r.randrange(1, 6)]; f['Values'] = [L(w) for w in c]; f['RawValues'] = ['w%d' % k for k in range(len(c))]
            if one == 'Binary': f['DefaultValue'] = U(r.choice([128, 200])); f.update(dict(ArraySize=U(r.randrange(1, 7)), OriginalSize=U(1)) if 'Array' in t else {}); continue
            if 'Array' not in t: f['DefaultValue'] = value[one](); continue
            f['OriginalSize'] = U(r.choice([1, 1, 2, 3])); n = r.randrange(1, 13)
            if one == 'Enum': f['DefaultValue'] = value[one](); f['Size'] = U(n)
            elif one == 'UInt': f['DefaultValue'] = [(0xd4, struct.pack('<q', r.choice([0, 1, 9]))) for _ in range(n)]
            else: f['DefaultValue'] = [value[one]() for _ in range(n)]
    data['Bool64bitKey'] = [dict(flag('Bool64bitKey'), Hash=L(r.getrandbits(50) | 1), ExtraByte=I(0)) for _ in range(5)]; data['Bool64bitKey'].sort(key=lambda f: struct.unpack('<Q', f['Hash'][1])[0])          # sorted, as in the game's list
    hs = r.sample(range(1, 1 << 32), 6); data['Struct'] = []
    for k, h in enumerate(hs):
        m = []
        for _ in range(r.randrange(1, 9)): m.append(dict(Hash=U(hashes()), Value=U(r.choice(hs[k + 1:]) if k < 5 and r.random() < .3 else r.choice(H[r.choice(kinds)]) if r.random() < .95 else 77)))
        data['Struct'].append(dict(Hash=U(h), ResetTypeValue=I(0), SaveFileIndex=I(-1), DefaultValue=m, **(dict(Size=U(r.randrange(1, 5))) if r.random() < .6 else {})))
    es = r.sample(range(1, 1 << 32), 12); data['BoolExp'] = []
    for k, h in enumerate(es):
        steps = []; depth = 0; long = r.random() < .05
        for _ in range(r.randrange(31, 36) if long else r.choice([1, 2, 3, 5, 9, 40] if r.random() < .3 else [3, 5, 7])):
            op = r.choice([0, 8]) if long else r.choice([3, 4]) if depth > 1 and r.random() < .5 else r.choice([0, 8, 1, 9, 11, 12, 13, 14, 5, 10] if r.random() < .93 else [2, 3, 4, 5, 6, 7, 15]); x = lambda ts: r.choice(H[r.choice(ts)]) if r.random() < .93 else 77
            if op in (3, 4, 5): steps.append([L(op)]); depth -= op != 5
            elif op in (0, 8): steps.append([L(op), L(x(['Bool', 'BoolArray']))] + [L(r.randrange(8))] * (op == 8)); depth += 1
            elif op == 10: steps.append([L(op), L(r.choice(es[k + 1:] or [77]))]); depth += 1
            elif op in (1, 9, 11, 12, 13, 14):
                i = r.randrange(8) if op != 9 and r.random() < .7 else 0; steps.append([L(op), L(r.choice(H['EnumArray']) if op > 12 and i else x(['Enum', 'EnumArray']))] + [L(i or (r.randrange(8) if op == 9 else 0))] * (op in (9, 13, 14))); depth += 1
                if r.random() < .95: steps.append([L(2), L(r.choice(words))])
            else: steps.append([L(op), L(5)])
        while depth > 1 and r.random() < .95: steps.append([L(r.choice([3, 4]))]); depth -= 1
        data['BoolExp'].append(dict(Hash=U(h), ResetTypeValue=I(0), SaveFileIndex=I(-1), Values=steps))
    return P.byml(dict(Data=data, MetaData=meta(U) if meta else dict(a=I(0))))[0], H

def bits(v): return '7fc00000' if v & 0x7fffffff > 0x7f800000 else '%08x' % v
def index(e): e.where = {t: {h: k for k, (h, a) in enumerate(l) if h} for t, l in e.flags.items()}; e.where['Struct'] = {h: k for k, (h, a) in enumerate(e.structs) if h}
def main():
    prefix, file, output = sys.argv[1:4]; count = int(sys.argv[4]) if len(sys.argv) > 4 else 1500; first = int(sys.argv[5]) if len(sys.argv) > 5 else 1; lists = int(sys.argv[6]) if len(sys.argv) > 6 else 150
    P.load_image(prefix); t0 = time.time(); e = GameData(open(file, 'rb').read())
    index(e)
    print('read in %.0f s' % (time.time() - t0), {t: len(l) for t, l in e.flags.items()}, len(e.structs), len(e.exps), flush=True)
    with gzip.open(output, 'wt', encoding='utf8', newline='\n') as f:
        for k in range(count):
            f.write('case %d\n' % (first + k)); f.write(''.join(l + '\n' for l in e.case(first + k)))
            if k % 100 == 99: print(k + 1, '%.0f s' % (time.time() - t0), flush=True)
        bad = 0
        for k in range(lists):
            data, names = made(first + k); lines = ['list ' + base64.b64encode(data).decode()]
            try:
                e = GameData(data); index(e)
                for t, l in names.items():                                                         # a second flag with one hash is not in the map; asking for it gives the first
                    if t != 'Bool64bitKey': at = dict(x for x in e.flags[t] if x[0]); e.flags[t] = [(h, at[h]) for h in l]
                lines += ['case starts'] + e.starts()
                for c in range(12): lines += ['case %d' % (first + c)] + e.case(first + c)
            except Exception as x: bad += 1; print('list %d left out: %s' % (first + k, str(x)[:150]), flush=True); continue
            f.write(''.join(l + '\n' for l in lines))
        f.write('list\n')
        for room in (3, -1):
            top = GameData(open(file, 'rb').read(), room); f.write('case rooms %d\n' % room); f.write(''.join(l + '\n' for l in top.rooms() + top.full()))
    print('done', '%.0f s' % (time.time() - t0), e.unknown)

if __name__ == '__main__': main()
