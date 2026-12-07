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

    public ChibiPose(int boneCount, int slotCount)
    {
        Bones = new BonePose[boneCount];
        SlotAttachments = new string?[slotCount];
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
