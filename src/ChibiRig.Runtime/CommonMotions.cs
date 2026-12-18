using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ChibiRig;

/// <summary>공통 동작 규칙 하나. (DESIGN.md 8장 rules/common_motions.json)</summary>
public abstract class CommonMotion
{
    public required string Name { get; init; }
}

/// <summary>이름이 맞는 뼈에 사인 곡선으로 from~to 를 오가요.</summary>
public sealed class WaveMotion : CommonMotion
{
    public required string Bones { get; init; }   // '*' 는 아무 글자
    public required BoneProp Prop { get; init; }
    public (float X, float Y) From, To;
    public float Period = 1;
    public float DelayPerIndex, GrowPerIndex;

    private Regex? _regex;

    public bool Matches(string bone)
    {
        _regex ??= new Regex("^" + Regex.Escape(Bones).Replace("\\*", ".*") + "$");
        return _regex.IsMatch(bone);
    }

    /// <summary>뼈 이름 끝의 번호(체인 번호). 없으면 1.</summary>
    public static int ChainIndex(string bone)
    {
        int i = bone.Length;
        while (i > 0 && char.IsDigit(bone[i - 1])) i--;
        return i < bone.Length && i > 0 && bone[i - 1] == '_' ? int.Parse(bone.AsSpan(i)) : 1;
    }

    /// <summary>값 = 가운데 + 폭 × 세기 × sin(2π × (T − delay × (n − 1)) / period).</summary>
    public (float X, float Y) Value(double time, int n, float scale)
    {
        float strength = (1 + GrowPerIndex * (n - 1)) * scale;
        float s = (float)Math.Sin(2 * Math.PI * (time - DelayPerIndex * (n - 1)) / Period) * strength;
        return ((From.X + To.X) / 2 + (To.X - From.X) / 2 * s, (From.Y + To.Y) / 2 + (To.Y - From.Y) / 2 * s);
    }
}

/// <summary>intervals 를 차례로 돌며 기다렸다가 hold 초 동안 역할(role)의 칸들을 바꿔요.</summary>
public sealed class PulseMotion : CommonMotion
{
    public required string Role { get; init; }
    public double[] Intervals = [];
    public double Hold;
    /// <summary>눈꺼풀로 깜빡이는 설정. 없으면 바꿔 끼우기만 해요. (DESIGN.md 21-3)</summary>
    public PulseLid? Lid;

    /// <summary>
    /// 눈꺼풀 깜빡임 값: 1 = 뜸, 0 = 감음. 깜빡임은 Active 와 같은 때에 시작해서 close + closed + open 초 동안 이어져요.
    /// </summary>
    public float LidFactor(double time)
    {
        if (Lid == null || Intervals.Length == 0) return 1;
        double cycle = Intervals.Sum() + Hold * Intervals.Length;
        if (cycle <= 0) return 1;
        double t = time % cycle, start = 0, best = double.MaxValue;
        foreach (double wait in Intervals)
        {
            start += wait;
            // 이번 주기에서 시작한 깜빡임, 또는 앞 주기의 끝에서 시작해 넘어온 깜빡임
            double e = t >= start ? t - start : t + cycle - start;
            if (e < best) best = e;
            start += Hold;
        }
        return Lid.Factor(best);
    }

    public bool Active(double time)
    {
        if (Intervals.Length == 0 || Hold <= 0) return false;
        double cycle = Intervals.Sum() + Hold * Intervals.Length;
        double t = time % cycle;
        foreach (double wait in Intervals)
        {
            if (t < wait) return false;
            t -= wait;
            if (t < Hold) return true;
            t -= Hold;
        }
        return false;
    }
}

/// <summary>눈꺼풀 깜빡임: 뼈의 세로 크기에 곱할 값이 close 초 동안 1 → 0, closed 초 동안 0, open 초 동안 0 → 1.</summary>
public sealed class PulseLid
{
    public required string Bones { get; init; }   // '*' 는 아무 글자
    public double Close, Closed, Open;
    /// <summary>값이 이것보다 작은 동안 역할의 그림으로 바꿔 끼워요(BlinkStyle.LidAndImage 일 때).</summary>
    public float SwapBelow;

    private Regex? _regex;

    public bool Matches(string bone)
    {
        _regex ??= new Regex("^" + Regex.Escape(Bones).Replace("\\*", ".*") + "$");
        return _regex.IsMatch(bone);
    }

    /// <summary>깜빡임이 시작하고 elapsed 초 지난 때의 값.</summary>
    public float Factor(double elapsed)
    {
        if (elapsed < 0) return 1;
        if (elapsed < Close) return 1 - Smooth(elapsed / Close);
        elapsed -= Close;
        if (elapsed < Closed) return 0;
        elapsed -= Closed;
        return elapsed < Open ? Smooth(elapsed / Open) : 1;
    }

    private static float Smooth(double u) => (float)(u * u * (3 - 2 * u));
}

/// <summary>눈꺼풀 뼈가 있는 캐릭터의 깜빡임 방식. 앱이 골라요. (DESIGN.md 21-3)</summary>
public enum BlinkStyle
{
    /// <summary>눈꺼풀이 내려오고, 거의 감긴 동안은 감은 눈 그림.</summary>
    LidAndImage,
    /// <summary>눈꺼풀만. 다 감기면 속눈썹이 일자.</summary>
    LidOnly,
}

public sealed class CommonMotions
{
    public const string FormatName = "chibi-rig-common";

    public List<CommonMotion> Motions { get; } = [];
    public List<string> Warnings { get; } = [];

    public static CommonMotions Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>라이브러리에 들어 있는 기본 규칙 파일(rules/common_motions.json).</summary>
    public static CommonMotions LoadDefault()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ChibiRig.common_motions.json")
            ?? throw new InvalidOperationException("기본 공통 동작 파일이 라이브러리에 없어요.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static CommonMotions Parse(string json)
    {
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        })!.AsObject();
        if ((string?)root["format"] != FormatName) throw new InvalidDataException("chibi-rig 공통 동작 형식이 아니에요.");

        var result = new CommonMotions();
        foreach (var n in root["motions"]?.AsArray() ?? [])
        {
            var o = n!.AsObject();
            string name = (string?)o["name"] ?? "";
            string type = (string?)o["type"] ?? "";
            if (type == "wave")
            {
                var prop = (string?)o["prop"] switch
                {
                    "rotate" => BoneProp.Rotate,
                    "translate" => BoneProp.Translate,
                    "scale" => BoneProp.Scale,
                    var p => throw new InvalidDataException($"모르는 속성 '{p}'"),
                };
                result.Motions.Add(new WaveMotion
                {
                    Name = name, Bones = (string)o["bones"]!, Prop = prop,
                    From = Pair(o["from"]), To = Pair(o["to"]),
                    Period = (float?)o["period"] ?? 1,
                    DelayPerIndex = (float?)o["delayPerIndex"] ?? 0,
                    GrowPerIndex = (float?)o["growPerIndex"] ?? 0,
                });
            }
            else if (type == "pulse")
            {
                result.Motions.Add(new PulseMotion
                {
                    Name = name, Role = (string)o["role"]!,
                    Intervals = o["intervals"]!.AsArray().Select(v => (double)v!).ToArray(),
                    Hold = (double?)o["hold"] ?? 0,
                    Lid = o["lid"] is JsonObject lid ? new PulseLid
                    {
                        Bones = (string)lid["bones"]!,
                        Close = (double?)lid["close"] ?? 0,
                        Closed = (double?)lid["closed"] ?? 0,
                        Open = (double?)lid["open"] ?? 0,
                        SwapBelow = (float?)lid["swapBelow"] ?? 0,
                    } : null,
                });
            }
            else
            {
                result.Warnings.Add($"공통 동작 '{name}': 모르는 종류 '{type}' 를 건너뛰어요.");
            }
        }
        return result;
    }

    private static (float, float) Pair(JsonNode? n) =>
        n is JsonArray a ? ((float)a[0]!, (float)a[1]!) : ((float)n!, 0);
}
