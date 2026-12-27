# Which code of the TotK 1.2.1 exe did a recorder never run? Runs one of the scripts here with its usual arguments, and notes every block that the emulator comes to.
# What is not reached inside a function that was called is a rule that the comparison says nothing about.
# usage: coverage.py run <blocks file> <script.py> <its arguments ...>       (a pool of processes becomes one)
#        coverage.py show <image prefix> <names .pkl: {address: name}> <part of a name, or -> <blocks file> [more files ...]
import sys, os, pickle, bisect, atexit, runpy
sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__)); BASE = 0x7100000000

def run(out, script, args):
    sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema'))
    import unicorn, ppexe; seen = set(); add = seen.add; real = unicorn.Uc
    def Uc(*a): u = real(*a); u.hook_add(unicorn.UC_HOOK_BLOCK, lambda u, a, n, d: add((a, n))); return u
    unicorn.Uc = ppexe.Uc = Uc; sys.argv = [script] + args
    class Pool:         # everything in this process
        def __init__(s, n=1, begin=None, a=()): begin and begin(*a)
        def __enter__(s): return s
        def __exit__(s, *a): return False
        def imap(s, f, l, *a): return map(f, l)
        imap_unordered = imap
        def map(s, f, l, *a): return list(map(f, l))
        def close(s): pass
        join = terminate = close
    import multiprocessing; multiprocessing.Pool = Pool
    try: runpy.run_path(os.path.join(HERE, script), run_name='__main__')
    finally: pickle.dump(sorted(b for b in seen if BASE <= b[0] < BASE + 0x3000000), open(out, 'wb')); print(len(seen), 'blocks')

def show(prefix, names, part, files):
    from capstone import Cs, CS_ARCH_ARM64, CS_MODE_ARM
    img = open(prefix + '.bin', 'rb').read(); N = pickle.load(open(names, 'rb')); K = sorted(N); md = Cs(CS_ARCH_ARM64, CS_MODE_ARM); done = set()
    for f in files:
        for a, n in pickle.load(open(f, 'rb')): done.update(range(a, a + n, 4))
    funcs = {}
    for a in done: k = K[bisect.bisect_right(K, a) - 1]; funcs.setdefault(k, 0); funcs[k] += 1
    rows = []
    for k in funcs:
        if part != '-' and not any(p in N[k] or p == '%x' % k for p in part.split(',')): continue
        end = K[bisect.bisect_right(K, k)]; ins = [(x.address, x.mnemonic, x.op_str) for x in md.disasm(img[k - BASE:end - BASE], k)]; miss = []; at = None
        for a, m, o in ins:
            if a in done or m in ('nop', 'udf'): at = None
            elif at is None: at = [a, a, 0]; miss.append(at)
            if at: at[1] = a; at[2] += 1
        rows.append((sum(x[2] for x in miss), len(ins), k, miss))
    for lost, n, k, miss in sorted(rows, reverse=True):
        if lost: print('%4d of %4d  %x %s\n        %s' % (lost, n, k, N[k][-90:], ' '.join('%x+%d' % (a & 0xffffffff, c) for a, _, c in miss[:40])))
    print(len(rows), 'functions,', sum(1 for r in rows if not r[0]), 'run in full')

if __name__ == '__main__':
    if sys.argv[1] == 'run': run(sys.argv[2], sys.argv[3], sys.argv[4:])
    else: show(sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5:])
