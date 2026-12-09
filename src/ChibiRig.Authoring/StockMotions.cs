using System.Reflection;

namespace ChibiRig.Authoring;

/// <summary>
/// 편집기에 들어 있는 공용 동작(examples/animations 의 파일을 빌드할 때 그대로 넣은 것). (DESIGN.md 18·19장)
/// </summary>
public static class StockMotions
{
    private const string Prefix = "ChibiRig.stock.";
    private const string Suffix = ".json";

    /// <summary>들어 있는 동작 이름(가나다·알파벳 순).</summary>
    public static IReadOnlyList<string> Names { get; } = typeof(StockMotions).Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(Suffix, StringComparison.Ordinal))
        .Select(n => n[Prefix.Length..^Suffix.Length])
        .OrderBy(n => n, StringComparer.Ordinal)
        .ToList();

    public static ChibiAnimation Load(string name)
    {
        using var stream = typeof(StockMotions).Assembly.GetManifestResourceStream(Prefix + name + Suffix)
            ?? throw new InvalidOperationException($"공용 동작 '{name}' 이 없어요.");
        using var reader = new StreamReader(stream);
        var a = ChibiAnimation.Parse(reader.ReadToEnd());
        a.Name = name;
        return a;
    }
}
