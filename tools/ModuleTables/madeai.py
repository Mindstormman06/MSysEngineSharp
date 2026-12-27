# Makes small AI files by chance, with what no file of the game has: nodes that go on to several at once (Fork) and wait for each other (Join). For runnerreference.py.
import struct
FORK, JOIN, ALERT, SEQUENTIAL, SIMULTANEOUS, STATE_END = 8, 9, 10, 2, 3, 400

def made(r):
    """The bytes of a file with 4 to 16 nodes that lie at the root, one or two commands, transitions between them, some children and a blackboard."""
    text = bytearray(); at = {}
    def s(t):
        if t not in at: at[t] = len(text); text.extend(t.encode() + b'\0')
        return at[t]
    s('Made.root'); s('AI')
    roots = r.randrange(3, 13); kids = r.randrange(0, 5); n = roots + kids; kind = [0] * n
    for k in range(1, roots): kind[k] = r.choice([0, 0, 0, FORK, FORK, JOIN, JOIN, JOIN, ALERT, STATE_END if r.random() < .3 else 0])
    if r.random() < .3: kind[0] = FORK
    for k in range(roots, n): kind[k] = r.choice([0, 0, ALERT])
    joins = [k for k in range(roots) if kind[k] == JOIN]
    props, turns, nodes = [], [], []          # whole numbers of all nodes; kinds of transitions: (word, name)
    commands = [('Root', 0)] + ([('Other', r.randrange(roots))] if r.random() < .5 else [])
    for k in range(n):
        first = len(props)
        if kind[k] == JOIN: props.append(('InFlowNum', r.choice([1, 2, 2, 2, 3])))
        if kind[k] == ALERT: props.append(('Result', r.choice([0, 1, 2, 2, 3, 3])))
        go = []
        if k < roots:
            for _ in range({FORK: r.choice([1, 2, 2, 3, 3, 4]), JOIN: r.choice([0, 1, 1]), STATE_END: 0}.get(kind[k], r.choice([0, 1, 1, 1, 2]))):
                to = r.choice(joins) if joins and r.random() < .55 else r.randrange(roots); turn = r.randrange(4)
                # what goes on in the same frame only goes to later nodes, or it would never end. A Join always does
                if to <= k and (turn == 1 or kind[k] == JOIN): turn = 0; to = k + 1 if kind[k] == JOIN else to
                if to < roots: go.append((to, turn))
        child = [r.randrange(roots, n) for _ in range(r.randrange(3))] if kids and k < roots and kind[k] == 0 and r.random() < .6 else []
        nodes.append((kind[k], first, len(props) - first, child, go))
    boards = [(t, 'v%d_%d' % (t, j), r.random() < .5, r.randrange(5)) for t in (3, 0, 2, 1, 4) for j in range(r.randrange(3))]
    out = bytearray(0x74); word = lambda *v: struct.pack('<%di' % len(v), *v); h = [0] * 29
    for c, k in commands: out += word(s(c), 0, 0, 0, 0, k)
    base = len(out); out += bytes(0x3c * n); blocks = []
    for k, (t, first, count, child, go) in enumerate(nodes):
        b = bytearray(0xa4); struct.pack_into('<2i', b, 0, first, count); b[0x94], b[0x95], b[0x96], b[0x97] = len(child), 0, len(go), len(child); links = b''; here = len(out) + 0xa4 + 4 * (len(child) + len(go)); where = []
        for c in child: where.append(here + len(links)); links += word(c, s('c'))
        for to, turn in go: where.append(here + len(links)); links += word(to, turn)
        blocks.append(len(out)); out += b + word(*where) + links
        struct.pack_into('<4H', out, base + 0x3c * k, t, k, 0, 4 if k < roots else 0); struct.pack_into('<i', out, base + 0x3c * k + 8, s('Thing') if t == 0 else s('')); struct.pack_into('<i', out, base + 0x3c * k + 0x14, blocks[-1])
        struct.pack_into('<I', out, base + 0x3c * k + 0xc, 0x149f6a80 if t == 0 else 0)
    def part(k, d): h[k // 4] = len(out); out.extend(d)
    # the blackboard: strings, ints, floats, bools, vectors, pointers; then the entries, the values, the files
    e, v, f, H = b'', b'', b'', []; files = 0; index = 0
    for t in (3, 0, 2, 1, 4, 5):
        l = [x for x in boards if x[0] == t]; H.append((len(l), index, len(v), 0)); index += len(l)
        for _, name, shared, x in l:
            e += word(s(name) | (0x80000000 - (1 << 32) if shared else 0) | (files << 24 if shared else 0), s('')); v += word(s('text%d' % x)) if t == 3 else word(x) if t in (0, 1) else struct.pack('<f', x / 2) if t == 2 else struct.pack('<3f', x, 1, -x)
            if shared: f += word(s('Work/Table%d.gyml' % r.randrange(2)), 0x1234, 0x5678, 0); files += 1
    part(0x20, b''.join(struct.pack('<4H', *x) for x in H[:6]) .ljust(0x30, b'\0') + e + v + f)
    a = len(out); part(0x2c, word(a + 24, *[a + 24 + 12 * len(props)] * 5) + b''.join(word(s(p), 0, x) for p, x in props))
    a = len(out); part(0x34, word(*[a + 48] * 12)); part(0x38, b''); part(0x3c, b''); part(0x40, b''); part(0x4c, b'')
    a = len(out); part(0x30, word(*[a + 16 + 8 * k for k in range(4)]) + word(1, 0, 0x80000001 - (1 << 32), 0, 0, s('Other'), 1, 0))
    part(0x28, word(0)); part(0x48, word(0, -1)); part(0x5c, word(0)); part(0x68, word(0)); part(0x6c, word(0)); part(0x70, word(0)); part(0x50, b''); part(0x54, b'')
    h[0], h[1], h[2], h[3], h[4], h[0x60 // 4] = 0x20424941, 0x407, 0, len(commands), n, s('AI'); h[9] = len(out); struct.pack_into('<29i', out, 0, *h)
    return bytes(out + text)
