using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace ChibiRig.Authoring;

/// <summary>sd-character-i2l 의 final_v2 폴더(레이어 PNG + rig.json)를 우리 형식 폴더로 바꿔요. (DESIGN.md 10장)</summary>
public static partial class FinalV2Importer
{
    public const int Padding = 2;

    public sealed class Result
    {
        public required ChibiCharacter Character { get; init; }
        public List<string> Warnings { get; } = [];
    }

    /// <summary>자른 그림 하나.</summary>
    private sealed class Piece
    {
        public required string Name;
        public required RectF Rect;
        public required int BottomY; // 불투명 픽셀의 맨 아래 (캔버스 y)
    }

    /// <param name="meshes">참이면 안 자른 체인 그림과 머리카락·치마를 메시로 만들어요(DESIGN.md 10장 5, 11장).</param>
    public static Result Import(string sourceFolder, string targetFolder, bool meshes = true)
    {
        var rig = JsonNode.Parse(File.ReadAllText(Path.Combine(sourceFolder, "rig.json")))!.AsObject();
        var c = new ChibiCharacter { Name = Path.GetFileName(Path.GetFullPath(targetFolder).TrimEnd('\\', '/')) };
        var result = new Result { Character = c };
        var canvas = rig["canvas"]!.AsArray();
        c.CanvasWidth = (int)canvas[0]!;
        c.CanvasHeight = (int)canvas[1]!;

        Directory.CreateDirectory(targetFolder);

        // ── 뼈: 이름 바꾸기 + root ──
        var rename = new Dictionary<string, string>();
        var srcBones = rig["bones"]!.AsObject();
        foreach (var (name, _) in srcBones) rename[name] = StandardBoneName(name);

        // ── 레이어 → 칸 + 기본 그림 ──
        // 원본 파일(전체 경로) → 그림 이름 (빈 그림이면 null)
        var byFile = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var layerToSlot = new Dictionary<string, string>(); // rig.json 의 레이어 이름 → 칸 이름
        var slotBone = new Dictionary<string, string>();
        var slotOldBone = new Dictionary<string, string>(); // 칸 → rig.json 의 뼈 이름
        var slotFile = new Dictionary<string, string>();    // 칸 → 원본 레이어 파일
        var usedNames = new HashSet<string>();
        int bottom = 0;

        foreach (var n in rig["layers_front_to_back"]!.AsArray())
        {
            var o = n!.AsObject();
            string rawName = (string)o["name"]!;
            string slotName = Normalize(rawName);
            if (!usedNames.Add(slotName))
            {
                int k = 2;
                while (!usedNames.Add($"{slotName}_{k}")) k++;
                slotName = $"{slotName}_{k}";
                result.Warnings.Add($"레이어 이름 '{rawName}' 이 겹쳐서 '{slotName}' 으로 바꿨어요.");
            }
            layerToSlot[rawName] = slotName;
            string bone = rename[(string)o["bone"]!];
            slotBone[slotName] = bone;
            slotOldBone[slotName] = (string)o["bone"]!;

            string file = FullPath(sourceFolder, (string)o["file"]!);
            slotFile[slotName] = file;
            var piece = SavePiece(file, slotName, targetFolder);
            byFile[file] = piece?.Name;
            if (piece != null)
            {
                c.Attachments[slotName] = new Attachment
                {
                    Name = slotName, Type = Attachment.Region,
                    Image = ImagePath(slotName), Rect = piece.Rect, Bone = bone,
                };
                bottom = Math.Max(bottom, piece.BottomY);
            }
            c.Slots.Add(new Slot { Name = slotName, Attachment = piece?.Name });
        }

        AddBones(c, srcBones, rename, bottom);

        if (rig["slots"] is JsonObject slots)
            ImportSwaps(c, result, slots, sourceFolder, targetFolder, layerToSlot, slotBone, byFile);
            SwapParts.Generate(c);
        HandBones.Add(c, targetFolder);
        result.Warnings.AddRange(EyeBones.Add(c, targetFolder).Skipped);

        ComputeTips(c, slotBone, slotFile);
        if (meshes)
        {
            if (rig["slots"] is JsonObject slots2)
                ApplyWholeChains(c, result, slots2, sourceFolder, targetFolder, layerToSlot, slotBone, slotOldBone);
            AddDefaultMeshes(c, targetFolder);
        }

        c.Validate();
        CharacterIO.Save(c, targetFolder);
        return result;
    }

    // ───────────────────────── 체인 끝점 ─────────────────────────

    [GeneratedRegex(@"^((?:hair|cloth)_.+)_(\d+)$")]
    private static partial Regex ChainBone();

    /// <summary>체인 뼈의 tip: 다음 번호 뼈의 기준점, 마지막 뼈는 그 조각 그림에서 기준점에서 가장 먼 점.</summary>
    private static void ComputeTips(ChibiCharacter c, Dictionary<string, string> slotBone, Dictionary<string, string> slotFile)
    {
        foreach (var bone in c.Bones)
        {
            var m = ChainBone().Match(bone.Name);
            if (!m.Success) continue;
            string next = $"{m.Groups[1].Value}_{int.Parse(m.Groups[2].Value) + 1}";
            int ni = c.BoneIndex(next);
            if (ni >= 0)
            {
                bone.Tip = (c.Bones[ni].PivotX, c.Bones[ni].PivotY);
                continue;
            }
            float best = -1;
            foreach (var (slot, b) in slotBone)
            {
                if (b != bone.Name || slot.EndsWith("_joint_line") || !slotFile.TryGetValue(slot, out var file)) continue;
                using var bmp = ImageTools.DecodeUnpremul(file);
                var px = bmp.GetPixelSpan();
                for (int y = 0; y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        if (px[y * bmp.RowBytes + x * 4 + 3] == 0) continue;
                        float dx = x + 0.5f - bone.PivotX, dy = y + 0.5f - bone.PivotY;
                        float d = dx * dx + dy * dy;
                        if (d > best)
                        {
                            best = d;
                            bone.Tip = (x + 0.5f, y + 0.5f);
                        }
                    }
            }
        }
    }

    // ───────────────────────── 안 자른 체인 그림 → 메시 ─────────────────────────

    private static void ApplyWholeChains(
        ChibiCharacter c, Result result, JsonObject slots, string sourceFolder, string targetFolder,
        Dictionary<string, string> layerToSlot, Dictionary<string, string> slotBone, Dictionary<string, string> slotOldBone)
    {
        foreach (var (group, node) in slots)
        {
            if (node is not JsonObject g) continue;
            if (g["whole"] is JsonObject wholes)
            {
                // 미쿠 모양: {whole: {left: 파일, right: 파일}} → 뼈 이름이 tail_<left|right>_ 로 시작하는 레이어들
                foreach (var (key, fileNode) in wholes)
                {
                    var pieces = slotOldBone.Where(kv => kv.Value.StartsWith($"tail_{key}_")).Select(kv => kv.Key).ToList();
                    ReplaceWithWhole(c, result, pieces, FullPath(sourceFolder, (string)fileNode!), targetFolder, slotBone);
                }
            }
            else if (group == "whole" && g["swap"] is JsonObject swap)
            {
                // 테토 모양: {swap: {이름: {file, instead_of: [레이어…]}}}
                foreach (var (_, v) in swap)
                {
                    if (v is not JsonObject w || w["instead_of"] is not JsonArray instead) continue;
                    var pieces = instead.Select(l => layerToSlot.GetValueOrDefault((string)l!)).OfType<string>().ToList();
                    ReplaceWithWhole(c, result, pieces, FullPath(sourceFolder, (string)w["file"]!), targetFolder, slotBone);
                }
            }
        }
    }

    private static void ReplaceWithWhole(
        ChibiCharacter c, Result result, List<string> pieces, string file, string targetFolder, Dictionary<string, string> slotBone)
    {
        pieces = pieces.Where(p => c.SlotIndex(p) >= 0).ToList();
        if (pieces.Count == 0)
        {
            result.Warnings.Add($"안 자른 그림 '{Path.GetFileName(file)}' 이 대신할 조각을 찾지 못했어요.");
            return;
        }
        var bones = pieces.Select(p => slotBone[p]).Distinct()
            .OrderBy(b => ChainBone().Match(b) is { Success: true } m ? int.Parse(m.Groups[2].Value) : 0).ToList();
        var first = ChainBone().Match(bones[0]);
        string name = first.Success ? first.Groups[1].Value : bones[0] + "_whole";

        var piece = SavePiece(file, name, targetFolder);
        if (piece == null)
        {
            result.Warnings.Add($"안 자른 그림 '{Path.GetFileName(file)}' 이 비어 있어요.");
            return;
        }

        // 자리 = 대신한 조각들 가운데 가장 앞 조각의 자리
        int at = pieces.Min(c.SlotIndex);
        c.Slots[at] = new Slot { Name = name, Attachment = name };
        foreach (var p in pieces)
        {
            if (c.Attachments.Remove(p))
                File.Delete(Path.Combine(targetFolder, ImagePath(p).Replace('/', Path.DirectorySeparatorChar)));
            int i = c.SlotIndex(p);
            if (i >= 0) c.Slots.RemoveAt(i);
            slotBone.Remove(p);
        }

        string parent = c.Bones[c.BoneIndex(bones[0])].Parent ?? bones[0];
        var a = new Attachment { Name = name, Type = Attachment.Region, Image = ImagePath(name), Rect = piece.Rect, Bone = parent };
        c.Attachments[name] = a;
        LoadTexture(a, targetFolder);
        MeshAuthoring.MakeMesh(c, name, parent, [bones]);
    }

    // ───────────────────────── 머리카락·치마 → 메시 ─────────────────────────

    private static void AddDefaultMeshes(ChibiCharacter c, string targetFolder)
    {
        var counts = new Dictionary<string, int>();
        foreach (var slot in c.Slots.ToList())
        {
            string? kind =
                slot.Name.StartsWith("front_hair") ? "front" :
                slot.Name.StartsWith("back_hair") || slot.Name == "back_center" ? "back" :
                slot.Name == "bottomwear" ? "skirt" : null;
            if (kind == null || slot.Attachment == null) continue;
            var a = c.Attachments[slot.Attachment];
            if (a.Type != Attachment.Region) continue;

            LoadTexture(a, targetFolder);
            var box = MeshAuthoring.OpaqueBounds(a);
            string parent = a.Bone!;
            int n = counts[kind] = counts.GetValueOrDefault(kind) + 1;
            string suffix = n == 1 ? "" : n.ToString();
            if (kind == "skirt")
            {
                var l = MeshAuthoring.AddHangingChain(c, $"cloth_skirt{suffix}_l", parent, box.X + box.W * 0.25f, box.Y, box.Y + box.H);
                var r = MeshAuthoring.AddHangingChain(c, $"cloth_skirt{suffix}_r", parent, box.X + box.W * 0.75f, box.Y, box.Y + box.H);
                MeshAuthoring.MakeMesh(c, a.Name, parent, [l, r]);
            }
            else
            {
                var chain = MeshAuthoring.AddHangingChain(c, $"hair_{kind}{suffix}_c", parent, box.X + box.W / 2f, box.Y, box.Y + box.H);
                MeshAuthoring.MakeMesh(c, a.Name, parent, [chain]);
            }
        }
    }

    private static void LoadTexture(Attachment a, string targetFolder)
    {
        if (a.Texture != null) return;
        using var bmp = SKBitmap.Decode(Path.Combine(targetFolder, a.Image.Replace('/', Path.DirectorySeparatorChar)));
        a.Texture = SKImage.FromBitmap(bmp);
    }

    // ───────────────────────── 뼈 ─────────────────────────

    [GeneratedRegex(@"^tail_(left|right)_(root|mid|tip)$")]
    private static partial Regex OldTailWords();

    [GeneratedRegex(@"^tail_([lr])_(\d+)$")]
    private static partial Regex OldTailNumbers();

    /// <summary>옛 뼈 이름을 표준 이름으로. (DESIGN.md 5장)</summary>
    public static string StandardBoneName(string name)
    {
        var m = OldTailWords().Match(name);
        if (m.Success)
        {
            string side = m.Groups[1].Value == "left" ? "l" : "r";
            string num = m.Groups[2].Value switch { "root" => "1", "mid" => "2", _ => "3" };
            return $"hair_tail_{side}_{num}";
        }
        m = OldTailNumbers().Match(name);
        if (m.Success) return $"hair_tail_{m.Groups[1].Value}_{m.Groups[2].Value}";
        return name;
    }

    private static void AddBones(ChibiCharacter c, JsonObject srcBones, Dictionary<string, string> rename, int bottom)
    {
        // root: x = 부모 없는 뼈(body)의 기준점 x, y = 보이는 그림의 맨 아래
        float rootX = c.CanvasWidth / 2f;
        foreach (var (_, n) in srcBones)
        {
            if (n!["parent"] == null)
            {
                rootX = (float)n["pivot"]![0]!;
                break;
            }
        }
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = rootX, PivotY = bottom });

        // 부모가 먼저 오게 차례로 넣어요.
        var pending = srcBones.Select(kv => kv.Key).ToList();
        var added = new HashSet<string>();
        while (pending.Count > 0)
        {
            int before = pending.Count;
            for (int i = 0; i < pending.Count; i++)
            {
                var o = srcBones[pending[i]]!.AsObject();
                string? parent = (string?)o["parent"];
                if (parent != null && !added.Contains(parent)) continue;
                c.Bones.Add(new Bone
                {
                    Name = rename[pending[i]],
                    Parent = parent == null ? "root" : rename[parent],
                    PivotX = (float)o["pivot"]![0]!,
                    PivotY = (float)o["pivot"]![1]!,
                });
                added.Add(pending[i]);
                pending.RemoveAt(i--);
            }
            if (pending.Count == before)
                throw new InvalidDataException("rig.json 의 뼈 부모 관계가 이어지지 않아요: " + string.Join(", ", pending));
        }
    }

    // ───────────────────────── 바꿔 끼우기 ─────────────────────────

    private static void ImportSwaps(
        ChibiCharacter c, Result result, JsonObject slots, string sourceFolder, string targetFolder,
        Dictionary<string, string> layerToSlot, Dictionary<string, string> slotBone,
        Dictionary<string, string?> byFile)
    {
        foreach (var (group, node) in slots)
        {
            if (node is not JsonObject g || g["swap"] is not JsonObject swap) continue;

            if (g["layer"] != null)
            {
                // 칸 하나짜리 묶음 (손): {layer, swap: {값: 파일}}
                string slot = layerToSlot[(string)g["layer"]!];
                var values = new Dictionary<string, Dictionary<string, string?>>
                {
                    ["default"] = new() { [slot] = c.Slots[c.SlotIndex(slot)].Attachment },
                };
                foreach (var (value, fileNode) in swap)
                {
                    if (value == "default") continue; // 기본 레이어 그림과 같아요
                    string file = FullPath(sourceFolder, (string)fileNode!);
                    values[value] = new()
                    {
                        [slot] = GetOrAdd(c, byFile, file, $"{group}/{value}", slotBone[slot], targetFolder),
                    };
                }
                c.Swaps[group] = values;
            }
            else if (g["layers"] is JsonArray layers)
            {
                // 칸 여러 개짜리 묶음 (표정): {layers, swap: {값: {칸: 파일}}}
                var baseSlots = layers.Select(l => layerToSlot[(string)l!]).ToList();
                var rawToSlot = layers.ToDictionary(l => (string)l!, l => layerToSlot[(string)l!]);

                // 덧붙는 표시: swap 에 있지만 layers 에 없는 이름 → 평소 비어 있는 칸
                var extras = new List<string>();
                foreach (var (_, set) in swap)
                    foreach (var (part, _) in set!.AsObject())
                        if (!rawToSlot.ContainsKey(part) && !extras.Contains(part))
                            extras.Add(part);
                string extraBone = AddExtraSlots(c, result, extras, slotBone, slotBone[baseSlots[0]]);
                foreach (var e in extras) slotBone[Normalize(e)] = extraBone;

                // 1차: 자기 폴더의 파일부터 이름을 붙여요(빌려 쓰는 파일이 주인 이름을 갖게).
                foreach (var (value, set) in swap)
                {
                    foreach (var (part, fileNode) in set!.AsObject())
                    {
                        string file = FullPath(sourceFolder, (string)fileNode!);
                        if (Path.GetFileName(Path.GetDirectoryName(file)) != value) continue;
                        string slot = rawToSlot.TryGetValue(part, out var s) ? s : Normalize(part);
                        GetOrAdd(c, byFile, file, $"{group}/{value}/{slot}", slotBone[slot], targetFolder);
                    }
                }

                var values = new Dictionary<string, Dictionary<string, string?>>();
                var def = new Dictionary<string, string?>();
                foreach (var s in baseSlots) def[s] = c.Slots[c.SlotIndex(s)].Attachment;
                foreach (var e in extras) def[Normalize(e)] = null;
                values["default"] = def;

                foreach (var (value, setNode) in swap)
                {
                    var set = setNode!.AsObject();
                    var map = new Dictionary<string, string?>();
                    foreach (var (raw, slot) in rawToSlot)
                    {
                        map[slot] = set[raw] == null
                            ? null
                            : GetOrAdd(c, byFile, FullPath(sourceFolder, (string)set[raw]!), $"{group}/{value}/{slot}", slotBone[slot], targetFolder);
                    }
                    foreach (var e in extras)
                    {
                        string slot = Normalize(e);
                        map[slot] = set[e] == null
                            ? null
                            : GetOrAdd(c, byFile, FullPath(sourceFolder, (string)set[e]!), $"{group}/{value}/{slot}", slotBone[slot], targetFolder);
                    }
                    values[value] = map;
                }
                c.Swaps[group] = values;

                if (group == "face" && values.ContainsKey("calm"))
                {
                    var role = new SwapRole { Swap = "face", Value = "calm" };
                    foreach (var s in baseSlots)
                        if (s.StartsWith("eyelash") || s.StartsWith("irides") || s.StartsWith("eyewhite"))
                            role.Slots.Add(s);
                    c.Roles["eyes_closed"] = role;
                }
            }
            // 안 자른 체인 그림(whole)은 메시 단계에서 다뤄요.
        }
    }

    /// <summary>덧붙는 표시의 칸을 만들어요. 자리 규칙은 DESIGN.md 10장 표. 돌려주는 값은 그 칸들이 붙을 뼈.</summary>
    private static string AddExtraSlots(
        ChibiCharacter c, Result result, List<string> extras, Dictionary<string, string> slotBone, string fallbackBone)
    {
        if (extras.Count == 0) return fallbackBone;
        int face = c.SlotIndex("face");
        string bone = fallbackBone;
        if (face < 0)
        {
            result.Warnings.Add("'face' 칸이 없어서 덧붙는 표시를 맨 앞에 뒀어요.");
            face = 0;
        }
        else
        {
            bone = slotBone["face"];
        }

        // face 바로 앞, 뒤에서 앞으로: blush → tears → sweat → 그 밖
        var known = new[] { "blush", "tears", "sweat" };
        var behindToFront = new List<string>();
        foreach (var k in known)
            if (extras.Contains(k)) behindToFront.Add(k);
        foreach (var e in extras)
        {
            if (e == "anger" || known.Contains(e)) continue;
            behindToFront.Add(e);
            result.Warnings.Add($"덧붙는 표시 '{e}' 의 자리를 몰라서 face 바로 앞에 뒀어요.");
        }
        // Slots 는 앞 → 뒤 순서라, 뒤집어서 face 자리에 끼워 넣어요.
        behindToFront.Reverse();
        c.Slots.InsertRange(face, behindToFront.Select(e => new Slot { Name = Normalize(e), Attachment = null }));
        if (extras.Contains("anger"))
            c.Slots.Insert(0, new Slot { Name = "anger", Attachment = null });
        return bone;
    }

    private static string? GetOrAdd(
        ChibiCharacter c, Dictionary<string, string?> byFile, string file, string name, string bone, string targetFolder)
    {
        if (byFile.TryGetValue(file, out var existing)) return existing;
        var piece = SavePiece(file, name, targetFolder);
        byFile[file] = piece?.Name;
        if (piece == null) return null;
        c.Attachments[name] = new Attachment
        {
            Name = name, Type = Attachment.Region, Image = ImagePath(name), Rect = piece.Rect, Bone = bone,
        };
        return name;
    }

    // ───────────────────────── 그림 ─────────────────────────

    private static string ImagePath(string attachmentName) => $"images/{attachmentName}.png";

    private static string FullPath(string folder, string relative) =>
        Path.GetFullPath(Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>이름을 소문자로, 빈칸·'-' 는 '_' 로.</summary>
    public static string Normalize(string name) => name.ToLowerInvariant().Replace(' ', '_').Replace('-', '_');

    /// <summary>그림을 불투명 범위(+여백)로 잘라 저장해요. 알파가 전부 0 이면 null.</summary>
    private static Piece? SavePiece(string file, string name, string targetFolder)
    {
        using var bmp = ImageTools.DecodeUnpremul(file);
        var box = ImageTools.OpaqueBounds(bmp, 0);
        if (box == null) return null;
        var (x0, y0, x1, y1) = box.Value; // 포함 범위
        int cx0 = Math.Max(0, x0 - Padding), cy0 = Math.Max(0, y0 - Padding);
        int cx1 = Math.Min(bmp.Width - 1, x1 + Padding), cy1 = Math.Min(bmp.Height - 1, y1 + Padding);
        int w = cx1 - cx0 + 1, h = cy1 - cy0 + 1;

        string outPath = Path.Combine(targetFolder, ImagePath(name).Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        using var crop = ImageTools.Crop(bmp, cx0, cy0, w, h);
        ImageTools.SavePng(crop, outPath);
        return new Piece { Name = name, Rect = new RectF(cx0, cy0, w, h), BottomY = y1 + 1 };
    }
}
