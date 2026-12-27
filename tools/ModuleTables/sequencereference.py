# Runs the nodes of the main sequence of the TotK 1.2.1 exe itself under Unicorn, one at a time, and writes what they do, for tools/MSysEngineSharp.Verify --steps.
# usage: sequencereference.py <image prefix> <GameDataList.Product.110.byml that Verify --file wrote> <node table> <romfs> <output .txt.gz> [cases] [seed]
#        node table: src/MSysEngineSharp.Game/Data/SequenceNodes-1.2.1.txt
#
# What is real: the code of the nodes with that of their bases, the flag store and its list, the hash, opening and closing a menu and the questions about its state.
# What stands in: loading and unloading of menus (they are there and gone at once), and the node object: the exe's own code asks for its inputs and outputs, which are cells made here.
# Every twelfth case is a menu instead: eui::Screen::update with its animators runs for real, and so does what the loading screen does when it is asked to close. What a menu shows, hears and sounds like is left out.
# Another twelfth is the module that chooses what comes next while the player plays (it is compiled into the exe, _LocalModule_cf31571495c4), with flags, buttons and menus by chance.
# The nodes of WORLD ask for more: what is there of the placement, the current map, events, pauses and what the menus' own classes know are fields of made-up objects, which the exe's code reads and changes. Of the map module,
# the event manager's own decision about a request, and the values of a GameBancParam it only shows that they are asked for. Every twelfth case has buttons: a menu, its ButtonHitHandler and the two nodes that leave a call in it, all real.
# This also checks the names, types and places in the node table.
# Every case is one node. It gets inputs by chance, is entered and updated up to four times, and other inputs come in between. The file has all inputs, so nothing has to be guessed on the other side.
import sys, os, struct, gzip, time
import numpy as np
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gamedatareference as G
import ppexe as P
from ppexe import *
from gamedatareference import Script, GameData, bits, FLOATS

SCREEN_MGR, UI_MODULE, GAME_UI_MODULE, GAME_DATA_MGR, VFR_MGR = 0x710462fec8, 0x71046399c0, 0x710462ec80, 0x710462e3d8, 0x710462df08
SCREEN_OPEN, SCREEN_CLOSE = 0x7102a69044, 0x7102a6908c
SET_CHILD = 0x710093d138
LOAD, LOAD_UI, UNLOAD, UNLOAD_ALL = 0x7100ec8714, 0x7100ec87b4, 0x7101145f8c, 0x71019cd874        # GameUIModule::loadScreen, UIModule::loadScreen, GameUIModule::unloadScreen, ScreenMgr::unloadAllScreens
PARSE = {('p', 'Int'): 0x710076dd60, ('p', 'Bool'): 0x710076e110, ('p', 'Float'): 0x7100805190, ('p', 'String'): 0x71007bbff8, ('i', 'Int'): 0x7100788b1c, ('i', 'Bool'): 0x71007a6c48, ('i', 'Float'): 0x71007e1170,
         ('i', 'String'): 0x7100789514, ('i', 'Vector3'): 0x7100808218, ('i', 'Pointer'): 0x7100801b18, ('o', 'Int'): 0x71007c63d8, ('o', 'Bool'): 0x7100752134, ('o', 'Float'): 0x71007c6130, ('o', 'String'): 0x71007c6670,
         ('o', 'Vector3'): 0x710078aef8, ('o', 'Pointer'): 0x710078aca8}                          # ai::Element::parseProperty, parseInput, parseOutput
CHILD = 0x7100759d70                                                                              # ai::Node::parseInlineChildNode
FADE_TEXT = 0x710103de88, 0x71011ba544                                                   # what the two fades show: left out
TIPS = 0x710462e188
NAMES = ['Title_00', 'LoadingFade_00', 'EventFade_00', 'SystemLoadList_00', 'Nothing_00', 'CameraPointer_00', 'AppMenuFrame_00', 'ShortCutMainItem_00', 'Pouch_00', 'PlacementShopInfo_00']              # from the sixth on for the selector and WORLD
PATHS = ['', 'a', 'Work/Banc/GameBancParam/MainField.game__banc__GameBancParam.gyml', 'x/y.z', 'noslash.b.c', '/', 'a/b/', 'p' * 300, 'q/' + 'r' * 80 + '.s', '.x', 'a/.b']
FORMATS = ['%d', '%03d', 'Text_%02d', 'none', 'a%db', '%5d|', 'n' * 250 + '%d']
FIELDS = ['MainField', 'MinusField', 'SmallDungeon', 'LargeDungeon', 'TestScene', 'NormalStage', 'MainFiel']
SHORT = ['', 'Main', 'Field', '_', 'k' * 100, 'l' * 200, 'm' * 300]
BUFFERS = dict(SeqQueryGenericConcatString=(0x20, 256), SeqQueryStringFormatInt=(0x20, 256), SeqQueryExtractFileName=(0x20, 64))        # sead::FixedSafeString in the node: where, how long
SCREEN_TABLE, ANIMATOR_TABLE, FADE_UPDATE, FADE_LEAVE = 0x71045d3e58, 0x71045d3bd0, 0x7100e5a480, 0x710128cd38      # method tables of eui::Screen and eui::Animator, UILoadingFadeScreen::updateImpl_ and its request to close
REAL = [0x28, 0x30, 0x88, 0x200, 0x208, 0x210, 0x218, 0x220, 0x228, 0x238]                         # open, close, update, openStart_, isOpenEnd_, openEnd_, closeStart_, isCloseEnd_, closeEnd_, updateAnimator_
PATTERN, PATTERNS = 0x9b2ba99b, [0x6f88b078, 0xcea5ea8e]                        # Sequence_BancChangeFadePattern: LoadingFade, BlackFade. Another one comes from the list
SELECT, SELECT_PARSE = 0x710109db80, 0x71019f0dc4                                                  # select_, parseParameters_
CONTROLLER, EVENT_MGR, POUCH_CAN, SET_CATEGORY, GET_ITEM_SCREEN = 0x71008696d4, 0x710462e3e8, 0x7100ce4b10, 0x71019bee28, 0x71019a3610      # getCustomController; what the lists of weapons ask; MinusMenuMgr::setCategory; getScreen<UIShortCutMainItemScreen>
SELECT_FLAGS = [0x2fd0bc6c, 0xc3b4f7e8, 0xba6921d6, 0x1ebc8dcd, 0xb0e23924, 0x62c0fa3a, 0xb0eb4768, 0x604e2b13, 0xcff9dad5, 0x1d6d96e7, 0x3fc35576, 0x7152c6f4]
COUNTER, ABILITY, ABILITIES = 0xefbb7679, 0xf6e7eacd, [0x441c30df, 0x84328ce6, 0]
SCENE_MODULE, PLACEMENT_MGR, ACTOR_MGR, PRE_MGR, BANC, INVENTORY, PAUSE_MGR = 0x710462e180, 0x710462f748, 0x710462e3f8, 0x710462e3c8, 0x710462fce0, 0x7104630020, 0x71046312a0
DESTROY_MAP, DESTROY_GROUPS, DESTROY_PARAM, GET_BANC, GET_PROP, END_TOGETHER, REQUEST_EVENT, GET_SCENE, GET_AUTO_SAVE = 0x7101156c2c, 0x7101156fd8, 0x7101156d50, 0x7100d0b3ec, 0x71007a0438, 0x7101208054, 0x71011f0884, 0x71011332d8, 0x7101139bc0
WORLD_MENUS = dict(SeqQueryIsClosablePouch='Pouch_00', SeqQueryIsClosablePouchByBbutton='Pouch_00', SeqQueryIsClosableLoadListScreen='SystemLoadList_00', SeqQueryIsNeedCloseShopInfo='PlacementShopInfo_00')
MAKE = dict(SeqExecuteWaitScreenButtonInput=0x71019a314c, SeqOneShotSetEnableScreenButtonHitTest=0x71019c05a8)        # the functions that make these two, for the calls in them
HEAP_MGR, EVENT_SETTING, EVENT_ROW = 0x710462deb0, 0x7100d00a70, 0x7100c6ea60
EVENT_NAMES = ['', 'Main', 'Dm_1', 'e' * 126, 'e' * 127, 'e' * 128, 'e' * 200, 'e' * 127 + 'x']
PAUSES = ['DebugPause', 'GamePause', 'LoadingPause', 'ResetGimmick', 'SceneTransition']
WORLD = '''SeqOneShotRequestEvent SeqOneShotGenericReserveBootEvent SeqOneShotSetDisableEventRequest SeqOneShotSetDisableMainEvent SeqExecuteKeepRequestEvent SeqExecuteWaitEventStart SeqQueryIsPlayingMainEvent
SeqExecuteSetForbidTraverse SeqOneShotResetForbidTraverse SeqOneShotSetForceTraverseInterval SeqOneShotResetForceTraverseInterval SeqOneShotPlacementMgrTryTurnToActorEventIfActorExists SeqOneShotEndTraversedActorIgniteSimultaneouslySection
SeqExecuteTraverseAround SeqExecuteDeleteMap SeqQueryGetCurrentGameBancParam SeqQueryGetStartPosFromGameBancParam SeqQueryGetBoolFromGameBancParam SeqQueryGetS32FromGameBancParam SeqQueryGetStringFromGameBancParam
SeqQueryGetVector3fFromGameBancParam SeqQueryGetTraverseBasePos SeqOneShotSetTraverseBasePos SeqOneShotSetSequenceInitializeEnd SeqOneShotSetValidAutoSave SeqQueryIsClosablePouch SeqQueryIsClosablePouchByBbutton
SeqQueryIsClosableLoadListScreen SeqQueryIsNeedCloseShopInfo SeqOneShotRequestPause SeqOneShotReleasePause SeqExecuteWaitCreateActor SeqExecuteDeleteAllActor SeqOneShotAfterDeleteAllActor'''.split()
PROC_MGR, DELETE_ALL, NO_ACTORS, MODELS_WAIT = 0x710462ded8, 0x71010930dc, 0x7101093170, 0x7100922e28
M32, TRAP = 0xffffffff, 0x7600000000

def preimages():
    """For any MurmurHash3 a string of 8 letters that has it (so that flags can be asked for by name, as the nodes do; the list of the game has only the hashes)."""
    a = np.frombuffer(b'abcdefghijklmnopqrstuvwxyz012345', np.uint8).astype(np.uint64); n = len(a)
    k = (a[:, None, None, None] | a[None, :, None, None] << np.uint64(8) | a[None, None, :, None] << np.uint64(16) | a[None, None, None, :] << np.uint64(24)).reshape(-1)
    rot = lambda v, r: (v << np.uint64(r) | v >> np.uint64(32 - r)) & np.uint64(M32); mul = lambda v, c: v * np.uint64(c) & np.uint64(M32)
    mix = mul(rot(mul(k, 0xcc9e2d51), 15), 0x1b873593); h1 = (mul(rot(mix, 13), 5) + np.uint64(0xe6546b64)) & np.uint64(M32); order = np.argsort(mix); s = mix[order]
    def find(h):
        def unshift(v, r): 
            o = v
            while r < 32: o ^= v >> r; r *= 2
            return o
        h ^= h >> 16; h = h * pow(0xc2b2ae35, -1, 1 << 32) & M32; h ^= h >> 13 ^ h >> 26; h = h * pow(0x85ebca6b, -1, 1 << 32) & M32; h ^= h >> 16; h ^= 8
        t = (h - 0xe6546b64) * pow(5, -1, 1 << 32) & M32; t = (t >> 13 | t << 19) & M32
        want = h1 ^ np.uint64(t); at = np.searchsorted(s, want); at[at == len(s)] = 0; hit = np.nonzero(s[at] == want)[0][0]
        return (struct.pack('<2I', int(k[hit]), int(k[order[at[hit]]]))).decode()
    return find

def method_tables(names):
    """The method table of each class, from its getName: the only function that gives back the address of that text (adrp x0; add x0, x0; ret). It is at +0x88."""
    d = P.img; W = np.frombuffer(d[:len(d) // 8 * 8], '<u4'); Q = np.frombuffer(d[:len(d) // 8 * 8], '<u8'); r = np.nonzero(W == 0xd65f03c0)[0]; r = r[r > 1]; a, b = W[r - 2], W[r - 1]
    ok = ((a & 0x9f00001f) == 0x90000000) & ((b & 0xffc003ff) == 0x91000000); r, a, b = r[ok], a[ok], b[ok]; at = (r - 2).astype(np.int64) * 4; page = ((a >> 5 & 0x7ffff) << 2 | a >> 29 & 3).astype(np.int64)
    to = (at & ~0xfff) + (np.where(page >> 20 & 1, page - (1 << 21), page) << 12) + (b >> 10 & 0xfff).astype(np.int64); code = {}; out = {}
    for f, s in zip(at.tolist(), to.tolist()): code.setdefault(s, []).append(f)
    for n in names: (out[n],) = [int(p) * 8 + 0x7100000000 - 0x88 for f in code[d.find(b'\0' + n.encode() + b'\0') + 1] for p in np.nonzero(Q == f + 0x7100000000)[0]]
    return out

class Steps(GameData):
    def __init__(s, data, table, methods):
        super().__init__(data); u = s.u
        s.where = {t: {h: k for k, (h, a) in enumerate(l) if h} for t, l in s.flags.items()}; s.where['Struct'] = {h: k for k, (h, a) in enumerate(s.structs) if h}
        s.w(s.q(GAME_DATA_MGR), s.mgr); s.vfr = s.alloc(0x20); s.w(s.q(VFR_MGR), s.vfr)
        s.table, s.methods = table, methods
        # menus. The index of a name is its place in NAMES, 0 is none
        s.traps = []; s.log = []; u.mem_map(TRAP, 0x10000); u.mem_write(TRAP, P.code(0xd65f03c0) * 0x4000); u.hook_add(UC_HOOK_CODE, s.on_trap, begin=TRAP, end=TRAP + 0xffff)
        look = s.alloc(0x200); s.w(look, look + 0x10)
        for o in (0x40, 0x48): s.w(look + 0x10 + o, s.trap(s.index))
        s.screens = s.alloc(0x500); s.array = s.alloc(0x80); u.mem_write(s.screens + 8, struct.pack('<I', len(NAMES) + 1)); s.w(s.screens + 0x10, s.array); s.w(s.screens + 0x28, look); s.w(s.q(SCREEN_MGR), s.screens)
        u.mem_write(s.screens + 0x18, struct.pack('<I', len(NAMES) + 1)); s.w(s.screens + 0x20, s.alloc(0x20))
        s.ui = s.alloc(0x1000); s.loaded = s.alloc(0x20); u.mem_write(s.ui + 0xc90, struct.pack('<I', 1)); s.w(s.ui + 0xc98, s.loaded)
        for g in (UI_MODULE, GAME_UI_MODULE): s.w(s.q(g), s.ui)
        itself = s.trap(lambda: s.x(0)); t = [s.trap(lambda k=k: s.log.append('? %x' % (8 * k))) for k in range(0x60)]; t[2] = itself; t[5], t[6] = SCREEN_OPEN, SCREEN_CLOSE; s.menu = s.put(struct.pack('<96Q', *t))
        s.animator = s.put(struct.pack('<96Q', *[s.trap(lambda k=k: 0) for k in range(0x60)]))
        for a, f in {LOAD: lambda: s.load(s.x(1)), LOAD_UI: lambda: s.load(s.x(1)), UNLOAD: lambda: s.unload(s.x(1)), UNLOAD_ALL: s.unload_all, SET_CHILD: s.child, FADE_TEXT[0]: lambda: 0, FADE_TEXT[1]: lambda: 0}.items(): s.replace(a, f)
        for (k, t), f in PARSE.items(): s.replace(f, lambda k=k, t=t: s.parsed(k, t))
        s.replace(CHILD, lambda: s.links.append(s.cstr(s.q(s.x(1)))) or len(s.links) - 1)
        s.events = s.alloc(0x200); s.w(s.q(EVENT_MGR), s.events); s.pad = s.alloc(0x200); s.w(s.pad, s.put(struct.pack('<8Q', *[s.trap(lambda: s.connected) for _ in range(8)]))); s.connected = 1
        s.replace(CONTROLLER, lambda: s.pad); s.replace(POUCH_CAN, lambda: 0); s.replace(SET_CATEGORY, lambda: 0); s.replace(GET_ITEM_SCREEN, lambda: s.q(s.array + 8 * 8))
        still = s.trap(lambda: 0); speed = s.trap(lambda: s.u.reg_write(UC_ARM64_REG_S0, struct.unpack('<I', struct.pack('<f', s.step))[0]) or 0); real = lambda t, a, k: s.q(t + 8 * k) if a else still
        s.screen_table = s.put(struct.pack('<96Q', *[speed if 8 * k == 0x138 else real(SCREEN_TABLE, 8 * k in REAL, k) for k in range(96)])); s.fade_table = s.put(bytes(s.u.mem_read(s.screen_table, 96 * 8)))
        s.layout_table = s.put(struct.pack('<40Q', *[0x7100a257f0 if 8 * k == 0xd0 else still for k in range(40)]))    # LayoutEx::animatorDisableCallback
        s.anim_table = s.put(struct.pack('<40Q', *[real(ANIMATOR_TABLE, 8 * k in (0x18, 0x20) or 0xb8 <= 8 * k <= 0xe8, k) for k in range(40)]))
        a = s.alloc(0x200); s.w(a + 0x128, s.alloc(0x1000)); s.w(s.q(TIPS), a)
        # the world of the nodes of WORLD
        table = lambda **k: s.put(struct.pack('<64Q', *[s.trap(k.get('m%x' % (8 * i), lambda: 0)) for i in range(64)]))
        s.place = s.alloc(0x200); s.w(s.q(PLACEMENT_MGR), s.place); s.w(s.place + 0x28, 1); s.position = s.alloc(0x10); seat = s.put(struct.pack('<Q', table(m20=lambda: u.mem_write(s.position, bytes(u.mem_read(s.x(1), 12))), m30=lambda: u.mem_write(u.reg_read(UC_ARM64_REG_X8), bytes(u.mem_read(s.position, 12))))))
        a = s.alloc(0x200); s.w(s.q(ACTOR_MGR), a); s.w(a, s.put(struct.pack('<Q', table(m90=lambda: seat)))); s.w(s.q(PRE_MGR), s.alloc(0x200))
        s.banc = s.alloc(0x200); s.w(s.q(BANC), s.banc); param = s.put(struct.pack('<Q', table(m0=lambda: 1, m98=s.visit))); s.maps = []
        for k in range(3): m = s.alloc(0x200); s.w(m + 0x150, param); s.maps.append(m)
        s.bag = s.alloc(0x20000); s.w(s.q(INVENTORY), s.bag); s.params = {}
        s.pause = s.alloc(0x100); s.w(s.q(PAUSE_MGR), s.pause); l = s.pauses = s.alloc(0x20 * len(PAUSES)); u.mem_write(s.pause, struct.pack('<I', len(PAUSES))); s.w(s.pause + 8, l); s.w(s.pause + 0x48, table(m0=lambda: s.log.append('paused %08x %d' % (s.x(1) & M32, s.x(2) & 1))))
        for k, h in enumerate(sorted(map(hash32, PAUSES))): u.mem_write(l + 0x20 * k + 8, struct.pack('<I', h))
        s.maker = s.put(struct.pack('<Q', table(m30=lambda: s.alloc(s.x(1))))); s.w(s.q(HEAP_MGR), s.q(s.q(HEAP_MGR)) or s.maker); [s.replace(a, lambda: 0) for a in (EVENT_SETTING, EVENT_ROW)]
        s.w(s.q(SCENE_MODULE), s.alloc(0x100)); s.scene = s.alloc(0x400); s.auto = s.alloc(0x400); s.boot = s.alloc(0x100); s.w(s.events + 0xb0, s.boot); u.mem_write(s.events + 0xb8, struct.pack('<I', 0x80)); running = s.put(struct.pack('<Q', table(m40=lambda: s.runs)))
        s.running = s.alloc(0x300); s.w(s.running + 0x220, running); s.list = s.alloc(0x10); s.current = s.alloc(0x1000); s.current_name = s.alloc(0x100); s.w(s.current + 8, s.current_name); u.mem_write(s.current + 0x10, struct.pack('<I', 0x80)); s.w(s.current + 0xeb8, s.list)
        # what is still to be made or deleted. Which models still load, and that no actor is left, does not come from the exe here
        s.proc = s.alloc(0x500); s.w(s.q(PROC_MGR), s.proc); s.busy = s.alloc(0x100); s.w(s.proc + 0x430, s.busy); s.renderer = s.alloc(0x700); s.w(s.q(s.q(PRE_MGR)) + 8, s.renderer); s.entities = s.alloc(3 * 0x2e0); u.mem_write(s.banc + 0x140, struct.pack('<I', 3)); s.w(s.banc + 0x148, s.entities)
        for a, f in {DELETE_ALL: lambda: s.log.append('delete all %d' % s.x(1)), NO_ACTORS: lambda: 1, MODELS_WAIT: lambda: 0}.items(): s.replace(a, f)
        for a, f in {DESTROY_MAP: lambda: s.log.append('no map'), DESTROY_GROUPS: lambda: 1, DESTROY_PARAM: lambda: s.w(s.banc + 0x28, 0), GET_BANC: lambda: 1, GET_PROP: lambda: s.main, END_TOGETHER: lambda: 0, REQUEST_EVENT: lambda: s.log.append('asked ' + s.cstr(s.q(s.x(1) + 0x1a90))),
                     GET_SCENE: lambda: s.scene, GET_AUTO_SAVE: lambda: s.auto}.items(): s.replace(a, f)
    def start_places(s, romfs):
        """BancBasedResourceMgr with the start places of the game's own files (0x7100e0b2d4), and the maps that are in them."""
        from mapreference import read, values
        a = s.alloc(0x1000); s.w(s.q(0x7104631658), a); s.starts = []; s.main = 0
        for k, f in enumerate(FIELDS[:4]):
            b = read(romfs, 'Banc/%s/StartPos/%s.startpos.byml' % (f, f)); root = struct.unpack_from('<I', b, 12)[0]; s.w(a + 200 + 16 * k, s.put(b)); s.u.mem_write(a + 208 + 16 * k, struct.pack('<IB', root, b[root])); s.starts += sorted({(f, m) for v in values(b).values() for m in v})
    def main_path(s, r, out):
        """The file of the map: one that has a start place, the same in another folder or written in another way, or none."""
        f, m = s.starts[r.next(len(s.starts))]; k = r.next(12); path = 'Work/Banc/%s/%s.bcett.byml' % (f, m)
        if k == 6: path = 'Work/Banc/%s/%s.bcett.byml' % (FIELDS[r.next(len(FIELDS))], m)
        if k > 6: path = [f + '/' + m + '.b', '/%s/%s' % (f, m), 'x/%s\\%s.b' % (f, m), 'x/%s/%sx.b' % (f, m), 'x\\%s/%s.b' % (f, m)][k - 7]
        s.main = 0 if r.next(9) == 0 else s.put(struct.pack('<Q', s.put(path.encode() + b'\0'))); out.append('main ' + (path if s.main else '')); return path
    def visit(s):
        """A GameBancParam is asked for a value by name."""
        v = s.x(1); n = s.cstr(s.q(s.q(v + 8)))
        if n in s.params: s.w(s.q(v + 0x10), s.params[n])
    def x(s, k): return s.u.reg_read(X[k])
    def trap(s, f): a = TRAP + 16 * len(s.traps); s.traps.append(f); return a
    def on_trap(s, u, a, z, ud): u.reg_write(X[0], (s.traps[a - TRAP >> 4]() or 0) & 0xffffffffffffffff)
    def replace(s, a, f): s.u.mem_write(a, P.code(0x58000050, 0xd61f0200) + struct.pack('<Q', s.trap(f)))     # Python instead of a function of the exe: ldr x16, #8; br x16
    def clear(s): u = s.u; end = s.q(s.heap + 0x40); u.mem_write(s.keep, bytes(end - s.keep)); s.w(s.heap + 0x40, s.keep)
    def index(s): h = s.x(1) & M32; return s.hashes.index(h) + 1 if h in s.hashes else -1
    def load(s, h):
        h &= M32
        if h not in s.hashes: return 0
        k = s.hashes.index(h) + 1; o = s.alloc(0x800); s.w(o, s.menu); s.u.mem_write(o + 0x170, b'\1'); s.w(o + 0x20, s.screens); s.u.mem_write(o + 0x138, struct.pack('<I', k)); s.w(s.array + 8 * k, o); s.u.mem_write(s.loaded, struct.pack('<I', s.i(s.loaded) | 1 << k)); s.w(o + 0xe8, s.alloc(0x200))
        for a in (0x1c0, 0x1c8, 0x1d0, 0x1e0, 0x1f0, 0x200): b = s.alloc(0x60); s.w(b, s.animator); s.w(o + a, b)
        return o
    def unload(s, h):
        h &= M32
        if h in s.hashes: k = s.hashes.index(h) + 1; s.w(s.array + 8 * k, 0); s.u.mem_write(s.loaded, struct.pack('<I', s.i(s.loaded) & ~(1 << k)))
    def unload_all(s): [s.unload(h) for h in s.hashes]
    def child(s): s.u.mem_write(s.x(0) + 0x1e, bytes([s.x(1) & 0xff])); return 1
    def parsed(s, k, t):
        """The node asks for a parameter: name, where its address goes."""
        n = s.cstr(s.q(s.x(1))); c = s.cells[k + n] = s.alloc(32); s.w(s.x(2), c | (k == 'o' and s.flagged)); s.asked.append((k, t, n, str(s.x(2) - s.node))); return 1
    def text(s, v): return s.put(v.encode() + bytes(16))

    # cells: what an input points to
    def write(s, cell, t, v):
        u = s.u
        if t == 'Int': u.mem_write(cell, struct.pack('<i', v))
        elif t == 'Bool': u.mem_write(cell, bytes([v]))
        elif t == 'Float': u.mem_write(cell, struct.pack('<I', v))
        elif t == 'Vector3': u.mem_write(cell, struct.pack('<3I', *v))
        elif t == 'String': s.w(cell, s.text(v))
        elif v is None: s.w(cell, 0)
        elif isinstance(v, tuple) and v[0] == 'map': s.w(cell, s.put(struct.pack('<Q', s.maps[v[1]])))
        elif isinstance(v, tuple):                                                             # a struct: found with the exe's own getter
            h = s.alloc(32); ok = s.call(G.GET_STRUCT, s.mgr, h, v[0]) if v[1] < 0 else s.call(G.GET_STRUCT_INDEX, s.mgr, h, v[0], v[1]); s.w(cell, h if ok & 1 else 0)
        else: s.w(cell, s.put(struct.pack('<Q', v)))
    def show(s, t, v): return bits(v) if t == 'Float' else ' '.join(map(bits, v)) if t == 'Vector3' else '-' if v is None else 'map %d' % v[1] if isinstance(v, tuple) and v[0] == 'map' else 'struct %08x %d' % v if isinstance(v, tuple) else '%08x' % v if t == 'Pointer' else str(v)
    def read(s, node, name, t, cell):
        if t == 'Int': return str(s.i(cell))
        if t == 'Bool': return str(s.b(cell))
        if t == 'Float': return bits(s.i(cell) & M32)
        if t == 'Vector3': return ' '.join(bits(s.i(cell + 4 * k) & M32) for k in range(3))
        p = s.q(cell)
        if t == 'String': return s.cstr(p) if p else ''
        if not p: return '-'
        if name == 'GameBancParam': p = s.q(p); return 'map %d' % s.maps.index(p) if p else '-'
        if node.endswith('DataStruct'): st = s.q(p); return 'struct %08x %d %d' % (s.structs[(st - s.structs[0][1]) // 0x20][0], s.i(p + 8), s.b(p + 0xc))
        return '%08x' % (s.i(p) & M32)

    def world_value(s, r, node, name, t):
        if name == 'GameBancParam': return ('map', r.next(3)) if r.next(6) else None
        if name in ('EventName', 'BootEventName'): return EVENT_NAMES[r.next(len(EVENT_NAMES))]
        if name == 'PauseType': return (PAUSES + ['nothing'])[r.next(6)]
        if name == 'ParamName': return 'There' if r.next(4) else 'Nothing'
    def world(s, r, node, out):
        """Changes what is around, by chance."""
        u = s.u
        if node in WORLD_MENUS:
            name = WORLD_MENUS[node]; h = hash32(name); s.unload(h); line = '-'
            if r.next(4): o = s.load(h); v = r.next(4), r.next(2), r.next(2); how = r.next(3) - 1; u.mem_write(o + 0x16d, struct.pack('<bB', how, v[0])); u.mem_write(o + 0x578, bytes([v[1]])); u.mem_write(o + 0x1b0, bytes([v[2]])); line = '%d %d %d %d' % (v[0], how, v[1], v[2])
            a, b, k = r.next(3) == 0, r.next(3) == 0, [0, 0x17, 0x32, 5][r.next(4)]; u.mem_write(s.bag + 0x1dba0, bytes([a])); u.mem_write(s.bag + 0x1fcbd, bytes([b])); u.mem_write(s.ui + 0x660, struct.pack('<I', k)); out.append('own %s %d %x %s' % (name, not a and not b, k, line)); return
        if 'Event' in node and 'Try' not in node:
            how, flags = r.next(4), sum(b for b in (1, 8, 0x4000) if r.next(3) == 0); name = EVENT_NAMES[1 + r.next(len(EVENT_NAMES) - 1)][:127]; kind = r.next(4); s.runs = how == 3
            s.w(s.events + 0x58, s.current if how else 0); u.mem_write(s.events + 0xa8, struct.pack('<I', flags)); u.mem_write(s.current_name, name.encode() + b'\0'); u.mem_write(s.running + 0x254, struct.pack('<I', kind)); s.w(s.list, s.running if how > 1 or r.next(2) else 0)
            u.mem_write(s.current + 0xeb0, struct.pack('<I', 1)); u.mem_write(s.current + 0xf18, struct.pack('<I', 0 if how > 1 or not s.q(s.list) else 1)); out.append('event %d %x %d %s' % (how, flags, kind, name if how else '-')); return
        if 'Pause' in node: return
        if node in ('SeqExecuteWaitCreateActor', 'SeqExecuteDeleteAllActor'):
            most = lambda n: 1 + r.next(2) if r.next(n) == 0 else 0; w = [most(14) for _ in range(6)]; maps = [(int(r.next(12) == 0) * (1 + r.next(4)), r.next(2)) for _ in range(3)]; state, flags = 6 if r.next(12) else r.next(7), (r.next(3) and 1) | (0x2000 if r.next(12) == 0 else 0) | (0x8000 if r.next(12) == 0 else 0)
            for a, v in zip((s.proc + 0x3d0, s.proc + 0x3e8, s.proc + 0x400, s.proc + 0x398), w): u.mem_write(a, struct.pack('<I', v))
            u.mem_write(s.busy + 0xe0, struct.pack('<2H', w[4], w[5])); u.mem_write(s.renderer + 0x600, struct.pack('<I', 0x20)); u.mem_write(s.place + 0x11c, struct.pack('<2I', flags, state))
            for k, (b, there) in enumerate(maps): u.mem_write(s.entities + 0x2e0 * k, bytes([there * 2])); u.mem_write(s.entities + 0x2e0 * k + 0x2d8, struct.pack('<I', b))
            out.append('waiting %x %d %s %s' % (flags, state, ' '.join(map(str, w)), ' '.join('%d%d' % m for m in maps))); return
        k = r.next(4) - 1; s.w(s.banc + 0x28, s.maps[k] if k >= 0 else 0)
        flags = r.next(3) * 7 | sum(b for b in (0x2000, 0x8000, 0x20000, 0x40000) if r.next(3) == 0); state = r.next(7); p = [FLOATS[r.next(8)] if r.next(3) else float('nan') for _ in range(3)]
        u.mem_write(s.place + 0x11c, struct.pack('<2I', flags, state)); u.mem_write(s.position, struct.pack('<3f', *p)); out.append('around %d %x %d %s' % (k, flags, state, ' '.join(bits(s.i(s.position + 4 * j) & M32) for j in range(3))))
    def world_state(s):
        u = s.u; f = s.i(s.events + 0xa8); m = s.q(s.banc + 0x28)
        return '= world %x %d %s map %d pos %s end %d save %d event %x %s pauses %s' % (s.i(s.place + 0x11c), s.i(s.place + 0x120), bits(s.i(s.place + 0xf4) & M32), s.maps.index(m) if m else -1, '-' if (s.i(s.position) & 0x7fffffff) > 0x7f800000 else ' '.join(bits(s.i(s.position + 4 * j) & M32) for j in range(3)),
            s.b(s.scene + 0x1c0) >> 4 & 1, s.i(s.auto + 0x14c) >> 3 & 1 ^ 1, f & 9, s.cstr(s.boot) or '-', ' '.join(str(s.i(s.pauses + 0x20 * k + 0x1c)) for k in range(len(PAUSES))))
    def button_case(s, r):
        """A menu with buttons, and nodes that wait for one or switch them on and off."""
        u = s.u; s.keep = s.q(s.heap + 0x40); o = s.alloc(0x400); s.w(o, s.screen_table); lay = s.alloc(0x100); s.w(lay, s.layout_table); s.anims = []; s.unload_all()
        for at in (0x70, 0x100, 0x118): s.w(o + at, o + at); s.w(o + at + 8, o + at)
        s.w(lay + 0x48, lay + 0x48); s.w(lay + 0x50, lay + 0x48); s.w(lay + 0x18, s.alloc(0x100)); s.w(lay + 0x80, o); s.w(o + 0x20, s.screens); s.w(o + 0x28, lay); s.w(o + 0x30, s.alloc(0x40)); u.mem_write(o + 0x138, struct.pack('<I', 1)); s.w(s.array + 8, o)
        u.mem_write(s.q(s.screens + 0x20) + 1, b'\1'); u.mem_write(o + 0x170, b'\1'); u.mem_write(o + 0x174, b'\xff'); u.mem_write(o + 0x16e, b'\2')
        for at in (0, 0x10, 0x20): u.mem_write(o + 0xb0 + at + (0 if at else 4), struct.pack('<I', 8)); s.w(o + 0xb8 + at, s.alloc(0x40))        # lists of what waits, of what was taken out and of what came after that one
        for k in range(8): s.w(s.q(o + 0xb8 + 0x20) + 8 * k, 1)
        view = s.alloc(0x200); s.w(o + 0xe8, view); u.mem_write(view + 0x138, struct.pack('<I', 1)); group = s.alloc(0x60); s.w(view + 0x30, group); u.mem_write(group + 0x40, struct.pack('<I', 2)); empty = lambda: (s.w(group + 8, group + 8), s.w(group + 0x10, group + 8)); empty()
        nodes = []; out = ['node Buttons']; arg = s.alloc(32)
        for k in range(1 + r.next(4)):
            t = 'SeqExecuteWaitScreenButtonInput' if r.next(3) else 'SeqOneShotSetEnableScreenButtonHitTest'; e = s.node = s.call(MAKE[t], s.maker); s.w(e + 8, s.alloc(0x100)); c = s.cells = {}; s.flagged = 1; s.asked = []; s.links = []; s.vcall(e, 0xc0); s.write(c['iScreenName'], 'String', NAMES[0]); nodes.append((t, e, c)); out.append('button node %s' % t)
        inside = [False] * len(nodes)
        for _ in range(4 + r.next(30)):
            j = r.next(len(nodes) + 2)
            if j < len(nodes):
                t, e, c = nodes[j]; waits = 'Wait' in t
                if not waits: v = r.next(2); s.write(c['iIsEnable'], 'Bool', v); s.vcall(e, 0xc8, arg); out.append('enter %d %d' % (j, v)); continue
                if not inside[j]: s.vcall(e, 0xc8, arg); u.mem_write(e + 0x18, struct.pack('<I', s.i(e + 0x18) & 0x3fffffff)); out.append('enter %d 0' % j); inside[j] = True
                elif r.next(3): s.vcall(e, 0xd0, arg); f = s.i(e + 0x18) >> 30 & 3; out.append('update %d' % j); out.append('= %d %s' % (f, s.read(t, 'InputButton', 'String', c['oInputButton']))); u.mem_write(e + 0x18, struct.pack('<I', s.i(e + 0x18) & 0x3fffffff))
                else: s.vcall(e, 0xd8, arg); out.append('leave %d' % j); inside[j] = False
            else:
                empty(); name = '-'
                if r.next(3) == 0 and s.i(group + 0x40) & 2:
                    name = ['Pa_Button_00', 'B', 'b' * 126, 'b' * 127, 'b' * 128, 'b' * 190][r.next(6)]; b = s.alloc(0x60); s.w(b + 0x18, s.text(name)); u.mem_write(b + 0x38, b'\5'); s.w(b + 8, group + 8); s.w(b + 0x10, group + 8); s.w(group + 8, b + 8); s.w(group + 0x10, b + 8)
                s.step = 1.0; u.mem_write(o + 0x178, struct.pack('<f', 1.0)); u.reg_write(UC_ARM64_REG_S0, 0x3f800000); s.vcall(o, 0x88); out.append('menu %s' % name); out.append('= %d' % (s.i(group + 0x40) >> 1 & 1))
        s.w(s.array + 8, 0); s.clear(); return out

    def value(s, r, node, name, t):
        if node in WORLD and t in ('String', 'Pointer'): return s.world_value(r, node, name, t)
        f = lambda: struct.unpack('<I', struct.pack('<f', FLOATS[r.next(8)] if r.next(2) else (r.next(401) - 200) / 8))[0]
        if name in ('GameDataFullName', 'GameDataName'):
            if s.member: return s.member[2]
            return s.flag[1]
        if name == 'ParentStruct': return s.member[:2] if s.member else None
        if name == 'GameDataIndex': return r.next(5) - 1
        if name == 'ScreenName': return s.screen
        if name in ('Path', 'BancParam'): return PATHS[r.next(len(PATHS))]
        if name == 'BaseString': return FORMATS[r.next(len(FORMATS))]
        if name == 'ResetType': return r.next(10)
        if name == 'Frame': return r.next(6)
        if name == 'Option': return r.next(5) - 1
        if name == 'Int': return [0, 7, -7, 123456, 42, -2147483648][r.next(6)]
        if t == 'Int': return r.next(7) - 3 if r.next(4) else [2147483647, -2147483648, 1000000][r.next(3)]
        if t == 'Bool': return r.next(2)
        if t == 'Float': return f()
        if t == 'Vector3': return (f(), f(), f())
        if t == 'String': return SHORT[r.next(len(SHORT))]
        if 'Mask' in name: return r.next(1 << 24)
        if s.choices_of and r.next(6): return s.choices_of[r.next(len(s.choices_of))]
        return r.next(4)

    def menus(s):
        out = []
        for k, n in enumerate(NAMES):
            o = s.q(s.array + 8 * k + 8)
            if o: out.append('%s %d %d %d' % (n, s.b(o + 0x16e), struct.unpack('<b', s.u.mem_read(o + 0x16d, 1))[0], s.b(o + 0x170)))
        return ', '.join(out)

    def case(s, r, node):
        base, params = s.table[node]; u = s.u; out = ['node ' + node]; s.log = []; s.member = None; s.choices_of = (); s.keep = s.q(s.heap + 0x40)
        n = 'Bool' if 'BoolExp' in node else next((t for t in ('BoolExp', 'Bool', 'Int', 'Float', 'Enum', 'Vector3', 'String16', 'String64', 'Struct') if 'GameData' + t in node), None)
        if n:
            l = s.pool['Exp' if 'BoolExp' in node else n]; s.flag = l[r.next(len(l))]
            if ('GetGameData' in node or 'SetGameData' in node) and s.members.get(n) and r.next(3): l = s.members[n]; m = l[r.next(len(l))]; s.member = m[0], r.next(m[3] + 2) - 1, m[1], m[2]
            if n == 'Enum': a = s.member[3] if s.member else s.flag[2]; s.choices_of = s.choices('Enum', a)
        if node not in WORLD and ('Screen' in node or 'Fade' in node):
            s.screen = NAMES[r.next(5)]; s.unload_all(); u.mem_write(s.ui + 0xc0c, bytes(0x84))
            for k, name in enumerate(NAMES[:4]):
                if r.next(3): o = s.load(s.hashes[k]); u.mem_write(o + 0x16d, struct.pack('<bBx?', *([[0, 0], [0, 1], [0, 2], [0, 3], [1, 0], [-1, 2], [-1, 1], [1, 3], [-4, 3], [2, 2]][r.next(10)]), r.next(2)))
            out.append('menus ' + s.menus())
        if node in WORLD:
            s.params = {}; u.mem_write(s.boot, bytes(0x100)); u.mem_write(s.scene + 0x1c0, b'\0'); u.mem_write(s.auto + 0x14c, bytes(4)); u.mem_write(s.place + 0xf4, struct.pack('<f', 300)); [u.mem_write(s.pauses + 0x20 * k + 0x1c, bytes(4)) for k in range(len(PAUSES))]; s.unload_all()
            for m in s.maps: u.mem_write(m + 0x164, struct.pack('<I', 1000))
            u.mem_write(s.place, bytes(0x28)); s.w(s.events + 0x58, 0); u.mem_write(s.events + 0xa8, bytes(4)); s.w(s.banc + 0x28, 0); u.mem_write(s.place + 0x11c, bytes(8)); u.mem_write(s.position, bytes(12))
            if 'FromGameBancParam' in node:
                f = lambda: struct.unpack('<I', struct.pack('<f', FLOATS[r.next(8)] if r.next(2) else (r.next(4001) - 2000) / 8))[0]
                for n, t in ([('TraverseBasePos', 'Vector3'), ('TraverseBaseRot', 'Float')] if 'StartPos' in node else [('There', {'Bool': 'Bool', 'S32': 'Int', 'String': 'String', 'Vector3f': 'Vector3'}[node[len('SeqQueryGet'):-len('FromGameBancParam')]])]):
                    if r.next(5): v = r.next(2) if t == 'Bool' else r.next(1000) - 500 if t == 'Int' else SHORT[r.next(len(SHORT))] if t == 'String' else f() if t == 'Float' else (f(), f(), f()); c = s.params[n] = s.alloc(0x10); s.write(c, t, v); out.append('param %s %s %s' % (n, t, s.show(t, v)))
            s.main = 0
            if 'StartPos' in node: s.main_path(r, out)
            s.world(r, node, out)
        repeats = r.next(2); out.append('repeats %d' % repeats)
        e = s.alloc(0x400); s.w(e, s.methods[node]); u.mem_write(e + 0x1e, b'\xff'); u.mem_write(e + 0x18, struct.pack('<I', 0x200000 if repeats != (base == 'query') else 0)); s.w(e + 8, s.alloc(0x100))
        if node in BUFFERS: o, size = BUFFERS[node]; s.w(e + o, e + o + (16 if size == 256 else 12)); u.mem_write(e + o + 8, struct.pack('<2I', 0, size) if size == 256 else struct.pack('<I', size))
        cells = s.cells = {}; s.flagged = r.next(4) != 0; out.append('flagged %d' % s.flagged); s.links = []; s.asked = []; s.node = e; s.vcall(e, 0xc0); children = [p[2] for p in params if p[0] == 'c']
        if s.links != children or set(s.asked) != {p for p in params if p[0] != 'c'}: raise Exception('the node table has other parameters: %s %s' % (s.asked, s.links))
        def give(p):
            k, t, name, _ = p; v = s.value(r, node, name, t); s.write(cells[k + name], t, v); out.append('%s %s %s' % (k, name, s.show(t, v)))
        for p in params:
            if p[0] in 'ip': give(p)
        def state(): 
            f = s.i(e + 0x18) & M32; out.append('= %d %x %d' % (f >> 30, s.b(e + 0x1f), s.b(e + 0x1e)) + ''.join(' ' + v for v in s.log)); s.log.clear()
            for k, t, name, o in params:
                if k == 'o': out.append('= %s %s' % (name, s.read(node, name, t, cells[k + name])))
            if node in WORLD: out.append(s.world_state())
            elif 'Screen' in node or 'Fade' in node: out.append('= menus ' + s.menus())
        arg = s.alloc(32)
        def pad():
            v = [r.next(1 << 20) if r.next(3) else 0 for _ in range(4)]; s.connected = r.next(5) != 0; out.append('pad %d %x %x %x %x' % (s.connected, *v)); u.mem_write(s.pad + 8, struct.pack('<3I', v[1], v[2], v[3])); u.mem_write(s.pad + 0x114, struct.pack('<I', v[0]))
        def step(slot, what):
            if node == 'SeqQueryControllerGetMask': pad()
            f = [0.0, 0.5, 1.0, 1.0, 1.5, 3.0][r.next(6)]; u.mem_write(s.vfr + 8, struct.pack('<f', f)); u.mem_write(arg, struct.pack('<4f', f, f, f, f)); out.append('%s %s' % (what, bits(struct.unpack('<I', struct.pack('<f', f))[0])))
            if slot == 0xc8 or s.b(e + 0x1f) & 4 == 0: s.vcall(e, slot, arg)                       # as Element::doUpdate does
            state()
        step(0xc8, 'enter')
        for _ in range(r.next(5) if node != 'SeqExecuteWaitCreateActor' else r.next(60)):
            ins = [p for p in params if p[0] == 'i' and p[2] not in ('ScreenName', 'GameDataFullName', 'GameDataName', 'ParentStruct')]
            if ins and r.next(2): give(ins[r.next(len(ins))])
            if node in WORLD:
                if r.next(2 if node != 'SeqExecuteWaitCreateActor' else 25) == 1: s.world(r, node, out)
                if r.next(6 if node != 'SeqExecuteWaitCreateActor' else 50) == 0: s.vcall(e, 0xd8, arg); out.append('leave'); step(0xc8, 'enter')
            elif ('Screen' in node or 'Fade' in node) and r.next(2):
                k = NAMES.index(s.screen); o = s.q(s.array + 8 * k + 8)
                if o: u.mem_write(o + 0x16d, struct.pack('<bB', *[[0, 0], [0, 1], [0, 2], [0, 3], [-1, 2]][r.next(5)])); out.append('menu ' + s.menus())
            step(0xd0, 'update'); u.mem_write(e + 0x18, struct.pack('<I', s.i(e + 0x18) & M32 | 2))
        if n and r.next(4) == 0 or 'Reset' in node: s.call(G.CALC, s.mgr); out.append('calc')
        s.clear(); return out

    def add_animator(s, layout, size):
        a = s.alloc(0x80); s.w(a, s.anim_table); d = s.alloc(0x10); s.u.mem_write(d + 8, struct.pack('<H', size)); s.w(a + 0x18, d); s.w(a + 0x58, layout); s.w(a + 0x40, a + 0x40); s.w(a + 0x48, a + 0x40); s.anims.append(a)
        return a
    def menu_case(s, r):
        u = s.u; s.call(G.CALC, s.mgr); s.keep = s.q(s.heap + 0x40); fade = r.next(3) == 0; name = 'LoadingFade_00' if fade else 'Title_00'; o = s.alloc(0x400); s.w(o, s.fade_table if fade else s.screen_table); lay = s.alloc(0x100); s.w(lay, s.layout_table); s.anims = []
        for at in (0x70, 0x100, 0x118): s.w(o + at, o + at); s.w(o + at + 8, o + at)                  # empty lists
        s.w(lay + 0x48, lay + 0x48); s.w(lay + 0x50, lay + 0x48); s.w(lay + 0x18, s.alloc(0x100)); s.w(lay + 0x80, o)
        s.w(o + 0x20, s.screens); s.w(o + 0x28, lay); s.w(o + 0x30, s.alloc(0x40)); u.mem_write(o + 0x138, struct.pack('<I', 1)); s.w(s.array + 8, o); u.mem_write(s.q(s.screens + 0x20) + 1, b'\xff'); u.mem_write(o + 0x170, b'\1'); u.mem_write(o + 0x174, b'\xff')
        sizes = [r.next(12) if r.next(5) else -1 for _ in range(2)] + ([r.next(12) for _ in range(5)] if fade else []); l = s.choices('Enum', s.flags['Enum'][s.where['Enum'][PATTERN]][1]); pattern = (PATTERNS + [v for v in l if v not in PATTERNS][:1])[r.next(3) % (len(l) if len(l) < 3 else 3)]; out = ['node Menu', 'sizes %s %s' % (name, ' '.join(map(str, sizes))), 'pattern %08x' % pattern]
        for at, n in zip((0x60, 0x68), sizes):
            if n >= 0: s.w(lay + at, s.add_animator(lay, n))
        shown = s.anims[:]
        if fade:
            for at, n in zip((0x1c0, 0x1d0, 0x1e0, 0x1f0, 0x200), sizes[2:]): s.w(o + at, s.add_animator(lay, n))
            shown = s.anims[:]; s.w(o + 0x1c8, s.add_animator(lay, 5)); u.mem_write(s.flags['Enum'][s.where['Enum'][PATTERN]][1] + 0x1c, struct.pack('<I', pattern)); s.w(s.fade_table + 0x128, s.q(s.screen_table + 0x128))     # before it is asked to close it only moves its texts
        for _ in range(4 + r.next(40)):
            k = r.next(12)
            if k == 0 or _ == 0: how = 1 + r.next(3); s.vcall(o, 0x28, how); out.append('open %d' % how)
            elif k == 1: how = [-1, -1, -4][r.next(3)]; s.vcall(o, 0x30, how); out.append('close %d' % how)
            elif k == 2 and fade: s.call(FADE_LEAVE, o); out.append('leave'); s.w(s.fade_table + 0x128, FADE_UPDATE)
            f = [0.5, 1.0, 1.0, 1.0, 1.5, 3.0][r.next(6)]; s.step = f; u.mem_write(o + 0x178, struct.pack('<f', f)); u.reg_write(UC_ARM64_REG_S0, struct.unpack('<I', struct.pack('<f', f))[0]); 
            if s.b(s.q(s.screens + 0x20) + 1) < 0x80: s.vcall(o, 0x88)                            # GameUIUpdateModule::calc leaves out those that are closed
            out.append('step %s' % bits(struct.unpack('<I', struct.pack('<f', f))[0])); out.append('= %d %d' % (s.b(o + 0x16e), struct.unpack('<b', u.mem_read(o + 0x16d, 1))[0]) + ''.join(' %s,%s,%d' % (bits(s.i(a + 0x20) & M32), bits(s.i(a + 0x50) & M32), s.b(a + 0x24)) for a in shown))
        s.w(s.array + 8, 0); s.clear(); return out

    def select_case(s, r):
        u, m = s.u, s.mgr; s.call(G.CALC, m); s.keep = s.q(s.heap + 0x40); e = s.node = s.alloc(0x400); s.w(e + 8, s.alloc(0x100)); u.mem_write(e + 0x1e, b'\xff'); s.links = []; s.asked = []; s.call(SELECT_PARSE, e); s.unload_all()
        out = ['node Selector', 'children ' + ' '.join(s.links)]; h = s.alloc(32); h2 = s.alloc(32)
        def flag(t, hash, v):
            if t == 'float': s.fcall(G.ONE['Float'][2], v, m, hash); v = struct.unpack('<I', struct.pack('<f', v))[0]
            else: s.call(G.ONE['Bool' if t == 'bool' else 'Enum'][2], m, v, hash)
            out.append('%s %08x %x' % (t, hash, v))
        def member(a, b, v): s.call(G.GET_STRUCT, m, h, a); s.call(G.IN_STRUCT['Bool'][1], m, v, h, b); out.append('member %08x %08x %d' % (a, b, v))
        def photo(k, v): s.call(G.GET_STRUCT, m, h, 0xf5666f7b); s.call(G.GET_MEMBER_INDEX, m, h2, h, 0xc86b238f, k); s.call(G.IN_STRUCT['Int'][1], m, v, h2, 0x01a2d418); out.append('photo %d %d' % (k, v))
        for f in SELECT_FLAGS: flag('bool', f, int(r.next(8 if f in SELECT_FLAGS[:4] else 3) == 0))
        member(0x060890b0, 0x70b65b14, int(r.next(5) == 0)); [member(0xade0ef78, a, int(r.next(4) == 0)) for a in (0xdc817e80, 0x8e370020, 0x7925b7d7, 0x4cfd5c91, 0x9297657b, 0x5d930d12)]
        for k in range(12): photo(k, r.next(2) and k)
        if r.next(2): photo(r.next(12), -1)
        for _ in range(2 + r.next(5)):
            for k in range(r.next(4)): flag('bool', SELECT_FLAGS[r.next(len(SELECT_FLAGS))], r.next(2))
            flag('enum', ABILITY, ABILITIES[r.next(3)]); flag('float', COUNTER, [0.0, 6.0, 6.5, 100.0][r.next(4)]); s.call(G.CALC, m)
            ui = sum(1 << b for b in (0x35, 0x36, 0x38, 0x23, 1, 2, 0x18) if r.next(8 if b != 0x38 else 2) == 0); can = r.next(4) != 0; event, asked = r.next(8) == 0, r.next(6) == 0
            pad = [0, 0, 1, 0x4000, 0x4001, 0x200, 0x400, 0x440, 0x240, 0x10, 0x2000, 0x2010][r.next(12)]; up = [0, 0x2000, 1][r.next(3)]; on = r.next(8) != 0
            s.w(s.ui + 0x610, ui); u.mem_write(s.ui + 0x659, bytes([can])); s.w(s.events + 0x58, s.ui if event else 0); u.mem_write(s.events + 0xa8, struct.pack('<I', 0x4000 if asked else 0)); u.mem_write(s.pad + 8, struct.pack('<2I', pad, up)); s.connected = on
            for name in NAMES[5:8]:
                k = hash32(name); s.unload(k)
                if name != NAMES[7] or r.next(4): u.mem_write(s.load(k) + 0x16e, bytes([0 if r.next(5) == 0 else 2]))
            out.append('calc'); out.append('select %x %d %d %d %d %x %x %s' % (ui, can, event, asked, on, pad, up, ' '.join(str(s.b(s.q(s.array + 8 * s.index_of(n)) + 0x16e)) if s.q(s.array + 8 * s.index_of(n)) else '-' for n in NAMES[5:8])))
            s.call(SELECT, e); s.call(G.CALC, m); s.call(G.ONE['Float'][0], m, s.o, COUNTER); f = s.i(s.o) & M32; s.call(G.ONE['Bool'][0], m, s.o, 0x62c0fa3a)
            out.append('= %d %d %s %s %d' % (s.b(e + 0x1e), s.b(e + 0x21), s.b(e + 0x20) if s.b(e + 0x21) else '-', bits(f), s.b(s.o)))
        s.unload_all(); s.clear(); return out
    def index_of(s, name): return NAMES.index(name) + 1

    def check_table(s):
        """Has every class ask for its parameters and compares that with the node table."""
        good = 0; s.flagged = 0
        for node, (_, params) in s.table.items():
            s.keep = s.q(s.heap + 0x40); e = s.node = s.alloc(0x1000); s.w(e, s.methods[node]); s.w(e + 8, s.alloc(0x100)); s.cells = {}; s.links = []; s.asked = []
            try: s.vcall(e, 0xc0); why = None if s.links == [p[2] for p in params if p[0] == 'c'] and sorted(s.asked) == sorted(p for p in params if p[0] != 'c') else '%s %s, the table has %s' % (s.asked, s.links, params)
            except Exception as x: why = str(x)
            if why: print('node table:', node, why)
            good += why is None; s.clear()
        print('node table: %d of %d classes ask for what it says' % (good, len(s.table)), flush=True)

NODES = '''QueryMathAddS32 SeqCalcSavePlayerForward SeqExecuteAddNonStructGameDataFloat SeqExecuteCloseAndUnloadScreen SeqExecuteCloseScreen SeqExecuteEventFadeOut SeqExecuteGenericDummyAction
SeqExecuteGenericWaitFrame SeqExecuteLoadAndOpenScreen SeqExecuteOpenLoadingFade SeqExecuteOpenScreen SeqExecuteResetGameData SeqExecuteResetGameDataAllForDebug SeqOneShotAddNonStructGameDataInt SeqOneShotCloseScreen
SeqOneShotEnd SeqOneShotLoadScreen SeqOneShotOpenScreen SeqOneShotSetGameDataBool SeqOneShotSetGameDataEnum SeqOneShotSetGameDataFloat SeqOneShotSetGameDataInt SeqOneShotSetGameDataString64 SeqOneShotSetGameDataVector3
SeqOneShotSetNonStructGameDataBool SeqOneShotSetNonStructGameDataEnum SeqOneShotSetNonStructGameDataFloat SeqOneShotSetNonStructGameDataInt SeqOneShotSetNonStructGameDataString16 SeqOneShotSetNonStructGameDataString64
SeqOneShotSetNonStructGameDataVector3 SeqOneShotSetScreenVisible SeqOneShotUnloadAllScreens SeqOneShotUnloadScreen SeqQueryCalcStringHashMurMur3 SeqQueryControllerGetMask SeqQueryControllerHoldMaskChecker SeqQueryControllerTrigMaskChecker
SeqQueryExtractFileName SeqQueryGenericConcatString SeqQueryGetGameDataBool SeqQueryGetGameDataEnum SeqQueryGetGameDataFloat SeqQueryGetGameDataInt SeqQueryGetGameDataStruct SeqQueryGetGameDataVector3 SeqQueryGetGameFrameStepRate
SeqQueryGetNonStructGameDataBool SeqQueryGetNonStructGameDataBoolDirect SeqQueryGetNonStructGameDataBoolExp SeqQueryGetNonStructGameDataEnum SeqQueryGetNonStructGameDataFloat SeqQueryGetNonStructGameDataInt
SeqQueryGetNonStructGameDataIntDirect SeqQueryGetNonStructGameDataString16 SeqQueryGetNonStructGameDataString64 SeqQueryGetNonStructGameDataStruct SeqQueryGetNonStructGameDataVector3 SeqQueryInvertBool SeqQueryIsEqualU32
SeqQueryIsExistScreen SeqQueryLogicalConjunction SeqQueryLogicalDisjunction SeqQueryMathLessF32 SeqQueryMathLessS32 SeqQueryStringFormatInt SeqSelectorMathCompareInt SeqSelectorScreenOpenCloseState SeqSelectorU32
SeqOneShotRequestCloseLoadingFade'''.split() + WORLD

def main():
    prefix, file, table, romfs, output = sys.argv[1:6]; count = int(sys.argv[6]) if len(sys.argv) > 6 else 12000; first = int(sys.argv[7]) if len(sys.argv) > 7 else 1
    P.load_image(prefix); t0 = time.time()
    T = {}
    for l in open(table, encoding='utf8'):
        if l[0] != '#': p = l.rstrip('\n').split('\t'); T[p[0]] = p[3], [] if p[5] == '-' else [tuple(x.split(':')) for x in p[5].split(' ')]
    V = method_tables(T)
    e = Steps(open(file, 'rb').read(), T, V); e.start_places(romfs); find = preimages(); e.hashes = [hash32(n) for n in NAMES]; e.check_table()
    r = Script(0x5e9); named = lambda h: find(h); e.pool = {}; e.members = {}
    for t in ('Bool', 'Int', 'Float', 'Enum', 'Vector3', 'String64'):
        l = []
        for k in (t, t, t, t + 'Array', t + 'Array'): f = e.flags[k]; h, a = f[r.next(len(f))]; l.append((h, named(h), a if k == t else e.flags['Enum'][0][1]))
        e.pool[t] = l + [(1, 'nothing', e.flags['Enum'][0][1])]
    e.pool['String16'] = [(1, 'nothing', 0)]; e.pool['Exp'] = [(h, named(h), 0) for h, a in [e.exps[r.next(len(e.exps))] for _ in range(8)]]; e.pool['Struct'] = [(h, named(h), 0) for h, a in [e.structs[r.next(len(e.structs))] for _ in range(6)]]
    order = list(range(len(e.structs)))
    for k in range(len(order)): j = r.next(len(order)); order[k], order[j] = order[j], order[k]
    for k in order:                                                                                 # structs with a member of each kind
        h, a = e.structs[k]; cap, mem = e.i(a + 0x14), e.q(a + 8); raw = struct.unpack('<%dI' % (2 * cap), e.u.mem_read(mem, 8 * cap)) if cap else ()
        for j in range(cap):
            if not raw[2 * j]: continue
            t = next((t for t in ('Bool', 'Int', 'Float', 'Enum', 'Vector3', 'String64', 'Struct') if raw[2 * j + 1] in e.where[t]), None)
            if t and len(e.members.setdefault(t, [])) < 4 and all(m[0] != h for m in e.members[t]): e.members[t].append((h, named(raw[2 * j]), e.flags[t][e.where[t][raw[2 * j + 1]]][1] if t != 'Struct' else 0, max(0, min(3, e.i(a + 0x18)))))
    print('ready in %.0f s' % (time.time() - t0), {t: len(l) for t, l in e.members.items()}, flush=True)
    with gzip.open(output, 'wt', encoding='utf8', newline='\n') as f:
        for k in range(count):
            node = NODES[(first + k) % len(NODES)]
            try: l = e.menu_case(Script((first + k) * 0x9e3779b1)) if k % 12 == 11 else e.button_case(Script((first + k) * 0x9e3779b1)) if k % 12 == 8 else e.select_case(Script((first + k) * 0x9e3779b1)) if k % 12 == 5 else e.case(Script((first + k) * 0x9e3779b1), node)
            except Exception as x: print(first + k, node, x, flush=True); e.clear(); continue
            f.write('case %d\n' % (first + k)); f.write(''.join(x + '\n' for x in l))
    print('done', '%.0f s' % (time.time() - t0), e.unknown)

def hash32(t):
    d = t.encode(); h = 0; rot = lambda v, r: (v << r | v >> 32 - r) & M32
    for i in range(0, len(d) // 4 * 4, 4): h ^= rot(struct.unpack_from('<I', d, i)[0] * 0xcc9e2d51 & M32, 15) * 0x1b873593 & M32; h = (rot(h, 13) * 5 + 0xe6546b64) & M32
    t = d[len(d) // 4 * 4:]
    if t: h ^= rot(int.from_bytes(t, 'little') * 0xcc9e2d51 & M32, 15) * 0x1b873593 & M32
    h ^= len(d); h ^= h >> 16; h = h * 0x85ebca6b & M32; h ^= h >> 13; h = h * 0xc2b2ae35 & M32; return h ^ h >> 16

if __name__ == '__main__': main()
