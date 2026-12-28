using MSysROMSharp.Actor;
using MSysROMSharp.Banc;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.GameData;
using MSysEngineSharp.Maps;
using MSysROMSharp.Hashing;

namespace MSysEngineSharp.Game.Maps;

/// <summary>What TotK takes from the maps for its actors (the functions in the settings of the BancModule, mostly InitPreActorMapData, 0x7100770cf0).</summary>
public sealed class MapFiller(ActorMgr actors, ActorPresenceJudge judge) : IMapGame
{
    private static readonly uint SageOfFireFlag = Murmur3.Hash("SageOfFire_IsAfter_TouchSecretStone_Exp");
    // lists of the save data, by the number of the map: the bits 5 to 7 of the judge
    private static readonly uint[] Lists = [0xce0c4dfe, 0x9c549e51, 0xed6b585d]; private const ulong NoFrame = 0xee2c180b55c35591;
    // the actors that also calculate while the game loads
    private static readonly HashSet<ulong> LoadingPause = [0x489c63d289b18e4, 0x930a56eb0aae550, 0x10bb5ae5293cc5e8, 0x126b36e1d7280835, 0x17087f0738e506fa, 0x198d311897942a22, 0x413b2fa68102e320, 0x66a6a58e353840f6,
        0x8979892f05965178, 0x89d6b0175ebf92f4, 0x8e0cc9b0a09c7253, 0x9b24a489025ffe06, 0x9d23ec01dc6946fb, 0xa69a3fd72a90db89, 0xae077eae423ef0fb, 0xb0f33908b2f6dbd4,
        0xb22cc9f3e50e6816, 0xbe273027b96daa53, 0xbf8719e1541cbe71, 0xcd91999ebb15fb0d, 0xde40929136416f9a, 0xe11c578b2e517ee8, 0xf6f8fa99abb168f0, 0xfb600d4810679902];
    private BancLoadMgr? _maps;

    /// <summary>The game data. Null: nothing in it counts.</summary>
    public Func<GameDataMgr?>? Data { get; init; }
    /// <summary>The loader of the scene that is there now.</summary>
    public BancLoadMgr? Maps { get => _maps; set { _maps = value; judge.Maps = value?.Maps; judge.Loader = value; } }

    private bool HasTag(ActorInfo info, string tag) => actors.Infos?.HasTag(info.Name, tag) == true;
    private void Missing(string what) => actors.System.StandIns.Report("maps: " + what);
    private static bool Is(ActorInfo i, ActorInfoFlags f) => (i.Flags & f) != 0;

    public void Fill(BancEntity map, BancActor a, PreActor p)
    {
        var data = Data?.Invoke(); var info = p.Info; uint judged = (uint)p.Judge;
        if (Is(info, ActorInfoFlags.IsRespawn) && p.Hash != 0 && data?.TryGetKey(p.Hash, out bool gone) == true) { judged |= 8; if (gone) { var old = p.Flags; p.Flags |= PreActorFlags.HeldBack; if ((old & PreActorFlags.OffReasons) == 0) actors.Disable(p); } }
        if (HasTag(info, "IsCopyPresenceAtTakeOverPreActor")) p.MoreFlags |= 0x1000;
        if ((p.Hash ^ 2) != 0 && data?.TryGetKey(p.Hash ^ 2, out _) == true) judged |= 0x10;
        for (int i = 0; i < Lists.Length; i++) if (data != null && data.TryGetStruct(Lists[i], out var list) && data.TryGet(GameDataType.Bool, list, a.GameDataHash, out bool _)) judged |= 0x20u << i;
        if (judge.ShowsAll) p.Flags &= ~PreActorFlags.IsNotTurnToActor;
        bool value = false;
        if (HasTag(info, "DeleteAfterClearedSageOfFire"))
        {
            data?.TryGetBoolExp(SageOfFireFlag, out value); p.PresenceFlag = SageOfFireFlag; SetAbsent(p, value); judged = judged & ~4u | 3;
        }
        else if (a.Presence is { FlagName.Length: > 0 } s)
        {
            bool found = data?.TryGet(GameDataType.Bool, s.Hash, out value) == true, exp = !found && data?.TryGetBoolExp(s.Hash, out value) == true;
            if (found || exp) { p.PresenceFlag = s.Hash; SetAbsent(p, value == s.IsNegation); judged = judged & ~7u | (exp ? 1u : 0) | (s.IsNegation ? 2u : 0) | (s.IsCheckLazy ? 4u : 0); }
        }
        uint more = p.MoreFlags & 0xff71 | (a.IsLevelSensorTarget ? 0x80u : 0) | (uint)a.RigidBodyShapeType << 1 & 0xe;
        if (a.IsNewVersion) p.TraverseKinds |= 0x20; if (a.IsTurnActorNearEnemy) more |= 0x200;
        judged &= ~(uint)PreActorJudge.IsAway; if (a.IsPhysicsStable) more |= 0x100; if (a.IsForceActive) more |= 0x2000; if (a.IsInWater) more |= 0x400; p.ExtraRadius = a.CreateRadius;
        if (a.IsMiasmaSwarmCulling) more |= 0x20; if (a.IsShortCreateRadiusInHeavy) more |= 0x10;
        p.Judge = (PreActorJudge)(judged & 0x3fffff | (uint)Math.Min(map.Index, 0x3ff) << 22);
        if (Maps is { } maps)
        {
            var f = maps.Maps.GetFlag(p); bool isStatic = (f.Value >> 8 & 1) == 0;
            switch (f.Kind)
            {
                case PlacementFlag.Sky when isStatic && HasTag(info, "MergedActorUnifiedPrefab"): if (maps.Skies.ElementAtOrDefault(f.Index) is { Merged.Count: < 0x80 } sky) sky.Merged.Add(p); p.Flags |= (PreActorFlags)4; break;
                case PlacementFlag.Section when HasTag(info, "LargeDungeonFar"): maps.AddFarDungeon(p); break;
                case PlacementFlag.LargeDungeon when HasTag(info, "LargeDungeonFrame") && p.Hash != NoFrame: more |= 0x40; maps.AddDungeonFrame(p); break;
                case PlacementFlag.Prefab or PlacementFlag.Other: p.Hash |= 0xffffffff; break;
            }
            if (maps.Forest == 2 && (p.TraverseKinds & 2) != 0) p.Flags |= PreActorFlags.IsNotTurnToActor;
        }
        if (Dragons.Dragons.Contains((info.Name, a.Name))) { p.Flags |= (PreActorFlags)4; p.Judge |= (PreActorJudge)0x40000; Missing("the dragons, which have a manager of their own"); }
        if (Dragons.Others.Contains((info.Name, a.Name))) p.Flags |= (PreActorFlags)4;
        if (LoadingPause.Contains(p.Hash)) { p.TraverseKinds |= 4; more |= 0x4000; }
        p.MoreFlags = more; judge.Format(p);
    }
    private void SetAbsent(PreActor p, bool absent)
    {
        var old = p.Flags & PreActorFlags.OffReasons;
        if (absent) { p.Flags |= PreActorFlags.Absent; if (old == 0) actors.Disable(p); } else { p.Flags &= ~PreActorFlags.Absent; if (old == PreActorFlags.Absent) actors.Enable(p); }
    }
    // DragonInfoList and GroupActorList of the DragonMgrParam (component 2 of the scene): the name of the actor, and the one that the map gives it
    private (HashSet<(string, string)> Dragons, HashSet<(string, string)> Others) Dragons => _dragons ??= (Read("DragonInfoList"), Read("GroupActorList")); private (HashSet<(string, string)>, HashSet<(string, string)>)? _dragons;
    private HashSet<(string, string)> Read(string list)
    {
        const string file = "Scene/Component/DragonMgrParam/Default.game__scene__DragonMgrParam.bgyml"; var r = actors.System.Resources; if (!r.Exists(file)) return [];
        return r.LoadGeneralFormat(file).MergedWithDefaults[list] is { IsArray: true } l ? [.. l.AsArray.Select(e => (e["FileName"]?.Value as string ?? "", e["InstanceName"]?.Value as string ?? ""))] : [];
    }

    /// <summary>ActorAIGroup::create (0x71007df788).</summary>
    public ActorAIGroup CreateGroup(BancEntity map, BancAIGroup group, int index) { Missing("the AI that groups of actors share"); return new(map.Set, index) { Hash = group.Hash }; }
}

/// <summary>What the actors ask the game data.</summary>
public sealed class ActorGameData(Func<GameDataMgr?> data) : IActorGameData, IPlacementSave
{
    public bool? GetBool(uint nameHash, bool exp) => data() is { } d && (exp ? d.TryGetBoolExp(nameHash, out bool v) : d.TryGet(GameDataType.Bool, nameHash, out v)) ? v : null;
    public void SetBool(uint nameHash, bool value) => data()?.Set(GameDataType.Bool, nameHash, value);
    public int? GetInt(uint nameHash) => data() is { } d && d.TryGet(GameDataType.Int, nameHash, out int v) ? v : null;
    public bool? IsGone(ulong hash) => data() is { } d && d.TryGetKey(hash, out bool v) ? v : null;
}
