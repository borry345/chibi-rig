using ChibiRig.Authoring;

namespace ChibiRig.Tests;

/// <summary>릴리즈 구조: 편집기에 든 공용 동작과 기억해 두는 위치. (DESIGN.md 19장)</summary>
public class ReleaseTests
{
    private static EditorDocument Doc(string folder = "unused")
    {
        var c = new ChibiCharacter { Name = "t", CanvasWidth = 100, CanvasHeight = 100 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 50, PivotY = 90 });
        c.Bones.Add(new Bone { Name = "head", Parent = "root", PivotX = 50, PivotY = 30 });
        c.Validate();
        return new EditorDocument(folder, c);
    }

    private static string TempFolder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "chibi-rig-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void 공용_동작_67종이_들어_있고_examples_폴더의_파일과_같아요()
    {
        Assert.Equal(67, StockMotions.Names.Count);
        Assert.Contains("wave", StockMotions.Names);
        Assert.Contains("clap_stand", StockMotions.Names);
        Assert.Contains("sit_to_stand", StockMotions.Names);
        foreach (string name in StockMotions.Names)
        {
            var a = StockMotions.Load(name);
            Assert.Equal(name, a.Name);
            Assert.True(a.Duration > 0, name);
        }
    }

    [Fact]
    public void 공용_동작을_넣으면_없는_이름만_들어가고_한_번에_되돌릴_수_있어요()
    {
        var doc = Doc();
        doc.NewAnimation("wave", duration: 9);
        doc.NewAnimation("mine");

        int added = doc.AddStockMotions();

        Assert.Equal(66, added);
        Assert.Equal(68, doc.Character.Animations.Count);
        Assert.Equal(9, doc.Character.Animations["wave"].Duration);   // 손으로 만든 것은 그대로
        Assert.True(doc.Character.Animations.ContainsKey("mine"));
        Assert.True(doc.Dirty);

        Assert.Equal(0, doc.AddStockMotions());                        // 다 있으면 아무것도 안 해요

        doc.Undo();
        Assert.Equal(2, doc.Character.Animations.Count);
    }

    [Fact]
    public void 덮어쓰기로_넣으면_같은_이름도_바뀌어요()
    {
        var doc = Doc();
        doc.NewAnimation("wave", duration: 9);

        Assert.Equal(67, doc.AddStockMotions(overwrite: true));

        Assert.Equal(67, doc.Character.Animations.Count);
        Assert.Equal(StockMotions.Load("wave").Duration, doc.Character.Animations["wave"].Duration);
    }

    [Fact]
    public void 넣은_공용_동작은_저장하면_파일이_되고_다시_열_수_있어요()
    {
        string dir = TempFolder();
        try
        {
            var doc = Doc(dir);
            doc.AddStockMotions();
            doc.Save();

            Assert.Equal(67, Directory.GetFiles(Path.Combine(dir, "animations"), "*.json").Length);
            var again = EditorDocument.Open(dir);
            Assert.Equal(67, again.Character.Animations.Count);
            Assert.Equal(StockMotions.Load("clap_stand").ToJson(), again.Character.Animations["clap_stand"].ToJson());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 최근_목록은_가장_최근이_맨_앞이고_겹치지_않고_8개까지예요()
    {
        string root = TempFolder();
        try
        {
            var s = new EditorSettings();
            for (int i = 0; i < 10; i++) s.AddRecent(Path.Combine(root, "c" + i));
            Assert.Equal(EditorSettings.MaxRecent, s.Recent.Count);
            Assert.Equal(Path.Combine(root, "c9"), s.Recent[0]);

            s.AddRecent(Path.Combine(root, "C5") + Path.DirectorySeparatorChar);   // 대소문자·끝 구분자만 다른 같은 폴더
            Assert.Equal(EditorSettings.MaxRecent, s.Recent.Count);
            Assert.Equal(Path.Combine(root, "C5"), s.Recent[0]);
            Assert.Single(s.Recent, r => r.EndsWith("5"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void 고르기_창은_마지막_폴더의_윗폴더에서_열리고_없어진_폴더는_빠져요()
    {
        string root = TempFolder();
        try
        {
            string kept = Path.Combine(root, "chars", "miku"), gone = Path.Combine(root, "chars", "gone");
            Directory.CreateDirectory(kept);
            var s = new EditorSettings();
            Assert.Null(s.CharacterStart());
            Assert.Null(s.ImportStart());

            s.AddRecent(gone);
            s.AddRecent(kept);
            s.LastImportSource = Path.Combine(root, "nowhere", "final_v2");

            Assert.Equal(Path.Combine(root, "chars"), s.CharacterStart());
            Assert.Null(s.ImportStart());                               // 윗폴더가 없으면 기억 없음으로
            Assert.Equal([kept], s.ExistingRecent());
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void 설정은_파일에_적었다_읽으면_같고_못_읽는_글이면_빈_설정이에요()
    {
        string root = TempFolder();
        try
        {
            string file = Path.Combine(root, "sub", "editor-settings.json");
            var s = new EditorSettings { LastImportSource = Path.Combine(root, "src") };
            s.AddRecent(Path.Combine(root, "a"));
            s.AddRecent(Path.Combine(root, "b"));
            Assert.True(s.Save(file));

            var read = EditorSettings.Load(file);
            Assert.Equal(s.Recent, read.Recent);
            Assert.Equal(s.LastImportSource, read.LastImportSource);

            Assert.Empty(EditorSettings.Load(Path.Combine(root, "none.json")).Recent);
            Assert.Empty(EditorSettings.FromJson("{ 깨진 글").Recent);
            Assert.Empty(EditorSettings.FromJson("{\"recent\": null}").Recent);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
