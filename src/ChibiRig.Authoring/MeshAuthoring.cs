using System.Text.Json.Nodes;
using SkiaSharp;

namespace ChibiRig.Authoring;

/// <summary>메시(격자)와 가중치(체인을 따라간 거리)를 규칙으로 만들어요. (DESIGN.md 11장)</summary>
public static class MeshAuthoring
{
    public const int AlphaThreshold = 5;
    public const float MinSpacing = 8, MaxSpacing = 48;
    public const float DefaultBlendRatio = 0.6f;

    public static float DefaultSpacing(int opaquePixels) =>
        Math.Clamp(MathF.Sqrt(opaquePixels) * 0.08f, MinSpacing, MaxSpacing);

    // ───────────────────────── 그림의 알파 ─────────────────────────

    public sealed class AlphaMask
    {
        public required int Width, Height;
        public required byte[] Alpha;

        public bool Opaque(int x, int y) => Alpha[y * Width + x] > AlphaThreshold;

        public int OpaqueCount()
        {
            int n = 0;
            foreach (byte a in Alpha)
                if (a > AlphaThreshold) n++;
            return n;
        }

        public static AlphaMask From(SKImage image)
        {
            using var bmp = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            if (!image.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes, 0, 0))
                throw new InvalidDataException("그림의 픽셀을 읽지 못했어요.");
            var px = bmp.GetPixelSpan();
            var alpha = new byte[image.Width * image.Height];
            for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                    alpha[y * image.Width + x] = px[y * bmp.RowBytes + x * 4 + 3];
            return new AlphaMask { Width = image.Width, Height = image.Height, Alpha = alpha };
        }
    }

    /// <summary>불투명 픽셀의 범위(캔버스 좌표, 끝은 포함하지 않음). 없으면 그림의 rect.</summary>
    public static RectF OpaqueBounds(Attachment a)
    {
        var mask = AlphaMask.From(Texture(a));
        int x0 = mask.Width, y0 = mask.Height, x1 = -1, y1 = -1;
        for (int y = 0; y < mask.Height; y++)
            for (int x = 0; x < mask.Width; x++)
            {
                if (!mask.Opaque(x, y)) continue;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
            }
        if (x1 < 0) return a.Rect;
        return new RectF(a.Rect.X + x0, a.Rect.Y + y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    private static SKImage Texture(Attachment a) =>
        a.Texture ?? throw new InvalidOperationException($"그림 '{a.Name}' 이 불러와지지 않았어요.");

    // ───────────────────────── 격자 ─────────────────────────

    /// <summary>rect 왼쪽 위를 원점으로 격자를 놓고, 불투명 픽셀이 든 칸만 삼각형 2개씩 만들어요.</summary>
    public static (float[] Vertices, ushort[] Triangles) BuildGrid(AlphaMask mask, RectF rect, float spacing)
    {
        int cols = (int)Math.Ceiling(mask.Width / spacing), rows = (int)Math.Ceiling(mask.Height / spacing);
        var index = new int[(rows + 1) * (cols + 1)];
        Array.Fill(index, -1);
        var verts = new List<float>();
        var tris = new List<ushort>();

        int Vertex(int i, int j)
        {
            int key = j * (cols + 1) + i;
            if (index[key] < 0)
            {
                index[key] = verts.Count / 2;
                verts.Add(rect.X + i * spacing);
                verts.Add(rect.Y + j * spacing);
            }
            return index[key];
        }

        for (int j = 0; j < rows; j++)
        {
            int py0 = (int)Math.Floor(j * spacing), py1 = Math.Min(mask.Height, (int)Math.Ceiling((j + 1) * spacing));
            for (int i = 0; i < cols; i++)
            {
                int px0 = (int)Math.Floor(i * spacing), px1 = Math.Min(mask.Width, (int)Math.Ceiling((i + 1) * spacing));
                bool any = false;
                for (int y = py0; y < py1 && !any; y++)
                    for (int x = px0; x < px1; x++)
                        if (mask.Opaque(x, y)) { any = true; break; }
                if (!any) continue;
                int a = Vertex(i, j), b = Vertex(i + 1, j), c = Vertex(i + 1, j + 1), d = Vertex(i, j + 1);
                tris.AddRange([(ushort)a, (ushort)b, (ushort)c, (ushort)a, (ushort)c, (ushort)d]);
            }
        }
        if (verts.Count / 2 > ushort.MaxValue)
            throw new InvalidOperationException("격자 간격이 너무 좁아서 점이 너무 많아요.");
        return ([.. verts], [.. tris]);
    }

    // ───────────────────────── 가중치 ─────────────────────────

    private sealed class Chain
    {
        public required string[] Bones;
        public required (float X, float Y)[] Points; // 기준점들 + 마지막 tip
        public required float[] JointS;              // 관절 k 의 자리 (JointS[0] = 0)
        public required float[] Blend;               // 관절마다 휘는 폭
    }

    /// <summary>체인의 꺾은선과 휘는 폭을 구해요. overrides 에 있는 뼈는 그 폭을 써요.</summary>
    private static Chain BuildChain(ChibiCharacter c, IReadOnlyList<string> bones, IReadOnlyDictionary<string, float> overrides)
    {
        int n = bones.Count;
        var pts = new (float X, float Y)[n + 1];
        for (int k = 0; k < n; k++)
        {
            var b = c.Bones[RequireBone(c, bones[k])];
            pts[k] = (b.PivotX, b.PivotY);
        }
        var last = c.Bones[c.BoneIndex(bones[n - 1])];
        if (last.Tip is { } tip && (tip.X != last.PivotX || tip.Y != last.PivotY))
            pts[n] = tip;
        else if (n >= 2) // 끝점이 없으면 앞 마디를 같은 길이로 이어요
            pts[n] = (2 * pts[n - 1].X - pts[n - 2].X, 2 * pts[n - 1].Y - pts[n - 2].Y);
        else
            pts[n] = (pts[0].X, pts[0].Y + 50);

        var len = new float[n];
        var jointS = new float[n];
        for (int k = 0; k < n; k++)
        {
            len[k] = MathF.Max(1e-3f, Dist(pts[k], pts[k + 1]));
            if (k > 0) jointS[k] = jointS[k - 1] + len[k - 1];
        }

        var blend = new float[n];
        for (int k = 0; k < n; k++)
        {
            float def = DefaultBlendRatio * (k == 0 ? len[0] : MathF.Min(len[k - 1], len[k]));
            blend[k] = overrides.TryGetValue(bones[k], out float v) ? MathF.Max(0, v) : def;
        }
        // 이웃한 휘는 구간이 겹치면 같은 비율로 줄여 맞닿게 해요.
        for (int k = 0; k + 1 < n; k++)
        {
            float gap = jointS[k + 1] - jointS[k];
            float need = (blend[k] + blend[k + 1]) / 2f;
            if (need > gap)
            {
                float r = gap / need;
                blend[k] *= r;
                blend[k + 1] *= r;
            }
        }
        return new Chain { Bones = [.. bones], Points = pts, JointS = jointS, Blend = blend };
    }

    /// <summary>휘는 폭의 처음 값(겹침을 줄인 뒤)을 돌려줘요. 편집기 표시용.</summary>
    public static float EffectiveBlend(ChibiCharacter c, Attachment a, string bone)
    {
        var gen = ReadGen(a);
        foreach (var chain in gen.Chains)
        {
            int k = chain.IndexOf(bone);
            if (k >= 0) return BuildChain(c, chain, gen.Blend).Blend[k];
        }
        return 0;
    }

    private static int RequireBone(ChibiCharacter c, string name)
    {
        int i = c.BoneIndex(name);
        return i >= 0 ? i : throw new InvalidOperationException($"뼈 '{name}' 가 없어요.");
    }

    private static float Dist((float X, float Y) a, (float X, float Y) b) =>
        MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>점에서 체인까지: 1번 기준점에서 잰 길이 s 와 거리 d. 첫 마디는 뒤로, 마지막 마디는 앞으로 늘인 것으로 쳐요.</summary>
    private static (float S, float D) Project(Chain ch, float x, float y)
    {
        int n = ch.Bones.Length;
        float bestD = float.MaxValue, bestS = 0;
        for (int k = 0; k < n; k++)
        {
            var p0 = ch.Points[k];
            var p1 = ch.Points[k + 1];
            float dx = p1.X - p0.X, dy = p1.Y - p0.Y;
            float len2 = dx * dx + dy * dy;
            float t = len2 < 1e-6f ? 0 : ((x - p0.X) * dx + (y - p0.Y) * dy) / len2;
            if (k > 0) t = MathF.Max(0, t);
            if (k < n - 1) t = MathF.Min(1, t);
            float qx = p0.X + dx * t, qy = p0.Y + dy * t;
            float d = MathF.Sqrt((x - qx) * (x - qx) + (y - qy) * (y - qy));
            if (d < bestD)
            {
                bestD = d;
                bestS = ch.JointS[k] + t * MathF.Sqrt(len2);
            }
        }
        return (bestS, bestD);
    }

    private static float SmoothStep(float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        return u * u * (3 - 2 * u);
    }

    /// <summary>관절 k 를 얼마나 지났나 (0 = 앞 뼈 100%, 1 = 뼈 k 100%).</summary>
    private static float Passed(Chain ch, int k, float s)
    {
        float b = ch.Blend[k];
        if (b <= 1e-4f) return s >= ch.JointS[k] ? 1 : 0;
        return SmoothStep((s - (ch.JointS[k] - b / 2f)) / b);
    }

    public static BoneWeight[][] ComputeWeights(
        ChibiCharacter c, float[] vertices, string parent,
        IReadOnlyList<IReadOnlyList<string>> chains, IReadOnlyDictionary<string, float> blendOverrides)
    {
        RequireBone(c, parent);
        var built = chains.Select(ch => BuildChain(c, ch, blendOverrides)).ToList();
        int count = vertices.Length / 2;
        var result = new BoneWeight[count][];
        var acc = new Dictionary<string, float>();
        for (int i = 0; i < count; i++)
        {
            float x = vertices[i * 2], y = vertices[i * 2 + 1];
            acc.Clear();
            if (built.Count == 0)
            {
                acc[parent] = 1;
            }
            else
            {
                // 체인 여러 줄이면 1/(d²+1) 비율로 섞어요.
                var proj = built.Select(ch => Project(ch, x, y)).ToList();
                float total = proj.Sum(p => 1f / (p.D * p.D + 1f));
                for (int ci = 0; ci < built.Count; ci++)
                {
                    var ch = built[ci];
                    float share = 1f / (proj[ci].D * proj[ci].D + 1f) / total;
                    float prev = 1; // 앞 뼈(처음엔 부모)에 남은 몫
                    for (int k = 0; k < ch.Bones.Length; k++)
                    {
                        float f = MathF.Min(prev, Passed(ch, k, proj[ci].S));
                        Add(acc, k == 0 ? parent : ch.Bones[k - 1], (prev - f) * share);
                        prev = f;
                    }
                    Add(acc, ch.Bones[^1], prev * share);
                }
            }
            // 큰 것 4개만 남기고 합이 1이 되게
            var top = acc.Where(kv => kv.Value > 1e-4f).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(4).ToList();
            float sum = top.Sum(kv => kv.Value);
            result[i] = top.Select(kv => new BoneWeight(kv.Key, kv.Value / sum)).ToArray();
        }
        return result;
    }

    private static void Add(Dictionary<string, float> acc, string bone, float w)
    {
        if (w <= 0) return;
        acc[bone] = acc.GetValueOrDefault(bone) + w;
    }

    // ───────────────────────── 그림에 적용 ─────────────────────────

    public sealed class GenSettings
    {
        public float Spacing;
        public string Parent = "";
        public List<List<string>> Chains = [];
        public Dictionary<string, float> Blend = [];
        /// <summary>손으로 칠한 가중치예요. 뼈를 옮겨도 규칙으로 다시 계산하지 않아요.</summary>
        public bool Manual;
    }

    public static GenSettings ReadGen(Attachment a)
    {
        var g = new GenSettings();
        if (a.Gen is not JsonObject o) return g;
        g.Spacing = (float?)o["spacing"] ?? 0;
        g.Parent = (string?)o["parent"] ?? "";
        if (o["chains"] is JsonArray chains)
            foreach (var ch in chains)
                g.Chains.Add(ch!.AsArray().Select(b => (string)b!).ToList());
        if (o["blend"] is JsonObject blend)
            foreach (var (bone, v) in blend)
                g.Blend[bone] = (float)v!;
        g.Manual = (bool?)o["manual"] ?? false;
        return g;
    }

    public static void WriteGen(Attachment a, GenSettings g)
    {
        var chains = new JsonArray();
        foreach (var ch in g.Chains) chains.Add(new JsonArray(ch.Select(b => (JsonNode)b).ToArray()));
        var blend = new JsonObject();
        foreach (var (bone, v) in g.Blend) blend[bone] = v;
        var o = new JsonObject { ["spacing"] = g.Spacing, ["parent"] = g.Parent, ["chains"] = chains, ["blend"] = blend };
        if (g.Manual) o["manual"] = true;
        a.Gen = o;
    }

    /// <summary>그림을 메시로 만들어요: 격자 + 가중치. spacing 이 없으면 처음 값.</summary>
    public static void MakeMesh(ChibiCharacter c, string attachment, string parent, IEnumerable<IEnumerable<string>> chains, float? spacing = null)
    {
        var a = c.Attachments[attachment];
        var mask = AlphaMask.From(Texture(a));
        var old = a.Type == Attachment.Mesh ? ReadGen(a) : new GenSettings();
        var gen = new GenSettings
        {
            Spacing = spacing ?? DefaultSpacing(mask.OpaqueCount()),
            Parent = parent,
            Chains = chains.Select(ch => ch.ToList()).ToList(),
        };
        foreach (var (bone, v) in old.Blend)
            if (gen.Chains.Any(ch => ch.Contains(bone))) gen.Blend[bone] = v;
        (a.Vertices, a.Triangles) = BuildGrid(mask, a.Rect, gen.Spacing);
        a.Type = Attachment.Mesh;
        a.Bone = null;
        WriteGen(a, gen);
        RecomputeWeights(c, attachment);
    }

    /// <summary>뼈를 옮기거나 폭을 바꾼 뒤: 점은 그대로 두고 가중치만 다시.</summary>
    public static void RecomputeWeights(ChibiCharacter c, string attachment)
    {
        var a = c.Attachments[attachment];
        if (a.Type != Attachment.Mesh) return;
        var gen = ReadGen(a);
        if (gen.Manual) KeepPainted(c, a, gen.Parent);
        else a.Weights = ComputeWeights(c, a.Vertices, gen.Parent, gen.Chains, gen.Blend);
        a.Invalidate();
    }

    /// <summary>손으로 칠한 가중치는 그대로 두고, 없어진 뼈의 몫만 부모 뼈에 넘겨요.</summary>
    private static void KeepPainted(ChibiCharacter c, Attachment a, string parent)
    {
        for (int v = 0; v < a.Weights.Length; v++)
        {
            if (a.Weights[v].All(w => c.BoneIndex(w.Bone) >= 0)) continue;
            var map = new Dictionary<string, float>();
            foreach (var w in a.Weights[v])
            {
                string bone = c.BoneIndex(w.Bone) >= 0 ? w.Bone : parent;
                map[bone] = map.GetValueOrDefault(bone) + w.Weight;
            }
            a.Weights[v] = Normalized(map, parent);
        }
    }

    private static BoneWeight[] Normalized(Dictionary<string, float> map, string fallback)
    {
        var kept = map.Where(kv => kv.Value > 0.001f).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(4).ToList();
        float sum = kept.Sum(kv => kv.Value);
        if (kept.Count == 0 || sum <= 0) return [new BoneWeight(fallback, 1)];
        return kept.Select(kv => new BoneWeight(kv.Key, kv.Value / sum)).ToArray();
    }

    /// <summary>
    /// 가중치 칠하기: 점마다 이 뼈의 몫을 amount 만큼 더해요(음수면 덜어요). 다른 뼈의 몫은 같은 비율로 줄이거나 늘려요.
    /// 덜어 낼 때 다른 뼈가 없으면 부모 뼈가 받아요. 이 메시는 "손으로 칠한 것"으로 표시돼요.
    /// </summary>
    public static void PaintWeights(ChibiCharacter c, string attachment, string bone, IEnumerable<(int Vertex, float Amount)> hits)
    {
        RequireBone(c, bone);
        var a = c.Attachments[attachment];
        if (a.Type != Attachment.Mesh) throw new InvalidOperationException($"'{attachment}' 는 메시가 아니에요.");
        var gen = ReadGen(a);
        foreach (var (v, amount) in hits)
        {
            if (v < 0 || v >= a.Weights.Length) continue;
            var map = a.Weights[v].ToDictionary(w => w.Bone, w => w.Weight);
            float old = map.GetValueOrDefault(bone);
            float now = Math.Clamp(old + amount, 0, 1);
            if (now == old) continue;
            float rest = 1 - old;
            if (rest > 1e-5f)
            {
                foreach (string other in map.Keys.Where(k => k != bone).ToList()) map[other] *= (1 - now) / rest;
            }
            else if (gen.Parent != bone)
            {
                map[gen.Parent] = 1 - now;
            }
            else
            {
                continue; // 부모 뼈 100% 인 점에서는 덜어 줄 곳이 없어요
            }
            map[bone] = now;
            a.Weights[v] = Normalized(map, gen.Parent);
        }
        if (!gen.Manual)
        {
            gen.Manual = true;
            WriteGen(a, gen);
        }
        a.Invalidate();
    }

    /// <summary>손으로 칠한 것을 버리고 규칙으로 다시 계산해요.</summary>
    public static void ResetWeights(ChibiCharacter c, string attachment)
    {
        var a = c.Attachments[attachment];
        if (a.Type != Attachment.Mesh) return;
        var gen = ReadGen(a);
        gen.Manual = false;
        WriteGen(a, gen);
        RecomputeWeights(c, attachment);
    }

    public static void SetSpacing(ChibiCharacter c, string attachment, float spacing)
    {
        var gen = ReadGen(c.Attachments[attachment]);
        MakeMesh(c, attachment, gen.Parent, gen.Chains, Math.Clamp(spacing, 4, 128));
    }

    /// <summary>관절의 휘는 폭(px). null 이면 처음 값으로.</summary>
    public static void SetBlend(ChibiCharacter c, string attachment, string bone, float? width)
    {
        var a = c.Attachments[attachment];
        var gen = ReadGen(a);
        if (width is { } w) gen.Blend[bone] = w;
        else gen.Blend.Remove(bone);
        WriteGen(a, gen);
        RecomputeWeights(c, attachment);
    }

    /// <summary>메시를 조각(뼈 하나에 통째로)으로 되돌려요.</summary>
    public static void MakeRegion(ChibiCharacter c, string attachment, string bone)
    {
        RequireBone(c, bone);
        var a = c.Attachments[attachment];
        a.Type = Attachment.Region;
        a.Bone = bone;
        a.Vertices = [];
        a.Triangles = [];
        a.Weights = [];
        a.Gen = null;
        a.Invalidate();
    }

    /// <summary>이 뼈를 쓰는 메시들 (뼈를 옮긴 뒤 가중치를 다시 계산할 대상).</summary>
    public static IEnumerable<string> MeshesUsingBone(ChibiCharacter c, string bone)
    {
        foreach (var a in c.Attachments.Values)
        {
            if (a.Type != Attachment.Mesh) continue;
            var gen = ReadGen(a);
            if (gen.Parent == bone || gen.Chains.Any(ch => ch.Contains(bone))) yield return a.Name;
        }
    }

    /// <summary>아래로 늘어지는 그림에 체인 뼈를 자동으로 놓아요: 위 가운데 → 아래 가운데, 1/3·2/3 지점.</summary>
    public static List<string> AddHangingChain(ChibiCharacter c, string baseName, string parent, float x, float top, float bottom, int count = 2)
    {
        var names = new List<string>();
        float h = bottom - top;
        for (int k = 1; k <= count; k++)
        {
            string name = $"{baseName}_{k}";
            if (c.BoneIndex(name) >= 0) throw new InvalidOperationException($"뼈 '{name}' 가 이미 있어요.");
            float y = top + h * k / (count + 1);
            float tipY = k == count ? bottom : top + h * (k + 1) / (count + 1);
            c.Bones.Add(new Bone { Name = name, Parent = k == 1 ? parent : names[^1], PivotX = x, PivotY = y, Tip = (x, tipY) });
            names.Add(name);
        }
        return names;
    }
}
