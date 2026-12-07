using System.Text.Json;

namespace ChibiRig.Authoring;

/// <summary>
/// 편집기 옆 패널의 배치: 탭이 위 칸·아래 칸 어디에 어떤 순서로 있는지, 패널이 왼쪽인지 오른쪽인지, 크기. (DESIGN.md 12.11)
/// 화면 코드와 떨어져 있어서 시험할 수 있어요.
/// </summary>
public sealed class DockLayout
{
    public bool Left { get; set; }
    public double Width { get; set; } = 310;
    /// <summary>위 칸이 차지하는 높이 비율(두 칸이 다 있을 때).</summary>
    public double Split { get; set; } = 0.45;
    public List<string> Top { get; set; } = [];
    public List<string> Bottom { get; set; } = [];
    public string? ActiveTop { get; set; }
    public string? ActiveBottom { get; set; }

    /// <summary>처음 배치: 첫 탭이 위 칸, 나머지가 아래 칸.</summary>
    public static DockLayout Default(IReadOnlyList<string> ids)
    {
        var l = new DockLayout();
        l.Normalize(ids);
        return l;
    }

    /// <summary>모르는 탭·겹친 탭을 빼고, 빠진 탭을 넣고, 값을 쓸 수 있는 범위로 맞춰요.</summary>
    public void Normalize(IReadOnlyList<string> ids)
    {
        var seen = new HashSet<string>();
        Top = Top.Where(id => ids.Contains(id) && seen.Add(id)).ToList();
        Bottom = Bottom.Where(id => ids.Contains(id) && seen.Add(id)).ToList();
        bool fresh = seen.Count == 0;
        foreach (string id in ids)
        {
            if (!seen.Add(id)) continue;
            if (fresh && Top.Count == 0) Top.Add(id);
            else Bottom.Add(id);
        }
        if (ActiveTop == null || !Top.Contains(ActiveTop)) ActiveTop = Top.FirstOrDefault();
        if (ActiveBottom == null || !Bottom.Contains(ActiveBottom)) ActiveBottom = Bottom.FirstOrDefault();
        if (!(Width >= 230)) Width = 230;
        if (Width > 1200) Width = 1200;
        if (!(Split >= 0.15)) Split = 0.15;
        if (Split > 0.85) Split = 0.85;
    }

    public bool IsTop(string id) => Top.Contains(id);

    /// <summary>탭을 위 칸이나 아래 칸의 index 자리(그 칸의 지금 순서 기준, 끝이면 Count)로 옮기고 그 탭을 보이게 해요.</summary>
    public void Move(string id, bool toTop, int index)
    {
        var from = Top.Contains(id) ? Top : Bottom.Contains(id) ? Bottom : null;
        if (from == null) return;
        var to = toTop ? Top : Bottom;
        int at = from.IndexOf(id);
        index = Math.Clamp(index, 0, to.Count);
        if (from == to && at < index) index--;
        from.RemoveAt(at);
        to.Insert(Math.Clamp(index, 0, to.Count), id);
        if (toTop) ActiveTop = id;
        else ActiveBottom = id;
        if (ActiveTop == null || !Top.Contains(ActiveTop)) ActiveTop = Top.FirstOrDefault();
        if (ActiveBottom == null || !Bottom.Contains(ActiveBottom)) ActiveBottom = Bottom.FirstOrDefault();
    }

    /// <summary>그 탭을 앞에 보이게 해요.</summary>
    public void Activate(string id)
    {
        if (Top.Contains(id)) ActiveTop = id;
        else if (Bottom.Contains(id)) ActiveBottom = id;
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>읽지 못하면 null.</summary>
    public static DockLayout? FromJson(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<DockLayout>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
