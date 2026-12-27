using MSysEngineSharp.Actors;

namespace MSysEngineSharp.AI;

/// <summary>What the functions Actor.Pos, Actor.HomePos, Actor.Right, Actor.Up and Actor.Forward of expressions ask the actor for.</summary>
public interface IAIActor
{
    Transform Transform { get; }
    Transform HomeNow { get; }
}
