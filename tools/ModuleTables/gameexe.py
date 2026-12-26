# Runs actors of the class GameActor (all actors of the game files are of it) in the same way as actorexe.py runs ActorBase, with only the engine's components.
# What comes for the game's own components does not show here; gameactor.py has the order of those calls.
from actorexe import *
import actorexe

GAME_CTOR, GAME_TABLE, GAME_SLOTS = 0x7100be7190, 0x71042eba20, 167
IS_INVALID, G_WORLD = 0x7100cbdd40, 0x710462e148

class GameExe(ActorExe):
    CTOR, TABLE, SIZE, SLOTS = GAME_CTOR, GAME_TABLE, 0x690, GAME_SLOTS
    FROM_BASE = 0x58,       # finishInitialization: what GameActor adds needs parameter files and the scene
    def run(s):
        super().run(); u = s.u; u.mem_write(IS_INVALID, RETURN); s.hook(IS_INVALID, s._invalid); u.mem_map(0, 0x10000, UC_PROT_READ)        # managers of the game that are not there read as nothing
        return s
    def start(s, *size):
        super().start(*size); s.u.mem_write(s.factory_game, struct.pack('<I', GAME_SLOTS - 23)); w = s.zero(0x200); e = s.zero(16); s.w(e, s._vt(AT + 0x7000, 0x80)); s.w(w + 0xd0, e); s.w(s.q(G_WORLD), w)
    def _invalid(s): v = int(s.answer() >= 8); s.log('invalid', v); s.ret(v)
    def _atrap(s, u, a, z, ud):
        if a >= AT + 0x7000: s.ret(0); u.reg_write(S0, 0); return       # the time of day, weather and so on
        super()._atrap(u, a, z, ud)

IN_VIEW, WATCHED, HAS_MODEL, WITHIN_CALC, AREA_CULLING, G_WATCH = 0x7101408510, 0x7100aee2bc, 0x7100b223c4, 0x7100a17ba4, 0x7100aed5f0, 0x710462f040
class SleepExe(GameExe):
    """With GameActor's own methods for when it sleeps and wakes up."""
    HOOKED = tuple(k for k, n in actorexe.HOOKS.items() if n not in ('wantsSleep', 'sleepCalc', 'isDisable', 'isValidPresence'))
    def run(s):
        super().run(); u = s.u
        for a in (IN_VIEW, WATCHED, HAS_MODEL, WITHIN_CALC, AREA_CULLING): u.mem_write(a, RETURN)
        def ask(name): v = int(s.answer() >= 6); s.log(name, v); s.ret(v)
        s.hook(IN_VIEW, lambda: ask('inView')); s.hook(WATCHED, lambda: ask('watched')); s.hook(WITHIN_CALC, lambda: ask('within'))
        def model(): v = int(s.answer() < 6); s.log('model', v); u.mem_write(s.x(8), bytes([1, v]))
        s.hook(HAS_MODEL, model); return s
    def start(s, *size): super().start(*size); w = s.zero(0x60); s.w(w + 0x48, s.zero(16)); s.w(s.q(G_WATCH), w); s.view = s.zero(0x200); s.w(s.view, s.q(s.q(s.am))); s.w(s.am, s.view); s.u.mem_write(s.view + 0xbc, struct.pack('<f', float('nan')))
    def step(s, a):
        k, *v = a; u = s.u
        if k == 'home?': u.mem_write(s.procs[int(v[0])] + 0x5ac, struct.pack('<I', s.i(s.procs[int(v[0])] + 0x5ac) & 0xffffffff ^ 1 << 26)) if s.live(int(v[0])) else None; return
        if k == 'timer': u.mem_write(s.procs[int(v[0])] + 0x5b0, bytes.fromhex(v[1])) if s.live(int(v[0])) else None; return
        if k == 'stay': u.mem_write(s.view + 0xb8, bytes.fromhex(v[0])); return
        super().step(a)
    def _components(s, o):       # every second one gets the bit of its info with which it goes back to being a PreActor
        super()._components(o); p = s.actors[o]['pre']; s.u.mem_write(s.q(p + 0x18) + 0xbe, bytes([2 if s.pre_no[p] & 1 else 0]))
    def show(s):
        super().show()
        for o in s.actors:
            i = s.proc_no[o]
            if i in s.dead: continue
            x = '%08x%s' % (s.i(o + 0x5b0) & 0xffffffff, ' home' if s.i(o + 0x5ac) >> 26 & 1 else '')
            if s.shown_a.get('t%d' % i, '00000000') != x: s.log('=', 't%d' % i, x)
            s.shown_a['t%d' % i] = x

if __name__ == '__main__':
    import actorreference, sys
    if 'sleep' in sys.argv:
        sys.argv.remove('sleep'); GameExe = SleepExe; before = actorreference.case
        def case(e, out, r, length):
            step = e.step.__func__; e.shown_a = {}
            def more(a):
                step(e, a); n = len(e.procs)
                for b in ([['home?', str(r.randrange(n))]] if n and r.random() < .15 else []) + ([['timer', str(r.randrange(n)), actorreference.floats(r.choice([0, 0, 1, 30]))]] if n and r.random() < .05 else []) + ([['stay', actorreference.floats(r.choice([0, 0, 0, 2]), *(r.choice([(float('nan'), 0, 0), actorreference.spot(r)])))]] if r.random() < .03 else []):
                    e.trace.append('> ' + ' '.join(b)); step(e, b)
            e.step = more
            try: before(e, out, r, length)
            finally: del e.step
        actorreference.case = case
    actorreference.ActorExe = GameExe; exec(open(actorreference.__file__, encoding='utf8').read().split("if __name__ == '__main__':")[1].replace('\n    ', '\n').strip(), {**vars(actorreference), 'sys': sys})
