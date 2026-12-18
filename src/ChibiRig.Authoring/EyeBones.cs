using System.Text.RegularExpressions;

namespace ChibiRig.Authoring;

/// <summary>
/// 눈마다 뼈 2개를 만들어요: eyelid_l/r (눈꺼풀: 세로 크기 1 = 뜸, 0 = 감음), iris_l/r (눈동자: 이동 = 시선).
/// 흰자는 눈꺼풀 뼈에 통째로 붙어 감은 선 쪽으로 닫히고, 속눈썹은 메시가 되어 윗선이 굵기를 지킨 채 내려와요.
/// 눈동자는 눈동자 뼈에 붙고 흰자로 잘려요(clip). (DESIGN.md 21-2)
/// </summary>
public static partial class EyeBones
{
    /// <summary>속눈썹 메시의 격자 간격(작은 그림이라 촘촘하게).</summary>
    public const float Spacing = 6;
    private const int LineAlpha = 128;
    /// <summary>윗선(띠)을 찾을 때 보는 너비: 그림 가운데 40%.</summary>
    private const float BandFrom = 0.3f, BandTo = 0.7f;
    private const float MinDrop = 3;

    /// <summary>만든 눈의 수(쪽마다 1)와 건너뛴 까닭.</summary>
    public sealed record Result(int Made, IReadOnlyList<string> Skipped);

    [GeneratedRegex(@"^irides.*_(l|r)$")]
    private static partial Regex Irides();

    /// <summary>아직 눈 뼈가 없는 쪽에 만들어요. 그림 파일은 folder 에서 읽어요.</summary>
    public static Result Add(ChibiCharacter c, string folder)
    {
        int made = 0;
        var skipped = new List<string>();
        foreach (string side in new[] { "l", "r" })
        {
            string lid = $"eyelid_{side}", iris = $"iris_{side}";
            if (c.BoneIndex(lid) >= 0 || c.BoneIndex(iris) >= 0) continue;
            // 눈 칸이 하나도 없는 캐릭터는 조용히 지나가요.
            if (c.SlotIndex($"eyelash_{side}") < 0 && c.SlotIndex($"eyewhite_{side}") < 0) continue;
            if (Build(c, folder, side, lid, iris) is { } why) skipped.Add($"눈({side})은 건너뛰었어요: {why}");
            else made++;
        }
        return new Result(made, skipped);
    }

    private static Attachment? First(ChibiCharacter c, string slot)
    {
        int si = c.SlotIndex(slot);
        return si >= 0 && c.Slots[si].Attachment is { } name ? c.Attachments.GetValueOrDefault(name) : null;
    }

    /// <summary>한쪽 눈을 만들어요. 못 만들면 까닭을 돌려주고 아무것도 바꾸지 않아요.</summary>
    private static string? Build(ChibiCharacter c, string folder, string side, string lid, string iris)
    {
        string lashSlot = $"eyelash_{side}", whiteSlot = $"eyewhite_{side}";
        var lash = First(c, lashSlot);
        var white = First(c, whiteSlot);
        var irisSlots = c.Slots.Where(s => Irides().IsMatch(s.Name) && s.Name.EndsWith("_" + side, StringComparison.Ordinal)).ToList();
        var irises = irisSlots.Select(s => s.Attachment == null ? null : c.Attachments.GetValueOrDefault(s.Attachment)).OfType<Attachment>().ToList();
        if (lash == null || white == null || irises.Count == 0) return "속눈썹·흰자·눈동자 칸 가운데 없거나 빈 것이 있어요.";
        if (lash.Type != Attachment.Region || white.Type != Attachment.Region || irises.Any(a => a.Type != Attachment.Region))
            return "눈 그림이 조각이 아니에요(이미 메시로 만든 것은 못 바꿔요).";
        string parent = white.Bone!;
        if (lash.Bone != parent || irises.Any(a => a.Bone != parent)) return "눈 그림들이 서로 다른 뼈에 붙어 있어요.";
        if (c.Slots[c.SlotIndex(whiteSlot)].Clip != null) return "흰자 칸이 이미 다른 칸에 잘리고 있어요.";

        // 감은 선: 감은 눈 그림(eyes_closed 역할의 속눈썹)의 세로 가운데. 없으면 흰자의 세로 가운데.
        float closed = white.Rect.Y + white.Rect.H / 2;
        if (c.Roles.TryGetValue("eyes_closed", out var role) && c.Swaps.TryGetValue(role.Swap, out var values) &&
            values.TryGetValue(role.Value, out var map) && map.TryGetValue(lashSlot, out string? closedName) && closedName != null &&
            c.Attachments.TryGetValue(closedName, out var closedLash) && closedLash != lash)
            closed = closedLash.Rect.Y + closedLash.Rect.H / 2;

        // 윗선(띠)의 아랫가
        string file = Path.Combine(folder, lash.Image.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(file)) return $"속눈썹 그림 파일이 없어요({lash.Image}).";
        MeshAuthoring.AlphaMask mask;
        using (var bmp = ImageTools.DecodeUnpremul(file))
        {
            var px = bmp.GetPixelSpan();
            var alpha = new byte[bmp.Width * bmp.Height];
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                    alpha[y * bmp.Width + x] = px[y * bmp.RowBytes + x * 4 + 3];
            mask = new MeshAuthoring.AlphaMask { Width = bmp.Width, Height = bmp.Height, Alpha = alpha };
        }
        if (BandBottom(mask) is not { } bottomRow) return "속눈썹 그림에서 윗선을 못 찾았어요.";
        float band = lash.Rect.Y + bottomRow * (lash.Rect.H / mask.Height);
        float drop = closed - band;
        if (drop < MinDrop) return "속눈썹 윗선이 감은 선보다 위에 있지 않아요.";

        // 뼈
        float cx = white.Rect.X + white.Rect.W / 2;
        c.Bones.Add(new Bone { Name = lid, Parent = parent, PivotX = MathF.Round(cx, 1), PivotY = MathF.Round(closed, 1) });
        var ir = irises[0].Rect;
        c.Bones.Add(new Bone { Name = iris, Parent = parent, PivotX = MathF.Round(ir.X + ir.W / 2, 1), PivotY = MathF.Round(ir.Y + ir.H / 2, 1) });
        float lineY = c.Bones[c.BoneIndex(lid)].PivotY;

        // 흰자: 눈꺼풀 뼈에 통째로
        white.Bone = lid;
        white.Invalidate();

        // 속눈썹: 메시. 띠(감은 선에서 drop 보다 높은 점)는 drop 만큼만 내려오게, 그 아래는 감은 선 쪽으로 눌리게.
        (lash.Vertices, lash.Triangles) = MeshAuthoring.BuildGrid(mask, lash.Rect, Spacing);
        lash.Weights = Weights(lash.Vertices, lineY, lineY - band, lid, parent);
        lash.Type = Attachment.Mesh;
        lash.Bone = null;
        MeshAuthoring.WriteGen(lash, new MeshAuthoring.GenSettings { Spacing = Spacing, Parent = parent, Manual = true });
        lash.Invalidate();

        // 눈동자: 눈동자 뼈에 붙이고 흰자로 잘라요.
        foreach (var a in irises)
        {
            a.Bone = iris;
            a.Invalidate();
        }
        foreach (var s in irisSlots) s.Clip = whiteSlot;
        return null;
    }

    /// <summary>
    /// 점마다 눈꺼풀 뼈의 몫. h = 감은 선에서 점까지의 높이, drop = 감은 선에서 띠의 아랫가까지의 높이.
    /// h &gt; drop 이면 drop / h (그래서 눈꺼풀 뼈의 세로 크기가 s 일 때 drop × (1 − s) 만큼 똑같이 내려와요), 아니면 1.
    /// </summary>
    public static BoneWeight[][] Weights(float[] vertices, float lineY, float drop, string lid, string parent)
    {
        var result = new BoneWeight[vertices.Length / 2][];
        for (int i = 0; i < result.Length; i++)
        {
            float h = lineY - vertices[i * 2 + 1];
            float w = h > drop ? drop / h : 1;
            result[i] = w >= 0.999f ? [new BoneWeight(lid, 1)] : [new BoneWeight(lid, w), new BoneWeight(parent, 1 - w)];
        }
        return result;
    }

    /// <summary>가운데 너비의 세로줄마다, 위에서 처음 만나는 불투명 덩어리가 끝난 줄(그 다음 줄 번호)의 가운데값.</summary>
    private static float? BandBottom(MeshAuthoring.AlphaMask mask)
    {
        var ends = new List<int>();
        for (int x = (int)(mask.Width * BandFrom); x < (int)(mask.Width * BandTo); x++)
        {
            int y = 0;
            while (y < mask.Height && mask.Alpha[y * mask.Width + x] <= LineAlpha) y++;
            if (y == mask.Height) continue;
            while (y < mask.Height && mask.Alpha[y * mask.Width + x] > LineAlpha) y++;
            ends.Add(y);
        }
        if (ends.Count == 0) return null;
        ends.Sort();
        return ends[ends.Count / 2];
    }
}
