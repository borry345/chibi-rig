using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace ChibiRig.Authoring;

/// <summary>
/// 편집기에 들어 있는 공용 표정·손 그림(examples/common_parts 를 빌드할 때 그대로 넣은 것)을 캐릭터에 넣어요.
/// 평소 그림은 캐릭터 것을 그대로 쓰고, 없는 값만 더해요. 자리는 캐릭터의 평소 입·눈·눈썹·손 뼈에 맞춰요. (DESIGN.md 20장)
/// </summary>
public static partial class CommonParts
{
    private const string Prefix = "ChibiRig.parts/";
    private const string FaceGroup = "face";
    private const int Opaque = 200;
    private static readonly string[] FaceSlots = ["mouth", "eyelash_l", "eyelash_r", "eyewhite_l", "eyewhite_r", "eyebrow_l", "eyebrow_r"];
    /// <summary>덧붙는 표시. face 바로 앞에 뒤에서 앞으로 blush → tears → sweat, anger 는 맨 앞 (DESIGN.md 10장).</summary>
    private static readonly string[] ExtraSlots = ["blush", "tears", "sweat", "anger"];

    /// <summary>넣은 값 수(묶음마다 더한 값), 만든 그림 수, 건너뛴 까닭.</summary>
    public sealed record Result(int Values, int Images, IReadOnlyList<string> Skipped);

    private sealed record Image(string File, RectF Rect, string Slot, bool Flip);

    private sealed class Manifest
    {
        public Dictionary<string, (float X, float Y)> Anchors { get; } = [];
        public Dictionary<string, Image> Images { get; } = [];
        /// <summary>묶음 → 값 → 칸 → 그림 이름 / null(안 그림) / "="(캐릭터의 평소 그림).</summary>
        public Dictionary<string, Dictionary<string, Dictionary<string, string?>>> Swaps { get; } = [];
    }

    private static readonly Dictionary<string, string> Resources = typeof(CommonParts).Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
        .ToDictionary(n => n[Prefix.Length..].Replace('\\', '/'), n => n);

    private static readonly Lazy<Manifest> Data = new(Read);

    /// <summary>들어 있는 묶음 → 값 이름들.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Values =>
        Data.Value.Swaps.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value.Keys.ToList());

    /// <summary>들어 있는 그림 수.</summary>
    public static int ImageCount => Data.Value.Images.Count;

    private static Stream Open(string file) =>
        Resources.TryGetValue(file, out string? name) && typeof(CommonParts).Assembly.GetManifestResourceStream(name) is { } s
            ? s
            : throw new InvalidOperationException($"공용 그림 '{file}' 이 없어요.");

    private static Manifest Read()
    {
        using var reader = new StreamReader(Open("parts.json"));
        var root = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        var m = new Manifest();
        foreach (var (slot, xy) in root["anchors"]!.AsObject())
            m.Anchors[slot] = ((float)xy![0]!, (float)xy[1]!);
        foreach (var (name, node) in root["images"]!.AsObject())
        {
            var r = node!["rect"]!;
            m.Images[name] = new Image((string)node["file"]!, new RectF((float)r[0]!, (float)r[1]!, (float)r[2]!, (float)r[3]!), (string)node["slot"]!, (bool?)node["flip"] ?? false);
        }
        foreach (var (group, values) in root["swaps"]!.AsObject())
        {
            var vs = new Dictionary<string, Dictionary<string, string?>>();
            foreach (var (value, slots) in values!.AsObject())
                vs[value] = slots!.AsObject().ToDictionary(kv => kv.Key, kv => (string?)kv.Value);
            m.Swaps[group] = vs;
        }
        return m;
    }

    [GeneratedRegex(@"^irides.*_(l|r)$")]
    private static partial Regex Irides();

    /// <summary>공용 묶음의 칸 이름 → 이 캐릭터의 칸들. 눈동자 칸은 이름이 캐릭터마다 달라서 같은 쪽의 것을 모두 돌려줘요.</summary>
    private static IEnumerable<string> TargetSlots(ChibiCharacter c, string slot)
    {
        if (!slot.StartsWith("irides", StringComparison.Ordinal)) return [slot];
        string side = slot[^2..];
        return c.Slots.Select(s => s.Name).Where(n => Irides().IsMatch(n) && n.EndsWith(side, StringComparison.Ordinal)).ToList();
    }

    private static Attachment? First(ChibiCharacter c, string slot)
    {
        int si = c.SlotIndex(slot);
        return si >= 0 && c.Slots[si].Attachment is { } name ? c.Attachments.GetValueOrDefault(name) : null;
    }

    private static (float X, float Y) Center(RectF r) => (r.X + r.W / 2, r.Y + r.H / 2);

    private static string BoneOf(Attachment a) => a.Type == Attachment.Mesh ? MeshAuthoring.ReadGen(a).Parent : a.Bone!;

    /// <summary>이 캐릭터에서 그 칸의 기준 자리와 그림이 붙을 뼈. 못 구하면 null.</summary>
    private static ((float X, float Y) At, string Bone)? Anchor(ChibiCharacter c, string slot)
    {
        if (slot is "hand_l" or "hand_r")
        {
            int bi = c.BoneIndex(slot);
            return bi < 0 || c.SlotIndex(slot) < 0 ? null : ((c.Bones[bi].PivotX, c.Bones[bi].PivotY), slot);
        }
        if (slot.StartsWith("eyelash_", StringComparison.Ordinal) || slot.StartsWith("eyewhite_", StringComparison.Ordinal))
        {
            var white = First(c, "eyewhite_" + slot[^1]);
            var own = First(c, slot) ?? white;
            return white == null || own == null ? null : (Center(white.Rect), BoneOf(own));
        }
        if (ExtraSlots.Contains(slot))
        {
            var l = First(c, "eyewhite_l");
            var r = First(c, "eyewhite_r");
            if (l == null || r == null) return null;
            var (lx, ly) = Center(l.Rect);
            var (rx, ry) = Center(r.Rect);
            return (((lx + rx) / 2, (ly + ry) / 2), BoneOf(First(c, "face") ?? l));
        }
        var a = First(c, slot);
        return a == null ? null : (Center(a.Rect), BoneOf(a));
    }

    /// <summary>넣을 수 있는데 아직 없는 값의 수(파일은 건드리지 않아요)와 건너뛸 까닭.</summary>
    public static (int Missing, List<string> Skipped) Check(ChibiCharacter c)
    {
        var skipped = new List<string>();
        int missing = 0;
        foreach (var (group, values) in Data.Value.Swaps)
        {
            if (Blocker(c, group) is { } why)
            {
                skipped.Add(why);
                continue;
            }
            missing += values.Keys.Count(v => !c.Swaps.TryGetValue(group, out var have) || !have.ContainsKey(v));
        }
        return (missing, skipped);
    }

    private static string? Blocker(ChibiCharacter c, string group)
    {
        if (group == FaceGroup)
        {
            var lack = FaceSlots.Where(s => First(c, s) == null).ToList();
            return lack.Count == 0 ? null : $"표정은 건너뛰었어요: 칸 {string.Join(", ", lack)} 이 없거나 비어 있어요.";
        }
        if (c.SlotIndex(group) < 0) return $"{group} 은 건너뛰었어요: 손 칸이 없어요(손이 아래팔 그림에 붙어 있으면 못 넣어요).";
        if (c.BoneIndex(group) < 0) return $"{group} 은 건너뛰었어요: 손 뼈가 없어요(명령줄 hands 로 먼저 만들어요).";
        return null;
    }

    /// <summary>없는 값을 더해요. 그림 파일은 folder/images 에 바로 써요. 이미 있는 값·그림은 건드리지 않아요.</summary>
    public static Result Apply(ChibiCharacter c, string folder)
    {
        var m = Data.Value;
        var skipped = new List<string>();
        int addedValues = 0, addedImages = 0;
        bool faceChanged = false;

        foreach (var (group, values) in m.Swaps)
        {
            if (Blocker(c, group) is { } why)
            {
                skipped.Add(why);
                continue;
            }
            c.Swaps.TryGetValue(group, out var have);
            var add = values.Where(kv => have == null || !have.ContainsKey(kv.Key)).ToList();
            if (add.Count == 0) continue;

            // 덧붙는 표시의 칸이 없으면 만들어요.
            var newSlots = new List<string>();
            if (group == FaceGroup)
            {
                var extras = values.Values.SelectMany(v => v.Keys).Where(ExtraSlots.Contains).Distinct().Where(e => c.SlotIndex(e) < 0).ToList();
                var behindToFront = ExtraSlots.Where(e => e != "anger" && extras.Contains(e)).Reverse().ToList();
                int face = Math.Max(0, c.SlotIndex("face"));
                c.Slots.InsertRange(face, behindToFront.Select(e => new Slot { Name = e, Attachment = null }));
                if (extras.Contains("anger")) c.Slots.Insert(0, new Slot { Name = "anger", Attachment = null });
                newSlots.AddRange(extras);
            }

            var slots = values.Values.SelectMany(v => v.Keys).Distinct().SelectMany(s => TargetSlots(c, s)).Distinct().ToList();
            if (have == null)
            {
                have = new() { ["default"] = slots.ToDictionary(s => s, s => c.Slots[c.SlotIndex(s)].Attachment) };
                c.Swaps[group] = have;
            }
            else
            {
                // 새로 만든 칸은 전부터 있던 값에서는 비어 있어요.
                foreach (var map in have.Values)
                    foreach (string s in newSlots) map.TryAdd(s, null);
            }

            foreach (var (value, source) in add)
            {
                var map = new Dictionary<string, string?>();
                foreach (var (slot, token) in source)
                    foreach (string target in TargetSlots(c, slot))
                    {
                        if (token == null) map[target] = null;
                        else if (token == "=") map[target] = c.Slots[c.SlotIndex(target)].Attachment;
                        else
                        {
                            if (!c.Attachments.ContainsKey(token))
                            {
                                AddImage(c, folder, token, m);
                                addedImages++;
                            }
                            map[target] = token;
                        }
                    }
                have[value] = map;
                addedValues++;
            }
            if (group == FaceGroup) faceChanged = true;
        }

        if (faceChanged)
        {
            var face = c.Swaps[FaceGroup];
            if (!c.Roles.ContainsKey("eyes_closed") && face.ContainsKey("calm"))
            {
                var role = new SwapRole { Swap = FaceGroup, Value = "calm" };
                role.Slots.AddRange(face["calm"].Keys.Where(s => s.StartsWith("eyelash") || s.StartsWith("irides") || s.StartsWith("eyewhite")));
                c.Roles["eyes_closed"] = role;
            }
            // 파츠 묶음을 다시 만들되, 손으로 더한 값은 남겨요.
            var old = c.Swaps.Where(kv => kv.Key.Contains('.')).ToDictionary(kv => kv.Key, kv => kv.Value);
            SwapParts.Generate(c);
            foreach (var (name, values) in old)
            {
                if (!c.Swaps.TryGetValue(name, out var now)) c.Swaps[name] = values;
                else
                    foreach (var (value, map) in values) now.TryAdd(value, map);
            }
        }
        return new Result(addedValues, addedImages, skipped);
    }

    private static void AddImage(ChibiCharacter c, string folder, string name, Manifest m)
    {
        var info = m.Images[name];
        var (at, bone) = Anchor(c, info.Slot) ?? throw new InvalidOperationException($"칸 '{info.Slot}' 의 자리를 못 구했어요.");
        var (rx, ry) = m.Anchors[info.Slot];
        float dx = MathF.Round(at.X - rx), dy = MathF.Round(at.Y - ry);

        byte[] png;
        using (var stream = Open(info.File))
        using (var mem = new MemoryStream())
        {
            stream.CopyTo(mem);
            png = mem.ToArray();
        }
        // 눈썹은 이 캐릭터의 평소 눈썹 색으로 칠해요.
        if (info.Slot.StartsWith("eyebrow_", StringComparison.Ordinal) && First(c, info.Slot) is { Image.Length: > 0 } own)
        {
            string ownFile = Path.Combine(folder, own.Image.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(ownFile)) png = Tint(png, ownFile);
        }

        // 파일 이름은 공용 묶음의 것을 따라요. 여러 그림이 한 파일을 같이 쓰면(크기만 다르게, 좌우로 뒤집어) 캐릭터에도 파일이 하나만 생겨요.
        string stem = info.File[..^4];
        string image = $"images/{stem}.png";
        string Full(string rel) => Path.Combine(folder, rel.Replace('/', Path.DirectorySeparatorChar));
        // 같은 내용의 파일이 이미 있으면(되돌린 뒤 다시 넣을 때) 그대로 쓰고, 다른 파일이면 덮어쓰지 않고 ~2, ~3 을 붙여요.
        for (int n = 2; File.Exists(Full(image)) && !File.ReadAllBytes(Full(image)).AsSpan().SequenceEqual(png); n++)
            image = $"images/{stem}~{n}.png";
        string path = Full(image);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, png);
        }
        using var bmp = SKBitmap.Decode(png) ?? throw new InvalidDataException($"공용 그림을 읽지 못했어요: {info.File}");
        c.Attachments[name] = new Attachment
        {
            Name = name, Type = Attachment.Region, Image = image, Bone = bone, Flip = info.Flip,
            Rect = new RectF(info.Rect.X + dx, info.Rect.Y + dy, info.Rect.W, info.Rect.H),
            Texture = SKImage.FromBitmap(bmp),
        };
    }

    /// <summary>그림의 색을 (likeFile 의 가운데값 색 − 이 그림의 가운데값 색)만큼 옮겨요. 농담과 알파는 그대로예요.</summary>
    private static byte[] Tint(byte[] png, string likeFile)
    {
        using var like = ImageTools.DecodeUnpremul(likeFile);
        using var bmp = ImageTools.DecodeUnpremul(png);
        if (Median(like) is not { } to || Median(bmp) is not { } from) return png;
        int dr = to.R - from.R, dg = to.G - from.G, db = to.B - from.B;
        if (dr == 0 && dg == 0 && db == 0) return png;
        var px = bmp.GetPixelSpan();
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
            {
                int i = y * bmp.RowBytes + x * 4;
                px[i] = (byte)Math.Clamp(px[i] + dr, 0, 255);
                px[i + 1] = (byte)Math.Clamp(px[i + 1] + dg, 0, 255);
                px[i + 2] = (byte)Math.Clamp(px[i + 2] + db, 0, 255);
            }
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>불투명한 점들의 채널별 가운데값. 그런 점이 없으면 null.</summary>
    private static (int R, int G, int B)? Median(SKBitmap bmp)
    {
        var px = bmp.GetPixelSpan();
        List<byte> r = [], g = [], b = [];
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
            {
                int i = y * bmp.RowBytes + x * 4;
                if (px[i + 3] <= Opaque) continue;
                r.Add(px[i]);
                g.Add(px[i + 1]);
                b.Add(px[i + 2]);
            }
        if (r.Count == 0) return null;
        r.Sort();
        g.Sort();
        b.Sort();
        return (r[r.Count / 2], g[g.Count / 2], b[b.Count / 2]);
    }
}
