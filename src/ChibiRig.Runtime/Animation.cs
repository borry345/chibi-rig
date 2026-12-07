using System.Text.Json;
using System.Text.Json.Nodes;

namespace ChibiRig;

public enum CurveKind { Linear, Step, Smooth, Bezier }

/// <summary>이 키에서 다음 키까지의 보간 곡선.</summary>
public readonly record struct Curve(CurveKind Kind, float X1 = 0, float Y1 = 0, float X2 = 1, float Y2 = 1)
{
    public static readonly Curve Linear = new(CurveKind.Linear);
    public static readonly Curve Step = new(CurveKind.Step);
    public static readonly Curve Smooth = new(CurveKind.Smooth);

    /// <summary>진행 u(0~1) → 섞는 비율 f(u).</summary>
    public float Apply(float u)
    {
        switch (Kind)
        {
            case CurveKind.Step: return 0;
            case CurveKind.Smooth: return u * u * (3 - 2 * u);
            case CurveKind.Bezier:
            {
                // CSS cubic-bezier: x(s) = u 인 s 를 이분법으로 찾고 y(s) 를 돌려줘요.
                float lo = 0, hi = 1;
                for (int i = 0; i < 40; i++)
                {
                    float mid = (lo + hi) / 2;
                    if (Bez(mid, X1, X2) < u) lo = mid; else hi = mid;
                }
                return Bez((lo + hi) / 2, Y1, Y2);
            }
            default: return u;
        }
    }

    private static float Bez(float s, float p1, float p2)
    {
        float inv = 1 - s;
        return 3 * inv * inv * s * p1 + 3 * inv * s * s * p2 + s * s * s;
    }
}

public enum BoneProp { Rotate, Translate, Scale }

public struct BoneKey
{
    public float T;
    /// <summary>rotate 는 X 만 써요.</summary>
    public float X, Y;
    public Curve Curve;
}

public abstract class Track;

public sealed class BoneTrack : Track
{
    public required string Bone { get; init; }
    public required BoneProp Prop { get; init; }
    /// <summary>시각 순서.</summary>
    public List<BoneKey> Keys { get; } = [];

    /// <summary>시각 t 의 값. 첫 키 앞·마지막 키 뒤는 그 키의 값.</summary>
    public (float X, float Y) Sample(float t)
    {
        if (Keys.Count == 0) return Prop == BoneProp.Scale ? (1, 1) : (0, 0);
        if (t <= Keys[0].T) return (Keys[0].X, Keys[0].Y);
        for (int i = 0; i + 1 < Keys.Count; i++)
        {
            var a = Keys[i];
            var b = Keys[i + 1];
            if (t >= b.T) continue;
            float u = (t - a.T) / (b.T - a.T);
            float f = a.Curve.Apply(u);
            return (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
        }
        return (Keys[^1].X, Keys[^1].Y);
    }
}

public struct SwapKey
{
    public float T;
    public string Value;
}

/// <summary>글자 값이 계단식으로 바뀌는 트랙(바꿔 끼우기·그리는 순서).</summary>
public abstract class StepTrack : Track
{
    public List<SwapKey> Keys { get; } = [];

    /// <summary>계단식: 그 시각부터 그 값. 첫 키 앞은 첫 키의 값.</summary>
    public virtual string? Sample(float t)
    {
        if (Keys.Count == 0) return null;
        string value = Keys[0].Value;
        foreach (var k in Keys)
        {
            if (k.T > t) break;
            value = k.Value;
        }
        return value;
    }
}

public sealed class SwapTrack : StepTrack
{
    public required string Swap { get; init; }
}

/// <summary>칸 하나의 그리는 순서를 동작 중에 바꿔요. 값: default · front · back · above:칸.</summary>
public sealed class OrderTrack : StepTrack
{
    public const string Default = "default", Front = "front", Back = "back", AbovePrefix = "above:";

    public required string Slot { get; init; }

    /// <summary>첫 키 앞은 원래 자리예요(바꿔 끼우기와 달리 첫 키의 값을 앞으로 끌어오지 않아요).</summary>
    public override string? Sample(float t) => Keys.Count == 0 || t < Keys[0].T ? null : base.Sample(t);

    public static bool IsValue(string v) => v is Default or Front or Back || (v.StartsWith(AbovePrefix) && v.Length > AbovePrefix.Length);
}

/// <summary>재생기가 모르는 종류의 트랙. 건너뛰지만 저장할 때는 그대로 남겨요.</summary>
public sealed class UnknownTrack : Track
{
    public required JsonNode Raw { get; init; }
}

public sealed class ChibiAnimation
{
    public const string FormatName = "chibi-rig-animation";
    public const int FormatVersion = 1;

    public string Name { get; set; } = "";
    public float Duration { get; set; } = 1;
    public bool Loop { get; set; } = true;
    /// <summary>이 동작 동안 끌 공통 동작 이름.</summary>
    public List<string> CommonOff { get; } = [];
    public List<Track> Tracks { get; } = [];
    public List<string> Warnings { get; } = [];

    /// <summary>지난 시간 → 동작 시각. 반복이면 되감고, 아니면 끝에서 멈춰요.</summary>
    public float LocalTime(double elapsed)
    {
        if (elapsed <= 0 || Duration <= 0) return 0;
        if (Loop) return (float)(elapsed % Duration);
        return (float)Math.Min(elapsed, Duration);
    }

    public BoneTrack? FindBoneTrack(string bone, BoneProp prop) =>
        Tracks.OfType<BoneTrack>().FirstOrDefault(t => t.Bone == bone && t.Prop == prop);

    public SwapTrack? FindSwapTrack(string swap) =>
        Tracks.OfType<SwapTrack>().FirstOrDefault(t => t.Swap == swap);

    public OrderTrack? FindOrderTrack(string slot) =>
        Tracks.OfType<OrderTrack>().FirstOrDefault(t => t.Slot == slot);

    // ───────────────────────── 읽기·쓰기 ─────────────────────────

    public static ChibiAnimation Load(string path) => Parse(File.ReadAllText(path));

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, ToJson());
    }

    public static ChibiAnimation Parse(string json)
    {
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        })!.AsObject();
        if ((string?)root["format"] != FormatName) throw new InvalidDataException("chibi-rig 동작 형식이 아니에요.");
        if (((int?)root["version"] ?? 0) > FormatVersion) throw new InvalidDataException("더 새 판의 동작 파일이에요.");

        var a = new ChibiAnimation
        {
            Name = (string?)root["name"] ?? "",
            Duration = (float?)root["duration"] ?? 1,
            Loop = (bool?)root["loop"] ?? true,
        };
        if (root["commonOff"] is JsonArray off)
            foreach (var n in off) a.CommonOff.Add((string)n!);

        foreach (var n in root["tracks"]?.AsArray() ?? [])
        {
            var o = n!.AsObject();
            string type = (string?)o["type"] ?? "";
            if (type == "bone")
            {
                var prop = (string?)o["prop"] switch
                {
                    "rotate" => BoneProp.Rotate,
                    "translate" => BoneProp.Translate,
                    "scale" => BoneProp.Scale,
                    var p => throw new InvalidDataException($"모르는 속성 '{p}'"),
                };
                var track = new BoneTrack { Bone = (string)o["bone"]!, Prop = prop };
                foreach (var kn in o["keys"]!.AsArray())
                {
                    var k = kn!.AsObject();
                    var key = new BoneKey { T = (float)k["t"]!, Curve = ParseCurve(k["curve"]) };
                    if (k["v"] is JsonArray v)
                    {
                        key.X = (float)v[0]!;
                        key.Y = (float)v[1]!;
                    }
                    else
                    {
                        key.X = (float)k["v"]!;
                    }
                    track.Keys.Add(key);
                }
                track.Keys.Sort((x, y) => x.T.CompareTo(y.T));
                a.Tracks.Add(track);
            }
            else if (type == "swap")
            {
                var track = new SwapTrack { Swap = (string)o["swap"]! };
                foreach (var kn in o["keys"]!.AsArray())
                    track.Keys.Add(new SwapKey { T = (float)kn!["t"]!, Value = (string)kn["v"]! });
                track.Keys.Sort((x, y) => x.T.CompareTo(y.T));
                a.Tracks.Add(track);
            }
            else if (type == "order")
            {
                var track = new OrderTrack { Slot = (string)o["slot"]! };
                foreach (var kn in o["keys"]!.AsArray())
                {
                    string v = (string?)kn!["v"] ?? OrderTrack.Default;
                    track.Keys.Add(new SwapKey { T = (float)kn["t"]!, Value = OrderTrack.IsValue(v) ? v : OrderTrack.Default });
                }
                track.Keys.Sort((x, y) => x.T.CompareTo(y.T));
                a.Tracks.Add(track);
            }
            else
            {
                a.Warnings.Add($"동작 '{a.Name}': 모르는 트랙 종류 '{type}' 를 건너뛰어요.");
                a.Tracks.Add(new UnknownTrack { Raw = o.DeepClone() });
            }
        }
        return a;
    }

    private static Curve ParseCurve(JsonNode? n)
    {
        if (n is JsonArray arr) return new Curve(CurveKind.Bezier, (float)arr[0]!, (float)arr[1]!, (float)arr[2]!, (float)arr[3]!);
        return (string?)n switch
        {
            "step" => Curve.Step,
            "smooth" => Curve.Smooth,
            _ => Curve.Linear,
        };
    }

    public string ToJson()
    {
        var root = new JsonObject
        {
            ["format"] = FormatName,
            ["version"] = FormatVersion,
            ["name"] = Name,
            ["duration"] = Duration,
            ["loop"] = Loop,
        };
        if (CommonOff.Count > 0) root["commonOff"] = new JsonArray(CommonOff.Select(s => (JsonNode)s).ToArray());
        var tracks = new JsonArray();
        foreach (var t in Tracks)
        {
            switch (t)
            {
                case BoneTrack b:
                {
                    var keys = new JsonArray();
                    foreach (var k in b.Keys)
                    {
                        var o = new JsonObject { ["t"] = k.T };
                        o["v"] = b.Prop == BoneProp.Rotate ? k.X : new JsonArray(k.X, k.Y);
                        if (k.Curve.Kind == CurveKind.Step) o["curve"] = "step";
                        else if (k.Curve.Kind == CurveKind.Smooth) o["curve"] = "smooth";
                        else if (k.Curve.Kind == CurveKind.Bezier) o["curve"] = new JsonArray(k.Curve.X1, k.Curve.Y1, k.Curve.X2, k.Curve.Y2);
                        keys.Add(o);
                    }
                    tracks.Add(new JsonObject
                    {
                        ["type"] = "bone", ["bone"] = b.Bone,
                        ["prop"] = b.Prop.ToString().ToLowerInvariant(), ["keys"] = keys,
                    });
                    break;
                }
                case SwapTrack s:
                {
                    var keys = new JsonArray();
                    foreach (var k in s.Keys) keys.Add(new JsonObject { ["t"] = k.T, ["v"] = k.Value });
                    tracks.Add(new JsonObject { ["type"] = "swap", ["swap"] = s.Swap, ["keys"] = keys });
                    break;
                }
                case OrderTrack r:
                {
                    var keys = new JsonArray();
                    foreach (var k in r.Keys) keys.Add(new JsonObject { ["t"] = k.T, ["v"] = k.Value });
                    tracks.Add(new JsonObject { ["type"] = "order", ["slot"] = r.Slot, ["keys"] = keys });
                    break;
                }
                case UnknownTrack u:
                    tracks.Add(u.Raw.DeepClone());
                    break;
            }
        }
        root["tracks"] = tracks;
        return root.ToJsonString(CharacterIO.WriteOptions);
    }
}
