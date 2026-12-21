using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace ChibiRig;

/// <summary>character.json 읽기·쓰기.</summary>
public static class CharacterIO
{
    public const string FileName = "character.json";

    internal static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };

    /// <summary>폴더에서 character.json 과 그림을 읽어요.</summary>
    public static ChibiCharacter Load(string folder)
    {
        var c = Parse(File.ReadAllText(Path.Combine(folder, FileName)));
        foreach (var a in c.Attachments.Values)
        {
            if (a.Image.Length == 0) continue;
            string path = Path.Combine(folder, a.Image.Replace('/', Path.DirectorySeparatorChar));
            using var bmp = SKBitmap.Decode(path) ?? throw new InvalidDataException($"그림을 읽지 못했어요: {a.Image}");
            a.Texture = SKImage.FromBitmap(bmp);
        }

        string animDir = Path.Combine(folder, AnimationFolder);
        if (Directory.Exists(animDir))
        {
            foreach (string path in Directory.GetFiles(animDir, "*.json").Order(StringComparer.Ordinal))
            {
                var anim = ChibiAnimation.Load(path);
                if (anim.Name.Length == 0) anim.Name = Path.GetFileNameWithoutExtension(path);
                c.Animations[anim.Name] = anim;
                c.Warnings.AddRange(anim.Warnings);
            }
        }
        return c;
    }

    public const string AnimationFolder = "animations";

    /// <summary>동작 하나를 animations/&lt;이름&gt;.json 으로 저장해요.</summary>
    public static void SaveAnimation(ChibiAnimation animation, string folder) =>
        animation.Save(Path.Combine(folder, AnimationFolder, animation.Name + ".json"));

    /// <summary>character.json 내용만 저장해요(그림 파일은 그대로).</summary>
    public static void Save(ChibiCharacter c, string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, FileName), ToJson(c));
    }

    public static ChibiCharacter Parse(string json)
    {
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        })!.AsObject();

        if ((string?)root["format"] != ChibiCharacter.FormatName)
            throw new InvalidDataException("chibi-rig 형식이 아니에요.");
        int version = (int?)root["version"] ?? 0;
        if (version > ChibiCharacter.FormatVersion)
            throw new InvalidDataException($"더 새 판(version {version})의 파일이에요.");

        var c = new ChibiCharacter { Name = (string?)root["name"] ?? "" };
        var canvas = root["canvas"]!.AsArray();
        c.CanvasWidth = (int)canvas[0]!;
        c.CanvasHeight = (int)canvas[1]!;

        foreach (var n in root["bones"]!.AsArray())
        {
            var o = n!.AsObject();
            var pivot = o["pivot"]!.AsArray();
            var bone = new Bone
            {
                Name = (string)o["name"]!,
                Parent = (string?)o["parent"],
                PivotX = (float)pivot[0]!,
                PivotY = (float)pivot[1]!,
            };
            if (o["tip"] is JsonArray tip) bone.Tip = ((float)tip[0]!, (float)tip[1]!);
            c.Bones.Add(bone);
        }

        foreach (var n in root["slots"]!.AsArray())
        {
            var o = n!.AsObject();
            c.Slots.Add(new Slot { Name = (string)o["name"]!, Attachment = (string?)o["attachment"], Clip = (string?)o["clip"] });
        }
        // 클리핑: 없는 칸·자기 자신·또 잘리는 칸을 마스크로 쓰면 그 clip 은 버려요.
        foreach (var s in c.Slots)
        {
            if (s.Clip == null) continue;
            int mi = c.SlotIndex(s.Clip);
            string? why = mi < 0 ? "그런 칸이 없어요" : s.Clip == s.Name ? "자기 자신이에요" : c.Slots[mi].Clip != null ? "그 칸도 잘리는 칸이에요" : null;
            if (why == null) continue;
            c.Warnings.Add($"칸 '{s.Name}': clip '{s.Clip}' 을 건너뛰어요({why}).");
            s.Clip = null;
        }

        if (root["attachments"] is JsonObject atts)
        {
            foreach (var (name, n) in atts)
            {
                var o = n!.AsObject();
                string type = (string?)o["type"] ?? "";
                if (type != Attachment.Region && type != Attachment.Mesh)
                {
                    c.Warnings.Add($"그림 '{name}': 모르는 종류 '{type}' 를 건너뛰어요.");
                    // 칸이 가리킬 수 있으니 이름은 남겨 두고 그리지는 않아요.
                    c.Attachments[name] = new Attachment { Name = name, Type = type };
                    continue;
                }
                var a = new Attachment { Name = name, Type = type, Image = (string?)o["image"] ?? "" };
                var r = o["rect"]!.AsArray();
                a.Rect = new RectF((float)r[0]!, (float)r[1]!, (float)r[2]!, (float)r[3]!);
                a.Flip = (bool?)o["flip"] ?? false;
                if (type == Attachment.Region)
                {
                    a.Bone = (string)o["bone"]!;
                }
                else
                {
                    var vs = o["vertices"]!.AsArray();
                    a.Vertices = new float[vs.Count * 2];
                    for (int i = 0; i < vs.Count; i++)
                    {
                        a.Vertices[i * 2] = (float)vs[i]![0]!;
                        a.Vertices[i * 2 + 1] = (float)vs[i]![1]!;
                    }
                    var ts = o["triangles"]!.AsArray();
                    a.Triangles = new ushort[ts.Count * 3];
                    for (int i = 0; i < ts.Count; i++)
                        for (int k = 0; k < 3; k++)
                            a.Triangles[i * 3 + k] = (ushort)(int)ts[i]![k]!;
                    var ws = o["weights"]!.AsArray();
                    a.Weights = new BoneWeight[ws.Count][];
                    for (int i = 0; i < ws.Count; i++)
                    {
                        var list = ws[i]!.AsArray();
                        a.Weights[i] = new BoneWeight[list.Count];
                        for (int k = 0; k < list.Count; k++)
                            a.Weights[i][k] = new BoneWeight((string)list[k]![0]!, (float)list[k]![1]!);
                    }
                    a.Gen = o["gen"]?.DeepClone();
                }
                c.Attachments[name] = a;
            }
        }

        if (root["swaps"] is JsonObject swaps)
        {
            foreach (var (group, gv) in swaps)
            {
                var values = new Dictionary<string, Dictionary<string, string?>>();
                foreach (var (value, sv) in gv!.AsObject())
                {
                    var map = new Dictionary<string, string?>();
                    foreach (var (slot, att) in sv!.AsObject()) map[slot] = (string?)att;
                    values[value] = map;
                }
                c.Swaps[group] = values;
            }
        }

        if (root["roles"] is JsonObject roles)
        {
            foreach (var (name, n) in roles)
            {
                var o = n!.AsObject();
                var role = new SwapRole { Swap = (string)o["swap"]!, Value = (string)o["value"]! };
                if (o["slots"] is JsonArray slots)
                    foreach (var s in slots) role.Slots.Add((string)s!);
                c.Roles[name] = role;
            }
        }

        if (root["common"] is JsonObject common)
        {
            foreach (var (name, n) in common)
            {
                var setting = new CommonSetting();
                if (n is JsonObject o)
                {
                    if (o["enabled"] != null) setting.Enabled = (bool)o["enabled"]!;
                    if (o["scale"] != null) setting.Scale = (float)o["scale"]!;
                }
                else if (n != null)
                {
                    setting.Enabled = (bool)n;
                }
                c.Common[name] = setting;
            }
        }

        c.Validate();
        return c;
    }

    public static string ToJson(ChibiCharacter c)
    {
        var root = new JsonObject
        {
            ["format"] = ChibiCharacter.FormatName,
            ["version"] = c.SaveVersion,
            ["name"] = c.Name,
            ["canvas"] = new JsonArray(c.CanvasWidth, c.CanvasHeight),
        };

        var bones = new JsonArray();
        foreach (var b in c.Bones)
        {
            var o = new JsonObject
            {
                ["name"] = b.Name,
                ["parent"] = b.Parent,
                ["pivot"] = new JsonArray(b.PivotX, b.PivotY),
            };
            if (b.Tip is { } tip) o["tip"] = new JsonArray(tip.X, tip.Y);
            bones.Add(o);
        }
        root["bones"] = bones;

        var slots = new JsonArray();
        foreach (var s in c.Slots)
        {
            var o = new JsonObject { ["name"] = s.Name, ["attachment"] = s.Attachment };
            if (s.Clip != null) o["clip"] = s.Clip;
            slots.Add(o);
        }
        root["slots"] = slots;

        var atts = new JsonObject();
        foreach (var a in c.Attachments.Values)
        {
            var o = new JsonObject
            {
                ["type"] = a.Type,
                ["image"] = a.Image,
                ["rect"] = new JsonArray(a.Rect.X, a.Rect.Y, a.Rect.W, a.Rect.H),
            };
            if (a.Flip) o["flip"] = true;
            if (a.Type == Attachment.Region)
            {
                o["bone"] = a.Bone;
            }
            else if (a.Type == Attachment.Mesh)
            {
                var vs = new JsonArray();
                for (int i = 0; i < a.Vertices.Length; i += 2)
                    vs.Add(new JsonArray(a.Vertices[i], a.Vertices[i + 1]));
                o["vertices"] = vs;
                var ts = new JsonArray();
                for (int i = 0; i < a.Triangles.Length; i += 3)
                    ts.Add(new JsonArray((int)a.Triangles[i], (int)a.Triangles[i + 1], (int)a.Triangles[i + 2]));
                o["triangles"] = ts;
                var ws = new JsonArray();
                foreach (var list in a.Weights)
                {
                    var arr = new JsonArray();
                    foreach (var w in list) arr.Add(new JsonArray(w.Bone, w.Weight));
                    ws.Add(arr);
                }
                o["weights"] = ws;
                if (a.Gen != null) o["gen"] = a.Gen.DeepClone();
            }
            atts[a.Name] = o;
        }
        root["attachments"] = atts;

        var swaps = new JsonObject();
        foreach (var (group, values) in c.Swaps)
        {
            var gv = new JsonObject();
            foreach (var (value, map) in values)
            {
                var sv = new JsonObject();
                foreach (var (slot, att) in map) sv[slot] = att;
                gv[value] = sv;
            }
            swaps[group] = gv;
        }
        root["swaps"] = swaps;

        var roles = new JsonObject();
        foreach (var (name, role) in c.Roles)
        {
            var slotsArr = new JsonArray();
            foreach (var s in role.Slots) slotsArr.Add(s);
            roles[name] = new JsonObject { ["swap"] = role.Swap, ["value"] = role.Value, ["slots"] = slotsArr };
        }
        root["roles"] = roles;

        if (c.Common.Count > 0)
        {
            var common = new JsonObject();
            foreach (var (name, s) in c.Common)
                common[name] = new JsonObject { ["enabled"] = s.Enabled, ["scale"] = s.Scale };
            root["common"] = common;
        }

        return root.ToJsonString(WriteOptions);
    }
}
