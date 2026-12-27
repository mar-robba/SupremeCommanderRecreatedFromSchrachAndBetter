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
}

/// <summary>
/// (Track C, S2) Which pose nodes of a CAD model are bones on the card (rendering.md "CAD models"). The animator still poses every node
/// (<see cref="CadPose"/>: a node's matrix already contains its parents'), so a vertex needs only the matrix of one node: the bones are a
/// selection of the nodes, and muzzles, jets and markers go on reading all of them. A node without pieces gets no bone (the inner half of a
/// cardan joint: two joints on one pivot end in one bone with no special case). Scale-free, pure and immutable.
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

    public static CadSkeleton Of(CadAsset a)
    {
        int count = a.Nodes.Length;
        var boneOfNode = new int[count];
        var fate = new CadJointFate[count];
        var reason = new string[count];
        var nodeOfBone = new List<int>();
        for (int n = 0; n < count; n++)
        {
            CadNode node = a.Nodes[n];
            if (node.Pieces.Length == 0)
            {
                (boneOfNode[n], fate[n]) = (-1, CadJointFate.Merged);
                reason[n] = node.IsRoot ? "no static geometry" : "no geometry of its own: its motion reaches its children in their matrices";
                continue;
            }
            boneOfNode[n] = nodeOfBone.Count;
            nodeOfBone.Add(n);
            fate[n] = CadJointFate.Kept;
            reason[n] = node.IsRoot ? "the static hull" : node.Kind == CadJointKind.Rotation ? "turns" : "slides";
        }
        return new CadSkeleton(boneOfNode, [.. nodeOfBone], fate, reason);
    }
}
