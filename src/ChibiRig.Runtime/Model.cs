using System.Text.Json.Nodes;
using SkiaSharp;

namespace ChibiRig;

public sealed class Bone
{
    public required string Name { get; init; }
    public string? Parent { get; set; }
    public float PivotX { get; set; }
    public float PivotY { get; set; }
    /// <summary>체인 뼈의 끝점(캔버스 좌표). 없으면 null.</summary>
    public (float X, float Y)? Tip { get; set; }
}

public sealed class Slot
{
    public required string Name { get; init; }
    /// <summary>처음 끼워진 그림 이름. null = 안 그림.</summary>
    public string? Attachment { get; set; }
    /// <summary>마스크 칸 이름. 이 칸은 그 칸에 지금 끼워진 그림이 있는 곳에서만 그려요. null = 안 자름. (DESIGN.md 21장)</summary>
    public string? Clip { get; set; }
}

public readonly record struct RectF(float X, float Y, float W, float H);

public readonly record struct BoneWeight(string Bone, float Weight);

public sealed class Attachment
{
    public const string Region = "region";
    public const string Mesh = "mesh";

    public required string Name { get; init; }
    public required string Type { get; set; }
    /// <summary>캐릭터 폴더 기준 PNG 경로.</summary>
    public string Image { get; set; } = "";
    /// <summary>캔버스에서의 자리.</summary>
    public RectF Rect { get; set; }

    /// <summary>그림을 rect 안에서 좌우로 뒤집어 그려요(한 그림 파일을 왼손·오른손이 같이 쓸 때).</summary>
    public bool Flip { get; set; }

    /// <summary>region: 통째로 붙는 뼈.</summary>
    public string? Bone { get; set; }

    /// <summary>mesh: 기본 자세의 캔버스 좌표 (x, y 쌍).</summary>
    public float[] Vertices { get; set; } = [];
    public ushort[] Triangles { get; set; } = [];
    /// <summary>mesh: 점마다 (뼈, 가중치). 합 1.</summary>
    public BoneWeight[][] Weights { get; set; } = [];
    /// <summary>mesh 를 다시 만들 때 쓰는 설정. 재생기는 쓰지 않아요.</summary>
    public JsonNode? Gen { get; set; }

    /// <summary>불러온 그림. 시험에서는 직접 넣어요.</summary>
    public SKImage? Texture { get; set; }

    internal CompiledMesh? Compiled;

    /// <summary>점·가중치·종류를 바꾼 뒤에 불러요(그리기용으로 풀어 둔 것을 버려요).</summary>
    public void Invalidate() => Compiled = null;
}

public sealed class SwapRole
{
    public required string Swap { get; init; }
    public required string Value { get; init; }
    public List<string> Slots { get; init; } = [];
}

public sealed class CommonSetting
{
    public bool Enabled { get; set; } = true;
    public float Scale { get; set; } = 1f;
}

public sealed class ChibiCharacter
{
    public const string FormatName = "chibi-rig";
    /// <summary>읽을 수 있는 가장 새 판. 저장은 <see cref="SaveVersion"/> 으로 해요.</summary>
    public const int FormatVersion = 3;

    /// <summary>저장할 판: 뒤집어 그리는 그림(flip)을 쓰면 3, 클리핑(clip)을 쓰면 2(옛 재생기는 다르게 그리게 되므로 거절하게), 아니면 1.</summary>
    public int SaveVersion => Attachments.Values.Any(a => a.Flip) ? 3 : Slots.Any(s => s.Clip != null) ? 2 : 1;

    public string Name { get; set; } = "";
    public int CanvasWidth { get; set; }
    public int CanvasHeight { get; set; }
    /// <summary>부모가 먼저 오는 순서.</summary>
    public List<Bone> Bones { get; } = [];
    /// <summary>그리는 순서: 앞 → 뒤.</summary>
    public List<Slot> Slots { get; } = [];
    public Dictionary<string, Attachment> Attachments { get; } = [];
    /// <summary>묶음 → 값 → (칸 → 그림 이름 또는 null).</summary>
    public Dictionary<string, Dictionary<string, Dictionary<string, string?>>> Swaps { get; } = [];
    public Dictionary<string, SwapRole> Roles { get; } = [];
    public Dictionary<string, CommonSetting> Common { get; } = [];
    /// <summary>동작 이름 → 동작 (animations/ 폴더의 파일 하나씩).</summary>
    public Dictionary<string, ChibiAnimation> Animations { get; } = [];
    /// <summary>읽을 때 건너뛴 것(모르는 종류 등).</summary>
    public List<string> Warnings { get; } = [];

    public int BoneIndex(string name)
    {
        for (int i = 0; i < Bones.Count; i++)
            if (Bones[i].Name == name) return i;
        return -1;
    }

    public int SlotIndex(string name)
    {
        for (int i = 0; i < Slots.Count; i++)
            if (Slots[i].Name == name) return i;
        return -1;
    }

    /// <summary>뼈 순서(부모 먼저)·참조가 맞는지 확인해요. 틀리면 예외.</summary>
    public void Validate()
    {
        var seen = new HashSet<string>();
        foreach (var b in Bones)
        {
            if (b.Parent != null && !seen.Contains(b.Parent))
                throw new InvalidDataException($"뼈 '{b.Name}' 의 부모 '{b.Parent}' 가 앞에 없어요.");
            if (!seen.Add(b.Name))
                throw new InvalidDataException($"뼈 이름 '{b.Name}' 이 겹쳐요.");
        }
        foreach (var s in Slots)
            if (s.Attachment != null && !Attachments.ContainsKey(s.Attachment))
                throw new InvalidDataException($"칸 '{s.Name}' 의 그림 '{s.Attachment}' 이 없어요.");
        foreach (var a in Attachments.Values)
        {
            if (a.Type == Attachment.Region)
            {
                if (a.Bone == null || !seen.Contains(a.Bone))
                    throw new InvalidDataException($"그림 '{a.Name}' 의 뼈 '{a.Bone}' 가 없어요.");
            }
            else if (a.Type == Attachment.Mesh)
            {
                if (a.Weights.Length * 2 != a.Vertices.Length)
                    throw new InvalidDataException($"그림 '{a.Name}' 의 점과 가중치 개수가 달라요.");
                foreach (var ws in a.Weights)
                    foreach (var w in ws)
                        if (!seen.Contains(w.Bone))
                            throw new InvalidDataException($"그림 '{a.Name}' 의 뼈 '{w.Bone}' 가 없어요.");
            }
        }
    }
}
