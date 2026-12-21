namespace ChibiRig.Authoring;

/// <summary>
/// 손에 뼈를 따로 둬요: hand_l / hand_r (부모 = forearm_l / forearm_r, 기준점 = 손목).
/// 손 칸에 들어가는 그림(기본 손과 바꿔 끼우는 손 모두)을 아래팔 뼈에서 이 뼈로 옮겨요. 그래서 손만 돌리거나 뒤집을 수 있어요. (DESIGN.md 5장)
/// </summary>
public static class HandBones
{
    private const int AlphaThreshold = 16;
    /// <summary>팔꿈치에서 손목까지의 거리. 캔버스 높이 1024 일 때의 값(미쿠의 아래팔 길이)이고 캔버스 크기에 비례해요.</summary>
    public const float ForearmLength = 77.5f;
    private const float BaseCanvas = 1024;

    /// <summary>없는 쪽의 손 뼈를 만들어요. 그림 파일은 folder 에서 읽어요. 만든 뼈 수를 돌려줘요.</summary>
    public static int Add(ChibiCharacter c, string folder)
    {
        int made = 0;
        foreach (string side in new[] { "l", "r" })
        {
            string slot = $"hand_{side}", bone = $"hand_{side}", forearm = $"forearm_{side}";
            int si = c.SlotIndex(slot), fi = c.BoneIndex(forearm);
            if (si < 0 || fi < 0 || c.BoneIndex(bone) >= 0) continue;

            // 손 칸에 들어갈 수 있는 그림: 처음 그림 + 바꿔 끼우기 값들
            var names = new List<string>();
            if (c.Slots[si].Attachment is { } first) names.Add(first);
            foreach (var map in c.Swaps.Values.SelectMany(v => v.Values))
                if (map.TryGetValue(slot, out string? n) && n != null && !names.Contains(n)) names.Add(n);
            var hands = names.Where(n => c.Attachments.TryGetValue(n, out var a) && a.Type == Attachment.Region && a.Bone == forearm)
                .Select(n => c.Attachments[n]).ToList();
            if (hands.Count == 0) continue;

            var (wx, wy) = Wrist(hands[0], Path.Combine(folder, hands[0].Image.Replace('/', Path.DirectorySeparatorChar)),
                c.Bones[fi].PivotX, c.Bones[fi].PivotY, ForearmLength * c.CanvasHeight / BaseCanvas);
            c.Bones.Add(new Bone { Name = bone, Parent = forearm, PivotX = MathF.Round(wx, 1), PivotY = MathF.Round(wy, 1) });
            foreach (var a in hands)
            {
                a.Bone = bone;
                a.Invalidate();
            }
            made++;
        }
        return made;
    }

    /// <summary>
    /// 손목: 팔꿈치에서 손 가운데로 가는 선 위에서, 팔꿈치로부터 정해진 거리(미쿠의 아래팔 길이).
    /// 손 그림이 시작되는 곳으로 잡으면, 소매가 아래팔 그림에 붙은 캐릭터는 손끝만 그려져 있어 손목이 소매 끝에 잡혀요. (DESIGN.md 5장)
    /// </summary>
    private static (float X, float Y) Wrist(Attachment hand, string file, float ex, float ey, float forearmLength)
    {
        using var bmp = ImageTools.DecodeUnpremul(file);
        var px = bmp.GetPixelSpan();
        float sx = hand.Rect.W / bmp.Width, sy = hand.Rect.H / bmp.Height;
        double cx = 0, cy = 0;
        int n = 0;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
            {
                if (px[y * bmp.RowBytes + x * 4 + 3] <= AlphaThreshold) continue;
                cx += hand.Rect.X + (x + 0.5f) * sx;
                cy += hand.Rect.Y + (y + 0.5f) * sy;
                n++;
            }
        if (n == 0) return (hand.Rect.X + hand.Rect.W / 2, hand.Rect.Y + hand.Rect.H / 2);
        float dx = (float)(cx / n) - ex, dy = (float)(cy / n) - ey;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1e-3f) return ((float)(cx / n), (float)(cy / n));
        return (ex + dx / len * forearmLength, ey + dy / len * forearmLength);
    }
}
