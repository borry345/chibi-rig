using System.Text.Json;

namespace ChibiRig.Authoring;

/// <summary>
/// 편집기가 기억해 두는 위치: 최근에 연 캐릭터 폴더와 마지막으로 불러온 원본 폴더. (DESIGN.md 19장)
/// 화면 코드와 떨어져 있어서 시험할 수 있어요.
/// </summary>
public sealed class EditorSettings
{
    public const int MaxRecent = 8;

    /// <summary>최근에 연 캐릭터 폴더. 맨 앞이 가장 최근.</summary>
    public List<string> Recent { get; set; } = [];
    /// <summary>마지막으로 불러온 원본(final_v2) 폴더.</summary>
    public string? LastImportSource { get; set; }

    /// <summary>연 캐릭터 폴더를 맨 앞에 적어요(같은 폴더는 한 번만, MaxRecent 개까지).</summary>
    public void AddRecent(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        Recent.RemoveAll(r => string.Equals(r, folder, StringComparison.OrdinalIgnoreCase));
        Recent.Insert(0, folder);
        if (Recent.Count > MaxRecent) Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);
    }

    /// <summary>지금도 있는 최근 캐릭터 폴더만.</summary>
    public List<string> ExistingRecent() => Recent.Where(Directory.Exists).ToList();

    /// <summary>캐릭터 폴더를 고르는 창이 열릴 자리: 마지막 캐릭터 폴더의 윗폴더. 없으면 null.</summary>
    public string? CharacterStart() => ParentOf(Recent.FirstOrDefault());

    /// <summary>원본 폴더를 고르는 창이 열릴 자리: 마지막 원본의 윗폴더. 없으면 null.</summary>
    public string? ImportStart() => ParentOf(LastImportSource);

    private static string? ParentOf(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return null;
        string? parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder));
        return parent != null && Directory.Exists(parent) ? parent : null;
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>못 읽는 글이면 빈 설정.</summary>
    public static EditorSettings FromJson(string json)
    {
        try
        {
            var s = JsonSerializer.Deserialize<EditorSettings>(json, Options) ?? new EditorSettings();
            s.Recent = (s.Recent ?? []).Where(r => !string.IsNullOrWhiteSpace(r)).Take(MaxRecent).ToList();
            return s;
        }
        catch (JsonException)
        {
            return new EditorSettings();
        }
    }

    /// <summary>파일에서 읽어요. 없거나 못 읽으면 빈 설정.</summary>
    public static EditorSettings Load(string file)
    {
        try
        {
            return File.Exists(file) ? FromJson(File.ReadAllText(file)) : new EditorSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new EditorSettings();
        }
    }

    /// <summary>파일에 적어요. 못 적으면 false (편집을 막지 않아요).</summary>
    public bool Save(string file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, ToJson());
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
