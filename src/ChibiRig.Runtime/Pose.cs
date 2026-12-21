namespace ChibiRig;

/// <summary>뼈 하나의 자세값. 기본 자세는 회전 0, 이동 0, 크기 1.</summary>
public struct BonePose
{
    public float Rotate;
    public float Tx, Ty;
    public float Sx, Sy;

    public static readonly BonePose Identity = new() { Sx = 1, Sy = 1 };
}

/// <summary>한 순간의 자세: 뼈마다 자세값, 칸마다 끼워진 그림.</summary>
public sealed class ChibiPose
{
    public BonePose[] Bones { get; }
    public string?[] SlotAttachments { get; }
    /// <summary>그리는 순서: 앞 → 뒤의 칸 번호. 처음에는 0, 1, 2 …(캐릭터의 칸 순서).</summary>
    public int[] DrawOrder { get; }

    public ChibiPose(int boneCount, int slotCount)
    {
        Bones = new BonePose[boneCount];
        SlotAttachments = new string?[slotCount];
        DrawOrder = new int[slotCount];
    }

    /// <summary>기본 자세.</summary>
    public static ChibiPose Setup(ChibiCharacter c)
    {
        var p = new ChibiPose(c.Bones.Count, c.Slots.Count);
        p.Reset(c);
        return p;
    }

    public void Reset(ChibiCharacter c)
    {
        for (int i = 0; i < Bones.Length; i++) Bones[i] = BonePose.Identity;
        for (int i = 0; i < SlotAttachments.Length; i++) SlotAttachments[i] = c.Slots[i].Attachment;
        for (int i = 0; i < DrawOrder.Length; i++) DrawOrder[i] = i;
    }

    /// <summary>
    /// 칸 번호 → 순서 값(front · back · above:칸)을 받아 <see cref="DrawOrder"/> 를 다시 짜요.
    /// 같은 곳으로 간 칸끼리는 원래 앞뒤를 지켜요. above 가 가리키는 칸이 없으면 안 옮겨요.
    /// 가리키는 칸도 above 로 옮겨졌으면 그 칸이 간 자리를 따라가요(사슬). 서로 물고 도는 것은 안 옮겨요.
    /// </summary>
    public void ApplyOrder(ChibiCharacter c, IReadOnlyDictionary<int, string> moves)
    {
        int n = DrawOrder.Length;
        for (int i = 0; i < n; i++) DrawOrder[i] = i;
        if (moves.Count == 0) return;
        var anchors = new Dictionary<int, int>();
        var front = new List<int>();
        var back = new List<int>();
        for (int i = 0; i < n; i++)
        {
            if (!moves.TryGetValue(i, out string? v)) continue;
            if (v == OrderTrack.Front) front.Add(i);
            else if (v == OrderTrack.Back) back.Add(i);
            else if (v.StartsWith(OrderTrack.AbovePrefix))
            {
                int target = c.SlotIndex(v[OrderTrack.AbovePrefix.Length..]);
                if (target >= 0 && target != i) anchors[i] = target;
            }
        }
        // 서로 물고 도는 사슬(a → b → a)에 든 칸은 안 옮겨요.
        if (anchors.Count > 1)
        {
            var looped = new List<int>();
            foreach (int start in anchors.Keys)
            {
                int at = start;
                for (int step = 0; step <= anchors.Count && anchors.TryGetValue(at, out int next); step++)
                {
                    at = next;
                    if (at == start) { looped.Add(start); break; }
                }
            }
            foreach (int i in looped) anchors.Remove(i);
        }
        if (front.Count + back.Count + anchors.Count == 0) return;
        var list = new List<int>(n);
        list.AddRange(front);
        for (int i = 0; i < n; i++)
            if (!front.Contains(i) && !back.Contains(i) && !anchors.ContainsKey(i)) list.Add(i);
        list.AddRange(back);
        // 가리키는 칸이 이미 놓인 것부터 차례로 끼워요(사슬은 여러 번 돌아야 다 놓여요).
        while (anchors.Count > 0)
        {
            int before = anchors.Count;
            for (int i = 0; i < n; i++)
            {
                if (!anchors.TryGetValue(i, out int target)) continue;
                int at = list.IndexOf(target);
                if (at < 0) continue;
                list.Insert(at, i);
                anchors.Remove(i);
            }
            if (anchors.Count == before) break;
        }
        list.CopyTo(DrawOrder);
    }
}

public static class Skeleton
{
    /// <summary>
    /// 뼈마다 스키닝 행렬 M_i = W_i × B_i⁻¹ 를 구해요.
    /// W_i = W_parent × 이동(pivot_i − pivot_parent + translate_i) × 회전 × 크기, B_i = 이동(pivot_i).
    /// </summary>
    public static Affine2[] ComputeSkinning(ChibiCharacter c, ChibiPose pose)
    {
        int n = c.Bones.Count;
        var world = new Affine2[n];
        var skin = new Affine2[n];
        for (int i = 0; i < n; i++)
        {
            var b = c.Bones[i];
            var p = pose.Bones[i];
            float px = 0, py = 0;
            var parentWorld = Affine2.Identity;
            if (b.Parent != null)
            {
                int pi = c.BoneIndex(b.Parent);
                px = c.Bones[pi].PivotX;
                py = c.Bones[pi].PivotY;
                parentWorld = world[pi];
            }
            world[i] = parentWorld
                * Affine2.Translation(b.PivotX - px + p.Tx, b.PivotY - py + p.Ty)
                * Affine2.Rotation(p.Rotate)
                * Affine2.Scaling(p.Sx, p.Sy);
            skin[i] = world[i] * Affine2.Translation(-b.PivotX, -b.PivotY);
        }
        return skin;
    }
}
