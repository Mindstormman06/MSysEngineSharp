# Runs the AI runner of the TotK 1.2.1 exe itself (ai::ControllerBase, Context, Element, Blackboard, the nodes without a name and the
# expressions) under Unicorn on real .ainb files, and writes down what it does.
#
# What is real: reading the files (ai::Extractor), making nodes and blackboards, commands, transitions, queries, module callers, all
# nodes without a name, expressions and their functions. What stands in: the nodes with a name (classes of the game, thousands of them)
# and the attachments. They read all their inputs and properties with the exe's own functions and write down what they get; what they
# answer, which child they choose and what they put into their outputs comes from a row of numbers (Script) that starts from the seed
# of the case. MSysEngineSharp.Verify has the same stand-ins, so both sides can be compared line by line.
# Needs: pip install unicorn, and MSysROMSharp next to this library.
import sys, os, struct, math
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema'))
import ppexe as P
from ppexe import *
import sdkmath

EXTRACT, LOAD_MODULES = 0x71009b6908, 0x71007a5cc4                                      # ai::Extractor
CONSTRUCT, INITIALIZE, CALC = 0x710244ff0c, 0x7100778a14, 0x71007ddcc8                  # engine::ai::ControllerBase: constructor, (ai::) initialize, calcImpl_
SET_COMMAND, LEAVE_ALL, GET_RESULT, ALL_FINISHED = 0x71007a5f58, 0x7100c1d65c, 0x7100c6f044, 0x71022cc3d4
SET_CHILD = 0x710093d138
PROPERTY = 0x710076dd60, 0x710076e110, 0x7100805190, 0x71007bbff8, 0x7100f69420         # ai::Element::parseProperty: int, bool, float, string, vector
INPUT    = 0x7100788b1c, 0x71007a6c48, 0x71007e1170, 0x7100789514, 0x7100808218, 0x7100801b18
OUTPUT   = 0x71007c63d8, 0x7100752134, 0x71007c6130, 0x71007c6670, 0x710078aef8, 0x710078aca8
ATTACHMENT = 0x7100dfa6ec, 0x7100dfaccc, 0x7100df7dc0, 0x7100dfa450, 0x7100dfa9a4       # ai::Attachment::parseProperty
SET_KEY = 0x71022cd95c, 0x71022cdb2c, 0x71022cda44, 0x71022cd874, 0x71022cdc18          # ai::Blackboard::set...ByKey
NODE_TABLE, UPDATE_ACTIVE_NODE = 0x71045d8720, 0x71007d3400                             # methods of Element_Fork, which has the fewest of its own
ATTACHMENT_TABLE = 0x71043f2040                                                          # methods of HorseSlipBehavior
CREATOR, MODULE_HOLDER = 0x71045d94f0, 0x71045ff538
AI_MGR, EXPRESSION_MGR, RANDOM = 0x7104630300, 0x710463e700, 0x710462dec8
EXPRESSION_INIT, EXPRESSION_ACTOR, EXPRESSION_AS = 0x7100faadfc, 0x71010c52ec, 0x7100f5c7b4
TRAP, AREA = 0x7600000000, 0x7700000000
RETURN = code(0xd65f03c0)
PSIZE, ISIZE, OSIZE = [12, 12, 12, 12, 20, 12], [16, 16, 16, 16, 24, 20], [4, 4, 4, 4, 4, 8]
VALUE_SIZE = [4, 1, 4, 8, 12, 8]

class Script:
    """The row of numbers that the stand-ins take their answers from."""
    def __init__(s, seed): s.x = seed & 0xffffffff
    def next(s, n): s.x = (s.x * 1664525 + 1013904223) & 0xffffffff; return (s.x >> 8) % n
    def value(s, t, strings, limits=()):
        if t == 0: return s.next(6) - 1 if s.next(4) else s.next(200) - 100
        if t == 1: return s.next(2)
        if t == 2: return limits[s.next(len(limits))] if limits and s.next(3) == 0 else (s.next(401) - 200) / 8.0
        if t == 3: return strings[s.next(len(strings))] if strings else ''
        if t == 4: return [(s.next(401) - 200) / 8.0 for _ in range(3)]
        return s.next(3)

def num(v): return '7fc00000' if v & 0x7fffffff > 0x7f800000 else '%08x' % v      # not a number: always written the same
def text(v, t): return str(v if t != 0 else struct.unpack('<i', struct.pack('<I', v & 0xffffffff))[0]) if t in (0, 1, 5) else num(v) if t == 2 else '"%s"' % v if t == 3 else ' '.join(num(x) for x in v)
def bits(f): return struct.unpack('<I', struct.pack('<f', f))[0]
def name_of(d): h = struct.unpack_from('<10i', d); o = h[9] + h[2]; return d[o:d.index(b'\0', o)].decode('utf8')

class File:
    def __init__(s, d):
        s.d = d; s.h = h = struct.unpack_from('<29i', d); s.nodes = 0x74 + 0x18 * h[3]; s.count = h[4]; s.name = name_of(d)
        s.props = struct.unpack_from('<6i', d, h[11]); s.io = struct.unpack_from('<12i', d, h[13]); s.commands = [s.str(s.i(0x74 + 0x18 * k)) for k in range(h[3])]
    def i(s, o): return struct.unpack_from('<i', s.d, o)[0]
    def str(s, o): o += s.h[9]; return s.d[o:s.d.index(b'\0', o)].decode('utf8')
    def is_module(s, name): return any(s.i(n + 8) == name and s.d[n + 6] & 2 for n in range(s.nodes, s.nodes + 0x3c * s.count, 0x3c))
    def modules(s):
        o = s.h[0x5c // 4]
        return [(s.str(s.i(o + 4 + 12 * k)), s.str(s.i(o + 8 + 12 * k)), s.i(o + 12 + 12 * k)) for k in range(s.i(o))] if o else []
    def limits(s):
        """The numbers at which the F32Selectors of the file change."""
        out = []
        for k in range(s.count):
            n = s.nodes + 0x3c * k
            if struct.unpack_from('<H', s.d, n)[0] != 4: continue
            p = s.i(n + 0x14); c, f = s.d[p + 0x94], s.d[p + 0x95]
            for j in range(c - 1): l = s.i(p + 0xa4 + 4 * (f + j)); out += [struct.unpack_from('<f', s.d, l + at + 4)[0] for at in (8, 0x10) if s.i(l + at) >= 0]
        return out
    def strings(s):
        """What the StringSelectors of the file compare with."""
        out = []
        for k in range(s.count):
            n = s.nodes + 0x3c * k
            if struct.unpack_from('<H', s.d, n)[0] != 5: continue
            p = s.i(n + 0x14); c, f = s.d[p + 0x94], s.d[p + 0x95]
            for j in range(c - 1):
                l = s.i(p + 0xa4 + 4 * (f + j))
                if s.i(l + 8) >= 0: out.append(s.str(s.i(l + 0xc)))
        return out
    def params(s, base, tables, sizes, types, step, first):
        """(type, name offset, entry) of the parameters that a node or attachment lists at base."""
        out = []
        for t in types:
            a, c = struct.unpack_from('<2i', s.d, base + step * t + first)
            for j in range(a, a + c): q = tables[t] + j * sizes[t]; out.append((t, s.i(q) & 0x7fffffff, q))
        return out

class RunnerExe(P.Exe):
    def __init__(s):
        super().__init__(); u = s.u; s.log = []; s.register(); sdkmath.use(s)
        u.mem_map(TRAP, 0x10000); u.mem_write(TRAP, RETURN * 0x4000); u.mem_map(AREA, 0x4000000); u.hook_add(UC_HOOK_CODE, s._trap, begin=TRAP, end=TRAP + 0xffff); s.area = AREA; s.traps = {}
        nothing, zero = s.keep(RETURN), s.keep(code(0xd2800000, 0xd65f03c0))
        # the manager: node classes, flags (bit 1 replacements, bit 2 the left root nodes), a thread's own value for changes
        table = s.keep(struct.pack('<9Q', *[s.pq(CREATOR + 8 * k) for k in range(9)])); m = s.keep(bytes(0x100)); s.w(m + 8, s.keep(struct.pack('<Q', table)))
        u.mem_write(m + 0x3c, b'\6'); s.w(s.q(AI_MGR), m)
        # expressions: the exe registers its functions itself
        e = s.keep(bytes(0x40)); s.w(s.q(EXPRESSION_MGR), e); s.call(EXPRESSION_INIT, e, s.keep(struct.pack('<QQ', s.heap, 0x200)))
        s.call(EXPRESSION_ACTOR, e); s.call(EXPRESSION_AS, e); s.expressions = e
        s.random = s.keep(bytes(0x20)); s.w(s.q(RANDOM), s.random)
        # classes with a name
        enter = s.thunk(s.trap(s._enter)); update = s.thunk(s.trap(s._update)); t = [s.pq(NODE_TABLE + 8 * k) for k in range(0x22)]
        for o, a in {0x10: nothing, 0x18: nothing, 0x78: s.trap(s._result), 0x80: UPDATE_ACTIVE_NODE, 0x88: zero, 0x90: zero, 0xc0: s.parser(s.trap(s._parse)), 0xc8: enter, 0xd0: update, 0xd8: s.trap(s._leave), 0x100: zero, 0x108: zero}.items(): t[o // 8] = a
        s.node_table = s.keep(struct.pack('<%dQ' % len(t), *t))
        s.creator = s.keep(struct.pack('<Q', s.keep(struct.pack('<9Q', nothing, nothing, zero, s.trap(s._create), zero, s.trap(s._attach), zero, zero, zero))))
        t = [s.pq(ATTACHMENT_TABLE + 8 * k) for k in range(12)]
        for o, a in {0x30: nothing, 0x38: s.parser(s.trap(s._parse_attachment)), 0x40: s.trap(lambda: s.attached('enter')), 0x48: s.trap(lambda: s.attached('update')), 0x50: s.trap(lambda: s.attached('leave')), 0x58: nothing}.items(): t[o // 8] = a
        s.attachment_table = s.keep(struct.pack('<12Q', *t))
        arg = s.keep(struct.pack('<2Q', s.trap(lambda: s.ret(s.files[s.x(1) & 0xffffffff][1])), zero)); s.create_arg = arg
        # values that several AIs share: what the actor's or the scene's accessor finds. It is asked by kind (string, int, float, bool, vector, pointer); a text that it does not have is asked for once more
        nil = s.trap(lambda: s.ret(0)); t = [nil] * 32
        for o, k in {0x20: 3, 0x40: 0, 0x48: 2, 0x50: 1, 0x58: 4, 0x60: 5}.items(): t[o // 8] = s.trap(lambda k=k: s._shared(k))
        t[0x28 // 8] = s.trap(lambda: s.ret(s.text(''))); s.accessor = s.keep(struct.pack('<Q', s.keep(struct.pack('<32Q', *t))) + bytes(0x40))
        s.itself = s.trap(lambda: s.ret(s.x(0)))
        s.top = s.q(s.heap + 0x40)
    # --- small helpers
    def pq(s, a): return s.q(a)
    def keep(s, d): a = s.area; s.area = a + len(d) + 23 & ~15; s.u.mem_write(a, bytes(d)); return a
    def x(s, i): return s.u.reg_read(X[i])
    def ret(s, v): s.u.reg_write(X[0], v & 0xffffffffffffffff)
    def trap(s, f): a = TRAP + 16 * (len(s.traps) + 1); s.traps[a] = f; return a
    def _trap(s, u, a, z, ud):
        f = s.traps.get(a)
        if f: f()
    def thunk(s, trap):
        """node, arg: asks the stand-in, which returns the child to choose or -1, and chooses it with the exe's setChildNode."""
        return s.keep(code(0xa9be7bfd, 0xf9000bf3, 0xaa0003f3, *s.load(9, trap), 0xd63f0120, 0x3100041f, 0x54000100, 0x2a0003e1, 0xaa1303e0, 0x52800002, *s.load(9, SET_CHILD), 0xd63f0120, 0xf9400bf3, 0xa8c27bfd, 0xd65f03c0))
    def load(s, r, v): return 0xd2800000 | (v & 0xffff) << 5 | r, 0xf2a00000 | (v >> 16 & 0xffff) << 5 | r, 0xf2c00000 | (v >> 32 & 0xffff) << 5 | r
    def parser(s, trap):
        """object: gets a list of calls from the stand-in and makes them: count, then {function, x1..x7} each."""
        return s.keep(code(0xa9bd7bfd, 0xa90153f3, 0xf90013f5, 0xaa0003f5, *s.load(9, trap), 0xd63f0120, 0xaa0003f3, 0xf9400274, 0x91002273, 0xb4000174, 0xaa1503e0, 0xf9400269, 0xa9408a61, 0xa9419263, 0xa9429a65,
                           0xf9401e67, 0xd63f0120, 0x91010273, 0xd1000694, 0x17fffff6, 0xf94013f5, 0xa94153f3, 0xa8c37bfd, 0xd65f03c0))
    def calls(s, l): return s.keep(struct.pack('<Q', len(l)) + b''.join(struct.pack('<8Q', *c, *[0] * (8 - len(c))) for c in l))
    # --- stand-ins
    def file_of(s, context): r = s.q(context + 0x10); return next(f for f, x in s.files if x == r)
    def label(s, node): c = s.q(node + 8); return '%d.%d' % (s.u.mem_read(c + 0xdc, 2)[0] | s.u.mem_read(c + 0xdd, 1)[0] << 8, struct.unpack('<H', s.u.mem_read(node + 0x1c, 2))[0])
    def _create(s):
        """creator, {heap, debug heap, context, name, hash, categories}: a node with a name. Module callers are asked for here too; the exe makes them itself."""
        a = s.x(1); context, name = s.q(a + 0x10), s.q(a + 0x18); f = s.file_of(context); base = s.q(s.q(context + 0x10) + 0x10)
        if f.is_module(name - base - f.h[9]): s.ret(0); return
        node = s.keep(bytes(0x60)); s.w(node, s.node_table); s.u.mem_write(node + 0x1e, b'\xff'); s.ret(node)
    def _parse(s):
        """node: the calls that read all its parameters. This comes again for nodes with expressions when a module gets the blackboard of its caller."""
        node = s.x(0); context = s.q(node + 8); f = s.file_of(context); base = s.q(s.q(context + 0x10) + 0x10); index = struct.unpack('<H', s.u.mem_read(node + 0x1c, 2))[0]
        o = f.nodes + 0x3c * index; p = f.i(o + 0x14); slots = []; l = []
        def slot(kind, t, n): q = s.keep(bytes(0x20)); slots.append((kind, t, f.str(n), q)); return q
        nm = lambda n: s.keep(struct.pack('<2Q', base + f.h[9] + n, 0))
        for t, n, q in f.params(p, f.props, PSIZE, range(5), 8, 0): l.append((PROPERTY[t], nm(n), slot('p', t, n), 1, 0))
        for t, n, q in f.params(p + 0x30, f.io[0::2], ISIZE, range(6), 16, 0):
            if struct.unpack_from('<h', f.d, q + (8 if t == 5 else 4))[0] <= -100: continue
            l.append((INPUT[t], nm(n), slot('i', t, n), 1, 0, 0))
        for t, n, q in f.params(p + 0x30, f.io[1::2], OSIZE, range(6), 16, 8): l.append((OUTPUT[t], nm(n), slot('o', t, n), 0, 0))
        s.nodes[node] = [f.str(f.i(o + 8)), slots, f.d[p + 0x94], s.nodes.get(node, [0] * 4)[3]]; s.ret(s.calls(l))
    def _attach(s):
        """creator, the same argument: an attachment. They are asked for in order."""
        context = s.q(s.x(1) + 0x10); k = s.made.get(context, 0); s.made[context] = k + 1; o = s.keep(bytes(0x60)); s.w(o, s.attachment_table); s.nodes[o] = ['', [], k]; s.ret(o)
    def _parse_attachment(s):
        o = s.x(0); context = s.q(o + 8); k = s.nodes[o][2]; f = s.file_of(context); base = s.q(s.q(context + 0x10) + 0x10); q = f.h[15] + 0x10 * k; p = f.i(q + 4); slots = []; l = []
        for t, n, _ in f.params(p + 4, f.props, PSIZE, range(5), 8, 0): a = s.keep(bytes(0x20)); slots.append(('p', t, f.str(n), a)); l.append((ATTACHMENT[t], s.keep(struct.pack('<2Q', base + f.h[9] + n, 0)), a, 1, 0))
        s.nodes[o] = [f.str(f.i(q)), slots, k]; s.ret(s.calls(l))
    def attached(s, what): o = s.x(0); n, slots, k = s.nodes[o]; s.log.append(('attachment %s %d.%d %s %s' % (what, s.u.mem_read(s.q(o + 8) + 0xdc, 1)[0], k, n, s.show(slots, 'p') if what != 'leave' else '')).rstrip())
    def read(s, t, a):
        a = a if t == 1 else a & ~3; b = bytes(s.u.mem_read(a, VALUE_SIZE[t])) if a else bytes(12)
        return struct.unpack_from('<i', b)[0] if t == 0 else int(b[0] != 0) if t == 1 else struct.unpack_from('<I', b)[0] if t == 2 else (s.cstr(struct.unpack_from('<Q', b)[0]) if a and struct.unpack_from('<Q', b)[0] else '') if t == 3 else struct.unpack_from('<3I', b) if t == 4 else struct.unpack_from('<Q', b)[0]
    def show(s, slots, kinds):
        out = []
        for kind, t, n, q in slots:
            if kind not in kinds: continue
            a = s.q(q)
            if kind == 'p' and t == 3: v = s.cstr(s.q(a)) if a else ''
            elif kind == 'i' and t == 5: v = 0 if a == 0 or a >> 32 == 0x71 else s.read(5, a)
            else: v = s.read(t, a)
            out.append('%s%d %s=%s' % (kind, t, n, text(v, t)))
        return ' '.join(out)
    def answer(s, what, first):
        node = s.x(0); n = s.nodes[node]; S = s.script; s.log.append(('%s %s %s %s' % (what, s.label(node), n[0], s.show(n[1], 'pi'))).rstrip()); child = -1
        for kind, t, _, q in n[1]:
            if kind == 'o' and S.next(3) != 0: s.write(t, s.q(q) & ~3, S.value(t, s.strings, s.limits))
        r = S.next(16); n[3] = (1 if r < 10 else 2 if r < 13 else 0 if r < 15 else 3)
        if n[2] and (first or S.next(8) == 0): child = S.next(n[2])
        s.ret(child & 0xffffffff)
    def write(s, t, a, v):
        if not a: return
        if t == 3: s.w(a, s.text(v)); return
        s.u.mem_write(a, struct.pack('<I', v & 0xffffffff) if t == 0 else bytes([v]) if t == 1 else struct.pack('<f', v) if t == 2 else struct.pack('<3f', *v) if t == 4 else struct.pack('<Q', v))
    def text(s, v):
        if v not in s.texts: s.texts[v] = s.keep(v.encode('utf8') + b'\0')
        return s.texts[v]
    def _enter(s): s.answer('enter', True)
    def _update(s): s.answer('update', False)
    def _leave(s): node = s.x(0); s.log.append('leave %s %s' % (s.label(node), s.nodes[node][0]))
    def _result(s): s.ret(s.nodes[s.x(0)][3])
    def _shared(s, t):
        k = (t, s.cstr(s.q(s.x(1))), s.cstr(s.q(s.x(2))))
        if k not in s.shared:
            h = 0x811c9dc5
            for b in ('%d|%s|%s' % k).encode('utf8'): h = (h ^ b) * 0x01000193 & 0xffffffff
            r = Script(h ^ s.seed); s.shared[k] = 0
            if r.next(4): s.shared[k] = a = s.keep(bytes(0x18)); s.write(t, a, r.value(t, s.strings, s.limits))
        s.ret(s.shared[k])
    def ask(s, k, name, what):
        "One function that asks the blackboard, by itself: its memory begins with the name or number of the entry, and the answer is there too."
        if not hasattr(s, 'functions'): m, a = s.expressions, s.q(s.expressions + 8); s.functions = {s.cstr(s.q(s.q(a + 8 * j))): s.q(s.q(a + 8 * j) + 8) for j in range(s.i(m))}
        at = s.keep(struct.pack('<Q', s.text(what)) if isinstance(what, str) else struct.pack('<q', what)) ; s.w(at + 8, 0, 0); s.call(s.functions[name], at, s.keep(bytes(0x18) + struct.pack('<2Q', s.q(s.contexts()[k] + 0x20), 0)))
        to = name.split('(')[1].split(',')[0].strip(); s.log.append('answer ' + ('"%s"' % (s.cstr(s.q(at)) if s.q(at) else '') if to == 'String' else str(s.u.mem_read(at, 1)[0]) if to == 'Bool' else ' '.join('%08x' % x for x in struct.unpack('<3I', s.u.mem_read(at, 12))[:3 if to == 'Vector3F' else 1])))
    # --- a controller
    def open(s, files, seed, change=0):
        """files: the contents, the root file first, then the modules in the order in which the game loads them (order())."""
        s.log = []; s.clear(); s.made = {}; s.nodes = {}; s.texts = {}; s.script = Script(seed); s.files = []
        for d in files: a = s.keep(d + bytes(16)); s.files.append((File(d), s.extract(a)))
        s.strings = sorted({v for f, _ in s.files for v in f.strings()}); s.limits = sorted({v for f, _ in s.files for v in f.limits() if v})
        r = []; v = seed & 0xffffffff
        for k in range(1, 5): v = ((v ^ v >> 30) * 0x6c078965 + k) & 0xffffffff; r.append(v)      # sead::Random::init, from the seed instead of the clock
        s.u.mem_write(s.random, struct.pack('<4I', *r))
        c = s.controller = s.keep(bytes(0x300)); s.call(CONSTRUCT, c)
        a = bytearray(0x1700); struct.pack_into('<3Q', a, 0, s.create_arg, s.heap, 0); struct.pack_into('<Q', a, 0x30, s.accessor if seed & 1 else 0); s.seed = seed; s.shared = {}; struct.pack_into('<I', a, 0x38, len(files)); struct.pack_into('<Q', a, 0x130, s.creator); a[0x138] = 1; a[0x14d] = change; struct.pack_into('<I', a, 0x148, 1 + (seed >> 1) % 4)
        s.call(INITIALIZE, c, s.keep(a), 0)
        # the actor, for Actor.Pos and the others: +0x1f8 of the controller. In it, +0x284 its home, +0x2b4 where it is, +0x2c0 its rotation
        r = Script(seed ^ 0x33333333); f3 = lambda n: struct.pack('<%df' % n, *[(r.next(401) - 200) / 8 for _ in range(n)]); actor = bytearray(0x600); actor[0x284:0x290] = f3(3); actor[0x2b4:0x2c0] = f3(3); actor[0x2c0:0x2e4] = f3(9); actor = s.keep(actor)
        t = list(struct.unpack('<64Q', s.u.mem_read(s.q(c), 0x200))); t[0] = s.itself; s.w(c, s.keep(struct.pack('<64Q', *t))); s.w(c + 0x1f8, actor)      # it says that it is an engine::ai::AIController
    def clear(s):
        """Forgets the last case. Memory is cleared: the list of output nodes of a context has as many places as the file says, and in modules that lost their nodes nothing ever writes them."""
        end = s.q(s.heap + 0x40); s.u.mem_write(s.top, bytes(max(0, end - s.top))); s.w(s.heap + 0x40, s.top); s.area = getattr(s, 'mark', s.area); s.mark = s.area
    def extract(s, a): x = s.keep(bytes(0x80)); s.call(EXTRACT, x, s.keep(struct.pack('<2Q', s.heap, a))); return x
    def order(s, root, find):
        """The files that the game loads for this one, by engine::ai::AIControllerSet::initialize: rounds over the list of modules, in which the files that came in add theirs."""
        s.clear(); holder = s.keep(struct.pack('<QiI', MODULE_HOLDER, 1, 0) + bytes(0x3000)); entry = lambda k: holder + 0x10 + 0x18 * k; out = []
        s.w(entry(0) + 8, s.keep(b'?root\0'), s.keep(b'\0'))
        while True:
            todo = [k for k in range(s.i(holder + 8)) if s.q(entry(k)) == 0 and s.q(entry(k) + 8)]
            if not todo: return out
            for k in todo:
                d = root if k == 0 else find(s.cstr(s.q(entry(k) + 8)), s.cstr(s.q(entry(k) + 0x10)))
                if d is None: return None
                x = s.extract(s.keep(d + bytes(16))); s.w(entry(k), x); s.call(LOAD_MODULES, x, holder); out.append(d)
    def set_command(s, name, now=0): s.log.append('command %s %d' % (name, s.call(SET_COMMAND, s.controller, s.keep(struct.pack('<Q', s.text(name))), now) & 1))
    def set_board(s, k, t, name, v):
        """Writes a blackboard from outside, by the name of the entry."""
        b = s.q(s.contexts()[k] + 0x20); n = s.keep(struct.pack('<Q', s.text(name)))
        if t == 2: s.callf(SET_KEY[t], (v,), b, n)
        else: s.call(SET_KEY[t], b, n, s.text(v) if t == 3 else s.keep(struct.pack('<3f', *v)) if t == 4 else v & 0xffffffff)
    def calc(s, frames, seconds): s.callf(CALC, (frames, seconds), s.controller)
    def callf(s, f, v, *a):
        for i, x in enumerate(v): s.u.reg_write(UC_ARM64_REG_S0 + i, bits(x))
        return s.call(f, *a)
    def leave(s): s.call(LEAVE_ALL, s.controller); s.log.append('left')
    def contexts(s): c = s.controller; n, a = s.i(c + 0x18), s.q(c + 0x20); return [s.q(a + 0x18 * k) for k in range(n)]
    def state(s):
        """What can be seen of the runner after a frame."""
        c = s.contexts()[0]; s.log.append('result %d' % (s.call(GET_RESULT, c) & 0xffffffff)); u = s.u
        for k, c in enumerate(s.contexts()):
            n, a = s.i(c + 0x90), s.q(c + 0x98)
            for j in range(n):
                node, st, nx = struct.unpack('<QIh2x', u.mem_read(a + 16 * j, 16))
                if st: s.log.append('active %d.%d %s %d' % (k, j, s.label(node) if node else '-', st) + (' next %d' % nx if st in (1, 2) else ''))
            n, a = s.i(c + 0x60), s.q(c + 0x68); line = []
            for j, node in enumerate(struct.unpack('<%dQ' % n, u.mem_read(a, 8 * n)) if n else ()):
                if not node: continue
                fl, _, child, off = struct.unpack('<IH2B', u.mem_read(node + 0x18, 8))
                if fl & 1: line.append('%d:%d%s%s' % (j, fl >> 30, '>%d' % child if child != 255 else '', '!%x' % off if off else ''))
            if line: s.log.append('in %d ' % k + ' '.join(line))
    def values(s):
        """All outputs and all blackboards."""
        for k, c in enumerate(s.contexts()):
            f = s.files[k][0]; n, a = s.i(c + 0x60), s.q(c + 0x68)
            for j in range(n):
                node = s.q(a + 8 * j); h = s.q(node + 0x10) if node else 0
                if not h: continue
                p = f.i(f.nodes + 0x3c * j + 0x14); m = s.call(s.q(s.q(h) + 0x10), h); out = []
                for t, o, z in ((0, 0x3c, 4), (1, 0x4c, 4), (2, 0x5c, 4), (3, 0x6c, 8), (4, 0x7c, 12), (5, 0x8c, 8)):
                    for _ in range(f.i(p + o)): out.append(text(s.read(t, m), t)); m += z
                if out: s.log.append('out %d.%d %s' % (k, j, ' '.join(out)))
            b = s.q(c + 0x20); t0 = s.q(b); out = []
            for t, off, count in ((3, 0x100, 0x250), (0, 0x108, 0x258), (2, 0x110, 0x260), (1, 0x118, 0x268), (4, 0x120, 0x270), (5, 0x128, 0x278)):
                for j in range(s.call(s.q(t0 + count), b) & 0xffff): out.append(text(s.read(t, s.call(s.q(t0 + off), b, j)), t))
            if out: s.log.append('board %d %s' % (k, ' '.join(out)))
