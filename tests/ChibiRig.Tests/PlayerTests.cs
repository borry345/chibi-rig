using SkiaSharp;

namespace ChibiRig.Tests;

public class PlayerTests
{
    private const string Rules = """
    {
      "format": "chibi-rig-common", "version": 1,
      "motions": [
        {"name": "breath", "type": "wave", "bones": "body", "prop": "scale", "from": [1.0, 0.9], "to": [1.0, 1.1], "period": 2.0},
        {"name": "hair_sway", "type": "wave", "bones": "hair_*", "prop": "rotate",
         "from": -2.0, "to": 2.0, "period": 2.4, "delayPerIndex": 0.25, "growPerIndex": 0.5},
        {"name": "blink", "type": "pulse", "role": "eyes_closed", "intervals": [3.2, 4.5], "hold": 0.12},
        {"name": "future", "type": "physics", "bones": "hair_*"}
      ]
    }
    """;

    /// <summary>body, 머리카락 체인 2개, 눈(뜬 눈 ↔ 감은 눈), 손(편 손 ↔ 주먹)이 있는 작은 캐릭터.</summary>
    private static ChibiCharacter Character()
    {
        var c = new ChibiCharacter { CanvasWidth = 64, CanvasHeight = 64 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 32, PivotY = 60 });
        c.Bones.Add(new Bone { Name = "body", Parent = "root", PivotX = 32, PivotY = 40 });
        c.Bones.Add(new Bone { Name = "hair_x_c_1", Parent = "body", PivotX = 32, PivotY = 10 });
        c.Bones.Add(new Bone { Name = "hair_x_c_2", Parent = "hair_x_c_1", PivotX = 32, PivotY = 20 });
        foreach (var (name, color) in new[] { ("eye", SKColors.Black), ("eye_closed", SKColors.Gray), ("hand", SKColors.Yellow), ("hand/fist", SKColors.Orange) })
            c.Attachments[name] = TestArt.Region(name, "body", 10, 10, 4, 4, color);
        c.Slots.Add(new Slot { Name = "eye", Attachment = "eye" });
        c.Slots.Add(new Slot { Name = "hand", Attachment = "hand" });
        c.Swaps["face"] = new()
        {
            ["default"] = new() { ["eye"] = "eye" },
            ["calm"] = new() { ["eye"] = "eye_closed" },
        };
        c.Swaps["hand"] = new()
        {
            ["default"] = new() { ["hand"] = "hand" },
            ["fist"] = new() { ["hand"] = "hand/fist" },
        };
        c.Roles["eyes_closed"] = new SwapRole { Swap = "face", Value = "calm", Slots = ["eye"] };
        c.Animations["nod"] = ChibiAnimation.Parse("""
        {"format": "chibi-rig-animation", "version": 1, "name": "nod", "duration": 2.0, "loop": true,
         "tracks": [
           {"type": "bone", "bone": "hair_x_c_1", "prop": "rotate", "keys": [{"t": 0, "v": 0}, {"t": 2, "v": 20}]},
           {"type": "bone", "bone": "body", "prop": "scale", "keys": [{"t": 0, "v": [2, 2]}]},
           {"type": "bone", "bone": "no_such_bone", "prop": "rotate", "keys": [{"t": 0, "v": 5}]},
           {"type": "swap", "swap": "hand", "keys": [{"t": 1, "v": "fist"}]}
         ]}
        """);
        c.Validate();
        return c;
    }

    private static ChibiPlayer Player(ChibiCharacter? c = null) => new(c ?? Character(), CommonMotions.Parse(Rules));

    private static void Near(float expected, float actual) => Assert.Equal(expected, actual, 4);

    [Fact]
    public void 모르는_공통_동작은_건너뛰고_경고해요()
    {
        var rules = CommonMotions.Parse(Rules);
        Assert.Equal(3, rules.Motions.Count);
        Assert.Contains("physics", rules.Warnings.Single());
    }

    [Fact]
    public void 기본_규칙_파일이_라이브러리에_들어_있어요()
    {
        var rules = CommonMotions.LoadDefault();
        Assert.Equal(["breath", "hair_sway", "blink"], rules.Motions.Select(m => m.Name));
        Assert.Empty(rules.Warnings);
    }

    [Fact]
    public void 숨쉬기는_사인으로_오가고_동작_크기에_곱해요()
    {
        var p = Player();
        int body = p.Character.BoneIndex("body");
        p.Seek(0);
        Near(1.0f, p.ComputePose().Bones[body].Sy);             // 가운데
        p.Seek(0.5);                                            // 주기 2초의 1/4 → 가장 큼
        Near(1.1f, p.ComputePose().Bones[body].Sy);
        Near(1.0f, p.ComputePose().Bones[body].Sx);
        p.Seek(1.5);
        Near(0.9f, p.ComputePose().Bones[body].Sy);

        p.Play("nod");                                          // 동작이 크기 2 → 2 × 1.1
        p.Seek(0.5);
        Near(2.2f, p.ComputePose().Bones[body].Sy);
    }

    [Fact]
    public void 머리카락_흔들림은_번호마다_늦고_커져요()
    {
        var p = Player();
        var c = p.Character;
        p.Seek(0.6);                                            // 1번: sin(2π·0.6/2.4) = 1 → +2°
        Near(2f, p.ComputePose().Bones[c.BoneIndex("hair_x_c_1")].Rotate);
        p.Seek(0.85);                                           // 2번은 0.25초 늦고 1.5배 → +3°
        Near(3f, p.ComputePose().Bones[c.BoneIndex("hair_x_c_2")].Rotate);
        Near(0f, p.ComputePose().Bones[c.BoneIndex("root")].Rotate);
    }

    [Fact]
    public void 공통_동작은_동작이_되감겨도_튀지_않고_동작_값에_더해요()
    {
        var p = Player();
        int hair = p.Character.BoneIndex("hair_x_c_1");
        p.Play("nod");                                          // 2초짜리 반복
        p.Seek(2.6);                                            // 동작 시각 0.6 → 6°, 공통 시각 2.6 → 2·sin(2π·2.6/2.4)
        float sway = 2f * (float)Math.Sin(2 * Math.PI * 2.6 / 2.4);
        Near(6f + sway, p.ComputePose().Bones[hair].Rotate);
        Near(0.6f, p.AnimationTime);
    }

    [Fact]
    public void 눈_깜빡임은_정해진_시각에만_나와요()
    {
        var p = Player();
        int eye = p.Character.SlotIndex("eye");
        string? EyeAt(double t)
        {
            p.Seek(t);
            return p.ComputePose().SlotAttachments[eye];
        }
        Assert.Equal("eye", EyeAt(3.19));
        Assert.Equal("eye_closed", EyeAt(3.2));                 // 첫 깜빡임 3.2 ~ 3.32
        Assert.Equal("eye_closed", EyeAt(3.31));
        Assert.Equal("eye", EyeAt(3.33));
        Assert.Equal("eye_closed", EyeAt(3.32 + 4.5 + 0.05));   // 다음은 4.5초 뒤
        Assert.Equal("eye_closed", EyeAt(7.94 + 3.2 + 0.05));   // 끝나면 처음부터
    }

    [Fact]
    public void 없는_뼈와_역할은_건너뛰어요()
    {
        var c = Character();
        c.Roles.Clear();
        var p = Player(c);
        p.Play("nod");                                          // no_such_bone 트랙이 있어도 괜찮아요
        p.Seek(3.25);
        Assert.Equal("eye", p.ComputePose().SlotAttachments[c.SlotIndex("eye")]);
    }

    [Fact]
    public void 캐릭터와_동작이_공통_동작을_끌_수_있어요()
    {
        var c = Character();
        c.Common["breath"] = new CommonSetting { Enabled = false };
        c.Common["hair_sway"] = new CommonSetting { Scale = 0.5f };
        var p = Player(c);
        p.Seek(0.5);
        Near(1f, p.ComputePose().Bones[c.BoneIndex("body")].Sy);
        p.Seek(0.6);
        Near(1f, p.ComputePose().Bones[c.BoneIndex("hair_x_c_1")].Rotate);   // 세기 절반

        c.Animations["nod"].CommonOff.Add("blink");
        p.Play("nod");
        p.Seek(3.25);
        Assert.Equal("eye", p.ComputePose().SlotAttachments[c.SlotIndex("eye")]);

        p.Stop();
        p.CommonEnabled = false;
        p.Seek(3.25);
        var pose = p.ComputePose();
        Assert.Equal("eye", pose.SlotAttachments[c.SlotIndex("eye")]);
        Near(0f, pose.Bones[c.BoneIndex("hair_x_c_1")].Rotate);
    }

    [Fact]
    public void 칸의_그림은_처음_그림_동작_앱_순서로_정해져요()
    {
        var p = Player();
        var c = p.Character;
        int hand = c.SlotIndex("hand");
        p.CommonEnabled = false;

        Assert.Equal("hand", p.ComputePose().SlotAttachments[hand]);        // ① 처음 그림
        p.Play("nod");
        p.Seek(1.5);
        Assert.Equal("hand/fist", p.ComputePose().SlotAttachments[hand]);   // ② 동작
        p.SetSwap("hand", "default");
        Assert.Equal("hand", p.ComputePose().SlotAttachments[hand]);        // ③ 앱이 이겨요
        p.SetSwap("hand", null);
        Assert.Equal("hand/fist", p.ComputePose().SlotAttachments[hand]);   // 풀면 동작으로
        p.Stop();
        Assert.Equal("hand", p.ComputePose().SlotAttachments[hand]);

        Assert.Throws<KeyNotFoundException>(() => p.SetSwap("hand", "no_such"));
        Assert.Throws<KeyNotFoundException>(() => p.Play("no_such"));
    }

    [Fact]
    public void 깜빡임은_앱이_고른_표정_위에_덮어써요()
    {
        var p = Player();
        int eye = p.Character.SlotIndex("eye");
        p.SetSwap("face", "default");
        p.Seek(3.25);
        Assert.Equal("eye_closed", p.ComputePose().SlotAttachments[eye]);   // ④ pulse
    }

    [Fact]
    public void Play_는_동작_시각만_0으로_하고_Update_는_둘_다_진행해요()
    {
        var p = Player();
        p.Update(5.0);
        p.Play("nod");
        Near(0f, p.AnimationTime);
        Assert.Equal(5.0, p.Time);
        p.Update(0.75);
        Near(0.75f, p.AnimationTime);
        Assert.Equal(5.75, p.Time);
    }

    [Fact]
    public void 같은_시각이면_같은_픽셀이에요()
    {
        var p = Player();
        p.Play("nod");
        p.Seek(1.234);
        using var a = ChibiRenderer.RenderToBitmap(p.Character, p.ComputePose(), 64, 64);
        p.Seek(9.9);
        p.Seek(1.234);
        using var b = ChibiRenderer.RenderToBitmap(p.Character, p.ComputePose(), 64, 64);
        Assert.True(a.GetPixelSpan().SequenceEqual(b.GetPixelSpan()));
    }

    [Fact]
    public void 캐릭터_폴더의_동작_파일을_읽어요()
    {
        string dir = TestArt.TempFolder();
        try
        {
            var c = new ChibiCharacter { Name = "t", CanvasWidth = 8, CanvasHeight = 8 };
            c.Bones.Add(new Bone { Name = "root", Parent = null });
            CharacterIO.Save(c, dir);
            var anim = Character().Animations["nod"];
            CharacterIO.SaveAnimation(anim, dir);
            Assert.True(File.Exists(Path.Combine(dir, "animations", "nod.json")));

            var loaded = CharacterIO.Load(dir);
            Assert.Equal(anim.ToJson(), loaded.Animations["nod"].ToJson());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
