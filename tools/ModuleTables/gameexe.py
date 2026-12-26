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
        super().start(*size); w = s.zero(0x200); e = s.zero(16); s.w(e, s._vt(AT + 0x7000, 0x80)); s.w(w + 0xd0, e); s.w(s.q(G_WORLD), w)
    def _invalid(s): v = int(s.answer() >= 8); s.log('invalid', v); s.ret(v)
    def _atrap(s, u, a, z, ud):
        if a >= AT + 0x7000: s.ret(0); u.reg_write(S0, 0); return       # the time of day, weather and so on
        super()._atrap(u, a, z, ud)

if __name__ == '__main__':
    import actorreference, sys
    actorreference.ActorExe = GameExe; exec(open(actorreference.__file__, encoding='utf8').read().split("if __name__ == '__main__':")[1].replace('\n    ', '\n').strip(), {**vars(actorreference), 'sys': sys})
