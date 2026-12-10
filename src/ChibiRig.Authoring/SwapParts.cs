namespace ChibiRig.Authoring;

/// <summary>
/// 칸 여러 개를 한꺼번에 바꾸는 묶음(표정)에서 파츠별 묶음을 만들어요: face → face.eyes, face.brows, face.mouth, face.blush …
/// 파츠 묶음은 이름에 점이 있고, 재생기가 점 없는 묶음 뒤에 적용해서 표정 위에 덮어써요. (DESIGN.md 8장)
/// </summary>
public static class SwapParts
{
    /// <summary>값 이름: 묶음을 따라감 · 기본 표정의 그림 · 안 그림.</summary>
    public const string Follow = "default", Normal = "normal", None = "none";

    /// <summary>칸 이름 → 파츠 이름. 눈을 이루는 칸들은 하나로 묶고, 나머지는 좌우(_l/_r)만 합쳐요.</summary>
    public static string PartOf(string slot)
    {
        string name = slot.EndsWith("_l") || slot.EndsWith("_r") ? slot[..^2] : slot;
        return name switch
        {
            "eyelash" or "eyewhite" => "eyes",
            _ when name.StartsWith("irides", StringComparison.Ordinal) => "eyes", // 눈동자 칸 이름은 캐릭터마다 달라요(irides_2 …)
            "eyebrow" => "brows",
            _ => name,
        };
    }

    /// <summary>칸을 둘 이상 바꾸는 묶음마다 파츠 묶음을 (다시) 만들어요. 만든 묶음 수를 돌려줘요.</summary>
    public static int Generate(ChibiCharacter c)
    {
        foreach (string old in c.Swaps.Keys.Where(k => k.Contains('.')).ToList()) c.Swaps.Remove(old);
        int made = 0;
        foreach (var (group, values) in c.Swaps.ToList())
        {
            var slots = values.Values.SelectMany(m => m.Keys).Distinct().ToList();
            if (slots.Count < 2) continue;
            foreach (var part in slots.GroupBy(PartOf))
            {
                var result = new Dictionary<string, Dictionary<string, string?>> { [Follow] = [] };
                foreach (var (value, map) in values)
                {
                    var sub = new Dictionary<string, string?>();
                    foreach (string slot in part)
                        if (map.TryGetValue(slot, out string? att)) sub[slot] = att;
                    if (sub.Count == 0) continue;
                    if (result.Values.Any(o => o.Count == sub.Count && o.All(kv => sub.TryGetValue(kv.Key, out string? v) && v == kv.Value))) continue;
                    string name = sub.Values.All(v => v == null) ? None : value == "default" ? Normal : value;
                    result[name] = sub;
                }
                if (result.Count < 3) continue; // 따라감 말고 고를 것이 하나뿐이면 만들 필요가 없어요
                c.Swaps[$"{group}.{part.Key}"] = result;
                made++;
            }
        }
        return made;
    }
}
