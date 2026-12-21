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

    private const string LidRules = """
    {
      "format": "chibi-rig-common", "version": 1,
      "motions": [
        {"name": "blink", "type": "pulse", "role": "eyes_closed", "intervals": [3.2, 4.5], "hold": 0.12,
         "lid": {"bones": "eyelid_*", "close": 0.07, "closed": 0.06, "open": 0.11, "swapBelow": 0.25}}
      ]
    }
    """;

    /// <summary>눈꺼풀 뼈 둘을 더한 캐릭터. 동작 half 는 눈꺼풀을 0.6 으로 내려요.</summary>
    private static ChibiCharacter LidCharacter()
    {
        var c = Character();
        c.Bones.Add(new Bone { Name = "eyelid_l", Parent = "body", PivotX = 12, PivotY = 12 });
        c.Bones.Add(new Bone { Name = "eyelid_r", Parent = "body", PivotX = 20, PivotY = 12 });
        c.Animations["half"] = ChibiAnimation.Parse("""
        {"format": "chibi-rig-animation", "version": 1, "name": "half", "duration": 1.0, "loop": true,
         "tracks": [
           {"type": "bone", "bone": "eyelid_l", "prop": "scale", "keys": [{"t": 0, "v": [1, 0.6]}]},
           {"type": "bone", "bone": "eyelid_r", "prop": "scale", "keys": [{"t": 0, "v": [1, 0.6]}]}
         ]}
        """);
        c.Validate();
        return c;
    }

    [Fact]
    public void 눈꺼풀_뼈가_있으면_눈꺼풀이_내려왔다_올라와요()
    {
        var p = new ChibiPlayer(LidCharacter(), CommonMotions.Parse(LidRules));
        int eye = p.Character.SlotIndex("eye"), l = p.Character.BoneIndex("eyelid_l"), r = p.Character.BoneIndex("eyelid_r");
        (float Lid, string? Eye) At(double t)
        {
            p.Seek(t);
            var pose = p.ComputePose();
            Assert.Equal(pose.Bones[l].Sy, pose.Bones[r].Sy);
            Near(1, pose.Bones[l].Sx);
            return (pose.Bones[l].Sy, pose.SlotAttachments[eye]);
        }
        Assert.Equal((1f, "eye"), At(3.19));                 // 시작 전
        var a = At(3.2 + 0.035);                             // 감기는 가운데: 0.5
        Near(0.5f, a.Lid); Assert.Equal("eye", a.Eye);
        var b = At(3.2 + 0.06);                              // 거의 감김: 감은 눈 그림
        Assert.InRange(b.Lid, 0.001f, 0.25f); Assert.Equal("eye_closed", b.Eye);
        Assert.Equal((0f, "eye_closed"), At(3.2 + 0.10));    // 감은 채
        var d = At(3.2 + 0.13 + 0.055);                      // 뜨는 가운데: 0.5
        Near(0.5f, d.Lid); Assert.Equal("eye", d.Eye);
        Assert.Equal((1f, "eye"), At(3.2 + 0.25));           // 끝난 뒤
        Near(0.5f, At(3.2 + 0.12 + 4.5 + 0.035).Lid);        // 다음 깜빡임도 예전과 같은 때에 시작해요
        Near(0.5f, At(3.2 + 0.12 + 4.5 + 0.12 + 3.2 + 0.035).Lid);   // 한 바퀴 돈 뒤에도
    }

    [Fact]
    public void 눈꺼풀만_방식은_그림을_안_바꿔요()
    {
        var p = new ChibiPlayer(LidCharacter(), CommonMotions.Parse(LidRules)) { BlinkStyle = BlinkStyle.LidOnly };
        int eye = p.Character.SlotIndex("eye"), l = p.Character.BoneIndex("eyelid_l");
        p.Seek(3.2 + 0.10);
        var pose = p.ComputePose();
        Assert.Equal(0f, pose.Bones[l].Sy);
        Assert.Equal("eye", pose.SlotAttachments[eye]);
    }

    [Fact]
    public void 깜빡임은_동작의_눈꺼풀_값에_곱해져요()
    {
        var p = new ChibiPlayer(LidCharacter(), CommonMotions.Parse(LidRules));
        int l = p.Character.BoneIndex("eyelid_l");
        p.Play("half");
        p.Seek(1.0);
        Near(0.6f, p.ComputePose().Bones[l].Sy);
        p.Seek(3.2 + 0.035);
        Near(0.3f, p.ComputePose().Bones[l].Sy);
        p.Character.Animations["half"].CommonOff.Add("blink");
        Near(0.6f, p.ComputePose().Bones[l].Sy);             // 끄면 안 움직여요
    }

    [Fact]
    public void 눈꺼풀_뼈가_없으면_예전처럼_그림만_바꿔_끼워요()
    {
        var old = Player();
        var now = new ChibiPlayer(Character(), CommonMotions.Parse(LidRules)) { BlinkStyle = BlinkStyle.LidOnly };
        int eye = old.Character.SlotIndex("eye");
        for (double t = 3.0; t < 12; t += 0.01)
        {
            old.Seek(t); now.Seek(t);
            Assert.Equal(old.ComputePose().SlotAttachments[eye], now.ComputePose().SlotAttachments[eye]);
        }
    }

    [Fact]
    public void 들어_있는_규칙의_깜빡임에는_눈꺼풀_설정이_있어요()
    {
        var blink = CommonMotions.LoadDefault().Motions.OfType<PulseMotion>().Single(m => m.Name == "blink");
        Assert.NotNull(blink.Lid);
        Assert.True(blink.Lid!.Matches("eyelid_l"));
        Assert.False(blink.Lid.Matches("iris_l"));
        Assert.True(blink.Lid.Close + blink.Lid.Closed + blink.Lid.Open < blink.Intervals.Min());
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

    [Fact]
    public void 그리는_순서_트랙은_칸을_동작_중에만_옮겨요()
    {
        var c = TestArt.TinyCharacter();   // 칸: arm(앞), body(뒤). arm 을 body 위로 겹치게 옮겨요
        c.Attachments["arm"].Rect = new RectF(30, 24, 16, 6);
        var anim = ChibiAnimation.Parse("""
        {"format": "chibi-rig-animation", "version": 1, "name": "o", "duration": 2, "loop": false,
         "tracks": [{"type": "order", "slot": "body", "keys": [{"t": 0.5, "v": "front"}, {"t": 1.5, "v": "default"}]},
                    {"type": "order", "slot": "arm", "keys": [{"t": 0, "v": "nonsense"}]}]}
        """);
        Assert.Equal(anim.ToJson(), ChibiAnimation.Parse(anim.ToJson()).ToJson());
        var p = new ChibiPlayer(c);
        p.Play(anim);

        SKColor At(double t)
        {
            p.Seek(t);
            using var bmp = ChibiRenderer.RenderToBitmap(c, p.ComputePose(), 64, 64);
            return bmp.GetPixel(34, 27);
        }
        Assert.Equal(SKColors.Blue, At(0.2));   // 첫 키 앞은 원래 자리
        Assert.Equal(SKColors.Red, At(1.0));    // body 가 앞
        Assert.Equal(SKColors.Blue, At(1.8));   // 원래대로
    }

    [Fact]
    public void 순서_값_앞으로_뒤로_바로_앞을_계산해요()
    {
        var c = new ChibiCharacter { CanvasWidth = 8, CanvasHeight = 8 };
        c.Bones.Add(new Bone { Name = "root", Parent = null });
        foreach (string n in new[] { "a", "b", "c", "d", "e" }) c.Slots.Add(new Slot { Name = n, Attachment = null });
        var pose = ChibiPose.Setup(c);
        int[] Order(params (int Slot, string Value)[] moves)
        {
            pose.ApplyOrder(c, moves.ToDictionary(m => m.Slot, m => m.Value));
            return [.. pose.DrawOrder];
        }
        Assert.Equal([0, 1, 2, 3, 4], Order());
        Assert.Equal([2, 4, 0, 1, 3], Order((4, "front"), (2, "front")));       // 같이 올린 것끼리는 원래 앞뒤
        Assert.Equal([1, 2, 3, 4, 0], Order((0, "back")));
        Assert.Equal([0, 3, 4, 1, 2], Order((3, "above:b"), (4, "above:b")));
        Assert.Equal([4, 1, 0, 2, 3], Order((0, "above:c"), (4, "front")));
        Assert.Equal([0, 1, 2, 3, 4], Order((0, "above:zzz"), (1, "above:b")));  // 없는 칸·자기 자신
        Assert.Equal([0, 2, 1, 3, 4], Order((1, "above:d"), (2, "above:b")));    // 사슬: c 는 옮겨진 b 의 바로 앞
        Assert.Equal([2, 3, 0, 1, 4], Order((0, "above:b"), (3, "above:a"), (2, "above:d")));   // 사슬 셋: c, d, a, b
        Assert.Equal([1, 4, 0, 2, 3], Order((4, "above:a"), (1, "above:e")));    // e 가 a 앞으로, b 가 그 e 앞으로
        Assert.Equal([0, 1, 2, 3, 4], Order((0, "above:b"), (1, "above:a")));    // 서로 물고 돌면 안 옮김
        Assert.Equal([0, 4, 1, 2, 3], Order((1, "above:c"), (2, "above:b"), (4, "above:b")));   // b ↔ c 는 그대로, e 만 b 앞으로
    }

    /// <summary>눈 둘·입·홍조(평소 빈 칸)가 있는 얼굴. 표정: default, smile(눈·입·홍조), oh(입만), calm(눈만).</summary>
    private static ChibiCharacter Face()
    {
        var c = new ChibiCharacter { CanvasWidth = 64, CanvasHeight = 64 };
        c.Bones.Add(new Bone { Name = "root", Parent = null });
        string[] slots = ["eyelash_l", "eyelash_r", "mouth", "blush"];
        foreach (string s in slots) c.Slots.Add(new Slot { Name = s, Attachment = s == "blush" ? null : s });
        foreach (string a in new[] { "eyelash_l", "eyelash_r", "mouth", "s/eyelash_l", "s/eyelash_r", "s/mouth", "s/blush", "o/mouth", "c/eyelash_l", "c/eyelash_r" })
            c.Attachments[a] = TestArt.Region(a, "root", 1, 1, 2, 2, SKColors.Black);
        c.Swaps["face"] = new()
        {
            ["default"] = new() { ["eyelash_l"] = "eyelash_l", ["eyelash_r"] = "eyelash_r", ["mouth"] = "mouth", ["blush"] = null },
            ["smile"] = new() { ["eyelash_l"] = "s/eyelash_l", ["eyelash_r"] = "s/eyelash_r", ["mouth"] = "s/mouth", ["blush"] = "s/blush" },
            ["oh"] = new() { ["eyelash_l"] = "eyelash_l", ["eyelash_r"] = "eyelash_r", ["mouth"] = "o/mouth", ["blush"] = null },
            ["calm"] = new() { ["eyelash_l"] = "c/eyelash_l", ["eyelash_r"] = "c/eyelash_r", ["mouth"] = "mouth", ["blush"] = null },
        };
        c.Swaps["hand"] = new() { ["default"] = new() { ["mouth"] = "mouth" } };   // 칸 하나짜리는 파츠를 안 만들어요
        c.Validate();
        return c;
    }

    [Fact]
    public void 표정_묶음에서_파츠별_묶음을_만들어요()
    {
        var c = Face();
        Assert.Equal(3, ChibiRig.Authoring.SwapParts.Generate(c));
        Assert.Equal(["default", "normal", "smile", "calm"], c.Swaps["face.eyes"].Keys);   // oh 의 눈은 normal 과 같아서 빠져요
        Assert.Equal(["default", "normal", "smile", "oh"], c.Swaps["face.mouth"].Keys);
        Assert.Equal(["default", "none", "smile"], c.Swaps["face.blush"].Keys);
        Assert.Empty(c.Swaps["face.eyes"]["default"]);
        Assert.Equal(2, c.Swaps["face.eyes"]["calm"].Count);
        Assert.Equal(3, ChibiRig.Authoring.SwapParts.Generate(c));                           // 다시 만들어도 같아요
        Assert.Equal(5, c.Swaps.Count);
        Assert.Equal(CharacterIO.ToJson(c), CharacterIO.ToJson(CharacterIO.Parse(CharacterIO.ToJson(c))));
    }

    [Fact]
    public void 파츠_묶음은_트랙_순서와_상관없이_표정_위에_덮어써요()
    {
        var c = Face();
        ChibiRig.Authoring.SwapParts.Generate(c);
        var anim = ChibiAnimation.Parse("""
        {"format": "chibi-rig-animation", "version": 1, "name": "f", "duration": 2, "loop": false,
         "tracks": [{"type": "swap", "swap": "face.mouth", "keys": [{"t": 0, "v": "oh"}, {"t": 1, "v": "default"}]},
                    {"type": "swap", "swap": "face", "keys": [{"t": 0, "v": "smile"}]}]}
        """);
        var p = new ChibiPlayer(c);
        p.Play(anim);
        string? Slot(string name) => p.ComputePose().SlotAttachments[c.SlotIndex(name)];
        p.Seek(0.5);
        Assert.Equal("o/mouth", Slot("mouth"));          // 파츠가 이겨요(트랙은 앞에 있지만)
        Assert.Equal("s/eyelash_l", Slot("eyelash_l"));  // 나머지는 표정대로
        Assert.Equal("s/blush", Slot("blush"));
        p.Seek(1.5);
        Assert.Equal("s/mouth", Slot("mouth"));          // default = 표정을 따라감

        p.SetSwap("face.blush", "none");                 // 앱에서도 파츠만
        Assert.Null(Slot("blush"));
        p.SetSwap("face", "calm");                       // 앱의 표정은 동작의 파츠를 덮고, 앱의 파츠는 그 위에
        p.Seek(0.5);
        Assert.Equal("mouth", Slot("mouth"));
        Assert.Equal("c/eyelash_l", Slot("eyelash_l"));
        Assert.Null(Slot("blush"));
    }
}
