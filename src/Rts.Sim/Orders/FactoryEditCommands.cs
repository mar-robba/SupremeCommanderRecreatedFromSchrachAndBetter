using Rts.Sim.Core;

namespace Rts.Sim.Orders;

/// <summary>(M6) Factory queue edits of <see cref="FactoryEditCommand"/> (I2's queue gestures). The queue is a flat list
/// of blueprint indices, one per unit (<see cref="World.FactoryState.Queue"/>); the UI groups runs of equal entries.
/// Append new values at the END.</summary>
public enum FactoryEdit : byte
{
    /// <summary>Insert <c>Count</c> × <c>BlueprintIndex</c> at the front (after the unit being built, which goes on).</summary>
    InsertFront,
    /// <summary>Move the entry at <c>Index</c> to position <c>ToIndex</c> (the unit being built stays first).</summary>
    Move,
    /// <summary>The run of equal entries holding <c>Index</c> becomes <c>Count</c> long (0 removes it; removing the
    /// unit being built cancels it with a refund, as <see cref="FactoryDequeueCommand"/> does).</summary>
    SetCount,
}

/// <summary>(M6) Edits the build queues of the army's factories. Executed by <see cref="Systems.FactorySystem.Edit"/>;
/// a factory that cannot build the blueprint (InsertFront) or whose queue lacks the index is skipped.</summary>
public sealed record FactoryEditCommand(int Army, UnitHandle[] Factories, FactoryEdit Op, int Index, int ToIndex,
    int BlueprintIndex, int Count) : Command(Army);
