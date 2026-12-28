using System.Globalization;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, S2) What became of a pose node in the game's skeleton (<see cref="CadSkeleton"/>).</summary>
public enum CadJointFate
{
    /// <summary>A bone of its own.</summary>
    Kept,
    /// <summary>No bone: it carries no geometry, and its motion reaches its children through their own matrices.</summary>
    Merged,
    /// <summary>No bone: its surfaces are round about its own axis, so its turning cannot be seen; its pieces hang on its parent's bone.</summary>
    Welded,
    /// <summary>A bone of its own that a <see cref="CadChannel"/> moves with others.</summary>
    Shared,
}

/// <summary>
/// (Track C, S2) Which pose nodes of a CAD model are bones on the card (rendering.md "CAD models"). The animator still poses every node
/// (<see cref="CadPose"/>: a node's matrix already contains its parents'), so a vertex needs only the matrix of one node: the bones are a
/// selection of the nodes, and muzzles, jets and markers go on reading all of them. A node without pieces gets no bone (the inner half of a
/// cardan joint: two joints on one pivot end in one bone with no special case). A rotation joint whose turning cannot be seen
/// (<see cref="CadRoundness"/>) is welded to its parent. Scale-free, pure and immutable.
/// </summary>
public sealed class CadSkeleton
{
    /// <summary>Node → the bone its pieces hang on; −1: it has none.</summary>
    public readonly int[] BoneOfNode;
    /// <summary>Bone → the node whose matrix it is; in node order, so parents come before their children.</summary>
    public readonly int[] NodeOfBone;
    public readonly CadJointFate[] Fate;
    /// <summary>By node: why, in a few words (the report's text).</summary>
    public readonly string[] Reason;

    public int Bones => NodeOfBone.Length;

    CadSkeleton(int[] boneOfNode, int[] nodeOfBone, CadJointFate[] fate, string[] reason) => (BoneOfNode, NodeOfBone, Fate, Reason) = (boneOfNode, nodeOfBone, fate, reason);

    /// <summary>A welded joint's pieces follow its parent's matrix. So it must be round about its own axis and about that of every welded joint
    /// above it, whose turning its pieces lose as well; otherwise it keeps its bone.</summary>
    public static CadSkeleton Of(CadAsset a)
    {
        int count = a.Nodes.Length;
        var owner = new int[count]; // whose matrix a node's pieces follow
        for (int n = 0; n < count; n++)
        {
            CadNode node = a.Nodes[n];
            owner[n] = n;
            if (node.IsRoot || node.Kind != CadJointKind.Rotation || node.Pieces.Length == 0) continue;
            bool round = CadRoundness.IsRound(a, node.Pieces, node.PivotMm, node.Axis);
            for (int up = node.Parent; round && owner[up] != up; up = a.Nodes[up].Parent)
                round = CadRoundness.IsRound(a, node.Pieces, a.Nodes[up].PivotMm, a.Nodes[up].Axis);
            if (round) owner[n] = owner[node.Parent];
        }

        var used = new bool[count];
        for (int n = 0; n < count; n++) used[owner[n]] |= a.Nodes[n].Pieces.Length > 0;
        var nodeOfBone = new List<int>();
        var bone = new int[count];
        for (int n = 0; n < count; n++)
        {
            bone[n] = used[n] ? nodeOfBone.Count : -1;
            if (used[n]) nodeOfBone.Add(n);
        }

        var shared = new string?[count];
        foreach (CadChannel c in CadChannels.Of(a))
            foreach (CadMember m in c.Members) shared[m.Node] = string.Create(CultureInfo.InvariantCulture, $"channel {c.Name}, {m.Ratio:F5} deg/{c.Unit}");
        var (boneOfNode, fate, reason) = (new int[count], new CadJointFate[count], new string[count]);
        for (int n = 0; n < count; n++)
        {
            CadNode node = a.Nodes[n];
            boneOfNode[n] = node.Pieces.Length > 0 ? bone[owner[n]] : -1;
            if (owner[n] != n)
                (fate[n], reason[n]) = (CadJointFate.Welded, $"round about its own axis: on the bone of {Called(a, owner[n])}" + (shared[n] is { } c ? $" ({c})" : ""));
            else if (!used[n])
                (fate[n], reason[n]) = (CadJointFate.Merged, node.IsRoot ? "no static geometry" : "no geometry of its own: its motion reaches its children in their matrices");
            else if (shared[n] is { } c)
                (fate[n], reason[n]) = (CadJointFate.Shared, c);
            else
                (fate[n], reason[n]) = (CadJointFate.Kept, node.IsRoot ? "the static hull" : node.Pieces.Length == 0 ? "carries the welded pieces of a child" : node.Kind == CadJointKind.Rotation ? "turns, and it can be seen" : "slides");
        }
        return new CadSkeleton(boneOfNode, [.. nodeOfBone], fate, reason);
    }

    static string Called(CadAsset a, int n) => n == 0 ? "the hull" : a.Nodes[n].Name;
}
