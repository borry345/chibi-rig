using ChibiRig.Authoring;
using SkiaSharp;

namespace ChibiRig.Tests;

/// <summary>편집기의 마우스·키 조작을 화면 없이 확인해요. (DESIGN.md 12장)</summary>
public class EditorSessionTests
{
    /// <summary>root → head → 체인 2개. 초록 띠(메시)와 손(조각, 바꿔 끼우기), 평소에 빈 칸 mark 가 있어요. 동작 "a"(2초).</summary>
    private static EditorSession Session()
    {
        var c = new ChibiCharacter { Name = "t", CanvasWidth = 400, CanvasHeight = 400 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 50, PivotY = 380 });
        c.Bones.Add(new Bone { Name = "head", Parent = "root", PivotX = 50, PivotY = 50 });
        c.Bones.Add(new Bone { Name = "hair_t_c_1", Parent = "head", PivotX = 50, PivotY = 100, Tip = (50, 200) });
        c.Bones.Add(new Bone { Name = "hair_t_c_2", Parent = "hair_t_c_1", PivotX = 50, PivotY = 200, Tip = (50, 300) });
        c.Attachments["strip"] = TestArt.Region("strip", "head", 40, 60, 20, 240, SKColors.Lime);
        c.Attachments["hand"] = TestArt.Region("hand", "root", 100, 100, 8, 8, SKColors.Yellow);
        c.Attachments["hand/fist"] = TestArt.Region("hand/fist", "root", 100, 100, 6, 6, SKColors.Orange);
        c.Attachments["mark"] = TestArt.Region("mark", "head", 200, 20, 6, 6, SKColors.Red);
        c.Slots.Add(new Slot { Name = "hand", Attachment = "hand" });
        c.Slots.Add(new Slot { Name = "mark", Attachment = null });
        c.Slots.Add(new Slot { Name = "strip", Attachment = "strip" });
        c.Swaps["hand"] = new()
        {
            ["default"] = new() { ["hand"] = "hand", ["mark"] = null },
            ["fist"] = new() { ["hand"] = "hand/fist", ["mark"] = "mark" },
        };
        MeshAuthoring.MakeMesh(c, "strip", "head", [["hair_t_c_1", "hair_t_c_2"]], 20);
        c.Animations["a"] = new ChibiAnimation { Name = "a", Duration = 2, Loop = true };
        c.Validate();
        return new EditorSession(new EditorDocument("unused", c));
    }

    private static void Drag(EditorSession s, float x0, float y0, float x1, float y1, bool shift = false)
    {
        s.PointerDown(x0, y0);
        s.PointerMove((x0 + x1) / 2, (y0 + y1) / 2, shift);
        s.PointerMove(x1, y1, shift);
        s.PointerUp(x1, y1);
    }

    private static void Click(EditorSession s, float x, float y)
    {
        s.PointerDown(x, y);
        s.PointerUp(x, y);
    }

    private static BoneKey Key(EditorSession s, string bone, BoneProp prop, float t) =>
        s.Animation!.FindBoneTrack(bone, prop)!.Keys.Single(k => Math.Abs(k.T - t) < 1e-4);

    [Fact]
    public void 누르기는_고르기예요_뼈가_먼저고_그다음_그림_빈_곳은_풀기()
    {
        var s = Session();
        Click(s, 51, 49);
        Assert.Equal("head", s.Bone);
        Assert.Null(s.Slot);

        Click(s, 104, 104); // 손 그림
        Assert.Equal("hand", s.Slot);
        Assert.Equal("root", s.Bone);

        Click(s, 44, 250); // 띠(메시): 부모 뼈가 같이 골라져요
        Assert.Equal("strip", s.Slot);
        Assert.Equal("head", s.Bone);

        Click(s, 50, 201); // 뼈를 누르면 그림 고르기는 풀려요
        Assert.Equal("hair_t_c_2", s.Bone);
        Assert.Null(s.Slot);

        Click(s, 300, 300);
        Assert.Null(s.Bone);
        Assert.Null(s.Slot);
        Assert.False(s.Doc.Dirty);
    }

    [Fact]
    public void 숨긴_그림은_눌러도_안_골라져요()
    {
        var s = Session();
        s.ToggleSlotHidden("strip");
        Click(s, 44, 250);
        Assert.Null(s.Slot);
        Assert.Null(s.DrawPose().SlotAttachments[2]);
        Assert.Equal("strip", s.CurrentPose().SlotAttachments[2]);
    }

    [Fact]
    public void 애니메이트에서_아무_데나_끌면_고른_뼈가_돌고_키가_들어가요_되돌리기는_한_번()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.SelectBone("head");
        Drag(s, 150, 50, 50, 150); // 기준점 (50,50) 둘레로 90도
        Assert.Equal(90f, Key(s, "head", BoneProp.Rotate, 0).X, 1);
        Assert.Equal(KeyState.Keyed, s.KeyStateOf("head", BoneProp.Rotate));
        Assert.Equal(90f, s.CurrentPose().Bones[1].Rotate, 1);

        s.Doc.Undo();
        Assert.Null(s.Animation!.FindBoneTrack("head", BoneProp.Rotate));
        Assert.False(s.Doc.CanUndo);
    }

    [Fact]
    public void 고른_뼈가_없으면_뼈_위에서_끌기_시작할_때_그_뼈를_골라_돌려요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        Drag(s, 300, 300, 350, 300); // 고른 뼈도 없고 뼈 위도 아님 → 아무 일 없음
        Assert.Null(s.Bone);
        Assert.Empty(s.Animation!.Tracks);

        Drag(s, 52, 100, 152, 100); // hair_t_c_1 기준점에서 시작
        Assert.Equal("hair_t_c_1", s.Bone);
        Assert.NotNull(s.Animation!.FindBoneTrack("hair_t_c_1", BoneProp.Rotate));
    }

    [Fact]
    public void Shift_를_누르면_15도_단위로_돌아요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.SelectBone("head");
        Drag(s, 150, 50, 150, 90, shift: true); // 약 21.8도 → 15도
        Assert.Equal(15f, Key(s, "head", BoneProp.Rotate, 0).X, 3);
    }

    [Fact]
    public void 자동_키를_끄면_주황으로_남고_키_단추를_눌러야_키가_돼요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.AutoKey = false;
        s.SelectBone("head");
        Drag(s, 150, 50, 50, 150);
        Assert.Empty(s.Animation!.Tracks);
        Assert.Equal(KeyState.Changed, s.KeyStateOf("head", BoneProp.Rotate));
        Assert.Equal(90f, s.Value("head", BoneProp.Rotate).X, 1);
        Assert.Equal(90f, s.CurrentPose().Bones[1].Rotate, 1);
        Assert.False(s.Doc.Dirty);

        s.ToggleKey("head", BoneProp.Rotate);
        Assert.Equal(KeyState.Keyed, s.KeyStateOf("head", BoneProp.Rotate));
        Assert.Equal(90f, Key(s, "head", BoneProp.Rotate, 0).X, 1);

        s.ToggleKey("head", BoneProp.Rotate); // 빨강일 때 누르면 지워요
        Assert.Equal(KeyState.None, s.KeyStateOf("head", BoneProp.Rotate));
    }

    [Fact]
    public void 주황_값은_시각을_옮기면_사라지고_K_는_주황을_모두_키로_넣어요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.AutoKey = false;
        s.SelectBone("head");
        s.SetValue("head", BoneProp.Rotate, 30);
        s.Scrub(0.5);
        Assert.Equal(KeyState.None, s.KeyStateOf("head", BoneProp.Rotate));
        Assert.Equal(0f, s.Value("head", BoneProp.Rotate).X);

        s.SetValue("head", BoneProp.Rotate, 30);
        s.SetValue("head", BoneProp.Scale, 2, 2);
        s.KeySelected();
        Assert.Equal(30f, Key(s, "head", BoneProp.Rotate, 0.5f).X);
        Assert.Equal(2f, Key(s, "head", BoneProp.Scale, 0.5f).Y);
        s.Doc.Undo(); // K 한 번 = 되돌리기 한 번
        Assert.Empty(s.Animation!.Tracks);
    }

    [Fact]
    public void 이동_화살표를_잡으면_그_축만_움직여요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.SetTool(EditorTool.Translate);
        s.SelectBone("head");
        Assert.Equal(HandlePart.AxisX, s.HitHandle(90, 51));
        Assert.Equal(HandlePart.AxisY, s.HitHandle(51, 90));
        Assert.Equal(HandlePart.None, s.HitHandle(200, 200));
        Drag(s, 90, 51, 120, 80);
        var k = Key(s, "head", BoneProp.Translate, 0);
        Assert.Equal(30f, k.X, 3);
        Assert.Equal(0f, k.Y, 3);
    }

    [Fact]
    public void 애니메이트의_이동은_부모_뼈의_축을_따라요()
    {
        var s = Session();
        s.Doc.SetBoneKey("a", "head", BoneProp.Rotate, 0, 90);
        s.SetMode(EditorMode.Animate);
        s.SetTool(EditorTool.Translate);
        s.SelectBone("hair_t_c_1");
        Drag(s, 300, 300, 310, 300); // 화면에서 오른쪽 = 90도 돈 부모에게는 -Y
        var k = Key(s, "hair_t_c_1", BoneProp.Translate, 0);
        Assert.Equal(0f, k.X, 3);
        Assert.Equal(-10f, k.Y, 3);
        // 실제로 화면에서 오른쪽으로 10 갔는지
        var c = s.Character;
        var skin = Skeleton.ComputeSkinning(c, s.CurrentPose());
        var (x, y) = skin[2].Apply(50, 100);
        Assert.Equal(10f, x, 2);
        Assert.Equal(50f, y, 2);
    }

    [Fact]
    public void 설정의_이동은_기준점을_옮기고_회전과_크기는_저장_안_되는_시험_자세예요()
    {
        var s = Session();
        s.SelectBone("hair_t_c_1");
        Drag(s, 300, 300, 200, 300); // 회전 도구: 시험 자세
        Assert.True(s.HasTestPose);
        Assert.NotEqual(0f, s.CurrentPose().Bones[2].Rotate);
        Assert.False(s.Doc.Dirty);
        Assert.False(s.Doc.CanUndo);

        s.SetTool(EditorTool.Translate); // 구조를 고칠 때는 기본 자세로 보여요
        Assert.Equal(0f, s.CurrentPose().Bones[2].Rotate);
        Drag(s, 300, 300, 310, 295);
        var b = s.Character.Bones[2];
        Assert.Equal((60f, 95f), (b.PivotX, b.PivotY));
        Assert.True(s.Doc.Dirty);
        s.Doc.Undo();
        Assert.Equal((50f, 100f), (s.Character.Bones[2].PivotX, s.Character.Bones[2].PivotY));

        s.SetTool(EditorTool.Scale);
        Assert.NotEqual(0f, s.CurrentPose().Bones[2].Rotate); // 시험 자세가 다시 보여요
        s.ClearTestPose();
        Assert.Equal(0f, s.CurrentPose().Bones[2].Rotate);
    }

    [Fact]
    public void 설정의_이동_도구에서_끝점_손잡이를_끌면_끝점이_옮겨져요()
    {
        var s = Session();
        s.SetTool(EditorTool.Translate);
        s.SelectBone("hair_t_c_2");
        Assert.Equal(HandlePart.Tip, s.HitHandle(51, 301));
        Drag(s, 51, 301, 71, 311);
        Assert.Equal((70f, 310f), s.Character.Bones[3].Tip);
        Assert.Equal((50f, 200f), (s.Character.Bones[3].PivotX, s.Character.Bones[3].PivotY));
    }

    [Fact]
    public void 크기_도구는_오른쪽으로_끌면_가로세로_같이_커져요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.SetTool(EditorTool.Scale);
        s.SelectBone("head");
        Drag(s, 300, 300, 350, 300);
        var k = Key(s, "head", BoneProp.Scale, 0);
        Assert.Equal(1.5f, k.X, 3);
        Assert.Equal(1.5f, k.Y, 3);
    }

    [Fact]
    public void 뼈_만들기는_누른_자리에_자식을_만들고_끌면_끝점을_정해요()
    {
        var s = Session();
        s.SelectBone("head");
        s.SetTool(EditorTool.Create);
        Drag(s, 200, 100, 200, 150);
        Assert.Equal("bone_1", s.Bone);
        var b = s.Character.Bones[s.Character.BoneIndex("bone_1")];
        Assert.Equal("head", b.Parent);
        Assert.Equal((200f, 100f), (b.PivotX, b.PivotY));
        Assert.Equal((200f, 150f), b.Tip);
        s.Doc.Undo();
        Assert.True(s.Character.BoneIndex("bone_1") < 0);
        Assert.Null(s.Bone);

        s.SetMode(EditorMode.Animate); // 애니메이트에서는 못 써요
        Assert.Equal(EditorTool.Rotate, s.Tool);
        s.SetTool(EditorTool.Create);
        Assert.Equal(EditorTool.Rotate, s.Tool);
    }

    [Fact]
    public void 키_여러_개를_같이_옮기고_지우고_되돌릴_수_있어요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        foreach (float t in new[] { 0f, 0.5f, 1f }) s.Doc.SetBoneKey("a", "head", BoneProp.Rotate, t, t * 20);
        s.Doc.SetSwapKey("a", "hand", 0.5f, "fist");
        var rot = TrackRef.OfBone("head", BoneProp.Rotate);
        s.SelectKey(new KeyRef(rot, 0.5f));
        Assert.Equal("head", s.Bone);
        s.SelectKey(new KeyRef(rot, 1f), add: true);
        s.SelectKey(new KeyRef(TrackRef.OfSwap("hand"), 0.5f), add: true);

        s.MoveSelectedKeys(0.25f);
        Assert.Equal([0f, 0.75f, 1.25f], s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys.Select(k => k.T));
        Assert.Equal(0.75f, s.Animation!.FindSwapTrack("hand")!.Keys.Single().T);
        Assert.Equal(3, s.SelectedKeys.Count);
        Assert.Contains(new KeyRef(rot, 1.25f), s.SelectedKeys);

        // 시각 칸에 숫자로 적기: 가장 앞 키가 그 시각에 오게 같이 옮기고(눈금에 안 맞춤), 시각도 따라가요
        s.TypeTime(0.34);
        Assert.Equal([0f, 0.34f, 0.84f], s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys.Select(k => k.T));
        Assert.Equal(0.34f, s.Animation!.FindSwapTrack("hand")!.Keys.Single().T);
        Assert.Equal(0.34f, s.SelectedKeyTime);
        Assert.Equal(0.34, s.Time, 3);
        s.TypeTime(0.75);
        s.Doc.Undo();
        s.Doc.Undo();
        s.ClearKeys();
        s.TypeTime(0.123456); // 고른 키가 없으면 시각만
        Assert.Equal(0.123, s.Time, 6);
        Assert.Null(s.SelectedKeyTime);
        s.SelectKeys([new KeyRef(rot, 0.75f), new KeyRef(rot, 1.25f), new KeyRef(TrackRef.OfSwap("hand"), 0.75f)]);

        s.MoveSelectedKeys(5); // 길이(2초)를 넘지 않게 막아요
        Assert.Equal([0f, 1.5f, 2f], s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys.Select(k => k.T));

        s.Doc.Undo();
        s.Doc.Undo();
        Assert.Equal([0f, 0.5f, 1f], s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys.Select(k => k.T));

        s.SelectKeys([new KeyRef(rot, 0.5f), new KeyRef(rot, 1f), new KeyRef(TrackRef.OfSwap("hand"), 0.5f)]);
        s.DeleteSelectedKeys();
        Assert.Equal([0f], s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys.Select(k => k.T));
        Assert.Null(s.Animation!.FindSwapTrack("hand"));
        Assert.Empty(s.SelectedKeys);
        s.Doc.Undo(); // 지우기 한 번 = 되돌리기 한 번
        Assert.Equal(3, s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys.Count);
    }

    [Fact]
    public void 키를_복사해_지금_시각에_붙여요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.Doc.SetBoneKey("a", "head", BoneProp.Rotate, 0.25f, 10, 0, Curve.Linear);
        s.Doc.SetBoneKey("a", "head", BoneProp.Rotate, 0.5f, 20);
        var rot = TrackRef.OfBone("head", BoneProp.Rotate);
        s.SelectKeys([new KeyRef(rot, 0.25f), new KeyRef(rot, 0.5f)]);
        s.CopyKeys();
        s.Scrub(1);
        s.PasteKeys();
        var keys = s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys;
        Assert.Equal([0.25f, 0.5f, 1f, 1.25f], keys.Select(k => k.T));
        Assert.Equal(10f, keys[2].X);
        Assert.Equal(CurveKind.Linear, keys[2].Curve.Kind);
        Assert.Equal(20f, keys[3].X);
        Assert.Equal(2, s.SelectedKeys.Count);
        s.Doc.Undo();
        Assert.Equal(2, s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys.Count);
    }

    [Fact]
    public void 앞뒤_키로_건너뛰고_시각을_한_칸씩_옮겨요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.Doc.SetBoneKey("a", "head", BoneProp.Rotate, 0.4f, 1);
        s.Doc.SetSwapKey("a", "hand", 1.2f, "fist");
        s.JumpKey(1);
        Assert.Equal(0.4, s.Time, 4);
        s.JumpKey(1);
        Assert.Equal(1.2, s.Time, 4);
        s.JumpKey(1);
        Assert.Equal(1.2, s.Time, 4);
        s.JumpKey(-1);
        Assert.Equal(0.4, s.Time, 4);
        s.StepTime(1);
        Assert.Equal(0.45, s.Time, 4);
        s.StepTime(-100);
        Assert.Equal(0, s.Time, 4);
    }

    [Fact]
    public void 바꿔_끼우기는_설정에서는_미리_보기_애니메이트에서는_키예요()
    {
        var s = Session();
        s.SetSwap("hand", "fist");
        Assert.Equal("hand/fist", s.ShownAttachment("hand"));
        Assert.False(s.Doc.Dirty);

        s.SetMode(EditorMode.Animate);
        Assert.Equal("hand", s.ShownAttachment("hand"));
        s.Scrub(0.5);
        s.SetSwap("hand", "fist");
        Assert.Equal(KeyState.Keyed, s.SwapKeyState("hand"));
        Assert.Equal("fist", s.Animation!.FindSwapTrack("hand")!.Keys.Single().Value);

        s.AutoKey = false;
        s.Scrub(1);
        s.SetSwap("hand", "default");
        Assert.Equal(KeyState.Changed, s.SwapKeyState("hand"));
        Assert.Equal("hand", s.ShownAttachment("hand"));
        Assert.Single(s.Animation!.FindSwapTrack("hand")!.Keys);
        s.ToggleSwapKey("hand");
        Assert.Equal(2, s.Animation!.FindSwapTrack("hand")!.Keys.Count);
    }

    [Fact]
    public void 평소에_빈_칸은_바꿔_끼울_첫_그림의_뼈_아래에_달려요()
    {
        var s = Session();
        Assert.Equal("head", s.BoneOfSlot("mark"));
        Assert.Equal("root", s.BoneOfSlot("hand"));
        Assert.Equal("head", s.BoneOfSlot("strip"));
    }

    [Fact]
    public void 재생하면_시각이_흐르고_반복_동작은_되감겨요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.TogglePlay();
        Assert.True(s.Advance(1.5));
        Assert.True(s.Advance(1.0));
        Assert.Equal(0.5, s.Time, 4);
        Assert.Equal(2.5, s.CommonClock, 4);
        s.Scrub(0.2);
        Assert.False(s.Playing);
        Assert.False(s.Advance(1));
    }
    private static float Weight(EditorSession s, string attachment, int vertex, string bone) =>
        s.Character.Attachments[attachment].Weights[vertex].Where(w => w.Bone == bone).Select(w => w.Weight).FirstOrDefault();

    /// <summary>띠 메시에서 (x, y) 에 가장 가까운 점.</summary>
    private static int Nearest(EditorSession s, float x, float y)
    {
        var v = s.Character.Attachments["strip"].Vertices;
        return Enumerable.Range(0, v.Length / 2).MinBy(i => (v[i * 2] - x) * (v[i * 2] - x) + (v[i * 2 + 1] - y) * (v[i * 2 + 1] - y));
    }

    [Fact]
    public void 가중치_도구로_끌면_붓_안의_점만_고른_뼈를_더_따라가고_되돌리기_한_번에_돌아와요()
    {
        var s = Session();
        s.SelectSlot("strip");
        s.SetTool(EditorTool.Weights);
        s.SelectBone("hair_t_c_2");
        Assert.Equal("strip", s.Slot); // 칠할 메시는 그대로
        Assert.Equal("strip", s.PaintTarget);
        s.BrushRadius = 25;
        s.BrushStrength = 1;

        int near = Nearest(s, 60, 80), far = Nearest(s, 60, 280);
        float nearBefore = Weight(s, "strip", near, "hair_t_c_2"), farBefore = Weight(s, "strip", far, "hair_t_c_2");
        Assert.True(nearBefore < 0.01f);
        var farWeights = s.Character.Attachments["strip"].Weights[far].ToArray();

        Drag(s, 150, 80, 60, 80); // 붓이 점 가까이 지나가요
        Assert.True(Weight(s, "strip", near, "hair_t_c_2") > 0.9f);
        Assert.Equal(farBefore, Weight(s, "strip", far, "hair_t_c_2"));
        Assert.Equal(farWeights, s.Character.Attachments["strip"].Weights[far]);
        foreach (var w in s.Character.Attachments["strip"].Weights) Assert.Equal(1f, w.Sum(x => x.Weight), 3);
        Assert.True(MeshAuthoring.ReadGen(s.Character.Attachments["strip"]).Manual);

        s.Doc.Undo();
        Assert.Equal(nearBefore, Weight(s, "strip", near, "hair_t_c_2"));
        Assert.False(MeshAuthoring.ReadGen(s.Character.Attachments["strip"]).Manual);
        Assert.False(s.Doc.CanUndo);
    }

    [Fact]
    public void Shift_로_칠하면_덜어_내고_칠한_가중치는_뼈를_옮겨도_남고_되돌리면_규칙대로예요()
    {
        var s = Session();
        s.SelectSlot("strip");
        s.SetTool(EditorTool.Weights);
        s.SelectBone("hair_t_c_2");
        s.BrushRadius = 25;
        s.BrushStrength = 1;
        int v = Nearest(s, 60, 280);
        Assert.True(Weight(s, "strip", v, "hair_t_c_2") > 0.99f);
        var rule = s.Character.Attachments["strip"].Weights.Select(w => w.ToArray()).ToArray();

        s.PointerDown(150, 280, shift: true);
        s.PointerMove(100, 280, true);
        s.PointerMove(60, 280, true);
        s.PointerUp(60, 280);
        Assert.True(Weight(s, "strip", v, "hair_t_c_2") < 0.1f);
        Assert.True(Weight(s, "strip", v, "head") > 0.9f); // 다른 뼈가 없던 점은 부모 뼈가 받아요

        s.Doc.MoveBone("hair_t_c_2", 50, 210); // 규칙으로 다시 계산하지 않아요
        Assert.True(Weight(s, "strip", v, "hair_t_c_2") < 0.1f);

        s.Doc.ResetWeights("strip");
        s.Doc.MoveBone("hair_t_c_2", 50, 200);
        Assert.Equal(rule, s.Character.Attachments["strip"].Weights);
    }

    [Fact]
    public void 가중치_도구에서_누르기는_뼈면_칠할_뼈_고르기_메시_위면_붓_한_번이에요()
    {
        var s = Session();
        s.SelectSlot("strip");
        s.SetTool(EditorTool.Weights);
        Click(s, 50, 200); // 체인 2번 뼈의 기준점
        Assert.Equal("hair_t_c_2", s.Bone);
        Assert.Equal("strip", s.Slot);

        s.BrushRadius = 20;
        s.BrushStrength = 0.5f;
        int v = Nearest(s, 60, 80);
        float before = Weight(s, "strip", v, "hair_t_c_2");
        Click(s, 62, 82);
        Assert.Equal(before + 0.5f * (1 - (2 * 2 + 2 * 2) / 400f), Weight(s, "strip", v, "hair_t_c_2"), 3);

        s.SetMode(EditorMode.Animate); // 애니메이트 모드에는 가중치 도구가 없어요
        Assert.Equal(EditorTool.Rotate, s.Tool);
        s.SetTool(EditorTool.Weights);
        Assert.Equal(EditorTool.Rotate, s.Tool);
    }

    [Fact]
    public void 칠한_메시에서_뼈를_지우면_그_몫은_부모_뼈로_가요()
    {
        var s = Session();
        s.Doc.PaintWeights("strip", "hair_t_c_2", [(0, 0.5f)]);
        s.Doc.RemoveBone("hair_t_c_2");
        var a = s.Character.Attachments["strip"];
        Assert.All(a.Weights, w => Assert.DoesNotContain(w, x => x.Bone == "hair_t_c_2"));
        Assert.All(a.Weights, w => Assert.Equal(1f, w.Sum(x => x.Weight), 3));
    }

    [Fact]
    public void 동작_이름을_바꾸면_키는_그대로고_저장하면_옛_파일이_없어져요()
    {
        string folder = TestArt.TempFolder();
        var c = TestArt.TinyCharacter();
        c.Animations["a"] = new ChibiAnimation { Name = "a", Duration = 2, Loop = true };
        var doc = new EditorDocument(folder, c);
        string bone = c.Bones[^1].Name;
        doc.SetBoneKey("a", bone, BoneProp.Rotate, 0.5f, 30);
        doc.Save();
        Assert.True(File.Exists(Path.Combine(folder, "animations", "a.json")));

        var s = new EditorSession(doc);
        doc.RenameAnimation("a", "walk");
        Assert.Equal("walk", s.AnimationName);
        Assert.Equal(30, doc.Character.Animations["walk"].FindBoneTrack(bone, BoneProp.Rotate)!.Keys[0].X);
        doc.NewAnimation("b");
        Assert.Throws<InvalidOperationException>(() => doc.RenameAnimation("b", "walk"));
        Assert.Throws<InvalidOperationException>(() => doc.RenameAnimation("b", "a/b"));

        doc.Save();
        Assert.False(File.Exists(Path.Combine(folder, "animations", "a.json")));
        Assert.Equal("walk", ChibiAnimation.Load(Path.Combine(folder, "animations", "walk.json")).Name);

        doc.Undo(); // b 만들기
        doc.Undo(); // 이름 바꾸기
        Assert.True(doc.Character.Animations.ContainsKey("a"));
    }

    [Fact]
    public void 행_이름을_누르면_그_뼈가_골라지고_행을_끌어_순서를_바꿔요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.Doc.SetBoneKey("a", "head", BoneProp.Rotate, 0, 0);
        s.Doc.SetBoneKey("a", "hair_t_c_1", BoneProp.Rotate, 0, 0);
        s.Doc.SetSwapKey("a", "hand", 0, "fist");
        var head = TrackRef.OfBone("head", BoneProp.Rotate);
        var hair = TrackRef.OfBone("hair_t_c_1", BoneProp.Rotate);
        var hand = TrackRef.OfSwap("hand");

        s.SelectRow(hair);
        Assert.Equal("hair_t_c_1", s.Bone);
        s.SelectRow(hand); // 그림 바꾸기 행은 고를 뼈가 없어요
        Assert.Equal("hair_t_c_1", s.Bone);

        s.MoveRow(head, 3); // 맨 아래로
        Assert.Equal([hair, hand, head], s.Rows());
        s.MoveRow(hand, 0); // 맨 위로
        Assert.Equal([hand, hair, head], s.Rows());
        s.MoveRow(hair, 1); // 제자리
        s.MoveRow(hair, 2); // 제자리(자기 바로 뒤)
        Assert.Equal([hand, hair, head], s.Rows());
        s.Doc.Undo();
        Assert.Equal([hair, hand, head], s.Rows());

        // 저장하고 다시 읽어도 순서가 남아요
        var again = ChibiAnimation.Parse(s.Animation!.ToJson());
        Assert.Equal(["hair_t_c_1", "head"], again.Tracks.OfType<BoneTrack>().Select(t => t.Bone));
    }

    [Fact]
    public void 빈_자리_더블클릭은_그_시각에_보이던_값으로_키를_넣어요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.Doc.SetBoneKey("a", "head", BoneProp.Rotate, 0, 0, 0, Curve.Linear);
        s.Doc.SetBoneKey("a", "head", BoneProp.Rotate, 1, 40);
        s.Doc.SetSwapKey("a", "hand", 0, "fist");
        var head = TrackRef.OfBone("head", BoneProp.Rotate);

        s.AddKeyAt(head, 0.5);
        var key = Key(s, "head", BoneProp.Rotate, 0.5f);
        Assert.Equal(20, key.X, 3);                       // 자세는 안 바뀌어요
        Assert.Equal(CurveKind.Linear, key.Curve.Kind);   // 앞 키의 곡선을 이어받아요
        Assert.Equal(0.5, s.Time, 3);
        Assert.Equal([new KeyRef(head, 0.5f)], s.SelectedKeys);

        s.AddKeyAt(head, 0.5); // 이미 있으면 그대로
        Assert.Equal(3, s.Animation!.FindBoneTrack("head", BoneProp.Rotate)!.Keys.Count);

        s.AddKeyAt(TrackRef.OfSwap("hand"), 1.5);
        Assert.Equal(["fist", "fist"], s.Animation!.FindSwapTrack("hand")!.Keys.Select(k => k.Value));
    }

    [Fact]
    public void 그리는_순서_키를_넣으면_그_시각부터_칸이_앞으로_와요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        s.SelectSlot("strip");
        Assert.Equal(OrderTrack.Default, s.OrderValue("strip"));
        s.SetTime(0.5);
        s.SetOrder("strip", OrderTrack.Front);
        Assert.Equal(KeyState.Keyed, s.OrderKeyState("strip"));
        Assert.Equal([TrackRef.OfOrder("strip")], s.Rows());

        s.SetTime(1);
        Assert.Equal([2, 0, 1], s.CurrentPose().DrawOrder);   // strip 이 맨 앞
        Assert.Equal("strip", s.HitSlot(50, 150));
        s.SetOrder("strip", OrderTrack.Default);
        Assert.Equal([0, 1, 2], s.CurrentPose().DrawOrder);

        s.SelectRow(TrackRef.OfOrder("strip"));
        Assert.Equal("strip", s.Slot);

        s.ToggleOrderKey("strip");                            // 1초의 키를 지워요
        Assert.Equal(KeyState.None, s.OrderKeyState("strip"));
        Assert.Equal([2, 0, 1], s.CurrentPose().DrawOrder);

        Assert.Throws<InvalidOperationException>(() => s.Doc.SetOrderKey("a", "strip", 0, "above:no_such"));
        Assert.Throws<InvalidOperationException>(() => s.Doc.SetOrderKey("a", "strip", 0, "sideways"));
    }

    [Fact]
    public void 그리는_순서_목록에서_칸을_끌어_옮기면_지금_시각의_순서가_그대로_돼요()
    {
        var s = Session();
        var n = s.OrderList();
        string a = n[0], b = n[1], c = n[2];
        s.SetMode(EditorMode.Animate);
        s.SetTime(0.5);

        s.MoveOrder(c, 0);                                     // 맨 앞으로: a 바로 앞
        Assert.Equal([c, a, b], s.OrderList());
        Assert.Equal("above:" + a, s.OrderValue(c));
        Assert.Equal(KeyState.Keyed, s.OrderKeyState(c));

        s.MoveOrder(b, 0);                                     // 옮겨진 c 의 앞으로(사슬)
        Assert.Equal([b, c, a], s.OrderList());
        Assert.Equal("above:" + c, s.OrderValue(b));

        s.MoveOrder(c, 2);                                     // c 를 맨 뒤로: c 에 붙어 있던 b 는 제자리에 남아요
        Assert.Equal([b, a, c], s.OrderList());
        Assert.Equal(OrderTrack.Back, s.OrderValue(c));
        Assert.Equal("above:" + a, s.OrderValue(b));
        Assert.Equal([s.Character.SlotIndex(b), s.Character.SlotIndex(a), s.Character.SlotIndex(c)], s.CurrentPose().DrawOrder);

        s.Doc.Undo();                                          // 되돌리기 한 번에 끌기 한 번
        Assert.Equal([b, c, a], s.OrderList());

        s.MoveOrder(b, 0);                                     // 같은 자리에 놓으면 아무 일도 없어요
        Assert.Equal([b, c, a], s.OrderList());

        s.SetTime(0);
        Assert.Equal([a, b, c], s.OrderList());                // 키를 넣은 시각 전에는 원래 순서
        s.SetTime(0.5);
        s.ResetOrders();
        Assert.Equal([a, b, c], s.OrderList());

        s.SetMode(EditorMode.Setup);                           // 설정 모드에서는 캐릭터의 칸 순서를 바꿔요
        s.MoveOrder(c, 0);
        Assert.Equal([c, a, b], s.Character.Slots.Select(o => o.Name));
        Assert.Equal([c, a, b], s.OrderList());
    }

    [Fact]
    public void 뼈와_자식_뼈의_그림을_한_번에_앞으로_올려요()
    {
        var s = Session();
        s.SetMode(EditorMode.Animate);
        Assert.Equal(["strip"], s.SlotsUnder("head"));        // mark 는 지금 비어 있어서 빠져요
        s.SetOrderUnder("head", OrderTrack.Front);
        Assert.Equal([2, 0, 1], s.CurrentPose().DrawOrder);
        s.SetOrderUnder("root", OrderTrack.Default);          // 순서를 바꾼 적 없는 hand 에는 키를 안 만들어요
        Assert.Null(s.Animation!.FindOrderTrack("hand"));
        Assert.Equal([0, 1, 2], s.CurrentPose().DrawOrder);
        s.Doc.Undo();
        Assert.Equal([2, 0, 1], s.CurrentPose().DrawOrder);
    }

    /// <summary>폴더에 저장된 캐릭터로 여는 세션(그림 파일을 더하는 시험용)과 시험용 PNG 둘.</summary>
    private static (EditorSession S, string Small, string Full) SessionOnDisk()
    {
        var c = Session().Character;
        string dir = TestArt.TempFolder();
        foreach (var a in c.Attachments.Values)
        {
            using var bmp = SKBitmap.FromImage(a.Texture!);
            TestArt.SavePng(bmp, Path.Combine(dir, a.Image));
        }
        CharacterIO.Save(c, dir);
        foreach (var anim in c.Animations.Values) CharacterIO.SaveAnimation(anim, dir);
        string small = Path.Combine(dir, "src_small.png"), full = Path.Combine(dir, "src_full.png");
        using (var bmp = TestArt.Rect(20, 20, 4, 4, 10, 12, SKColors.Purple)) TestArt.SavePng(bmp, small);     // 가장자리가 투명한 작은 그림
        using (var bmp = TestArt.Rect(400, 400, 300, 50, 10, 10, SKColors.Purple)) TestArt.SavePng(bmp, full); // 캔버스 크기
        return (new EditorSession(EditorDocument.Open(dir)), small, full);
    }

    [Fact]
    public void 애니메이트에서_그림을_더하면_새_값이_생기고_지금_시각에_키가_들어가요()
    {
        var (s, small, _) = SessionOnDisk();
        s.SetMode(EditorMode.Animate);
        s.SetTime(0.5);
        Assert.Null(s.AddImageSlot("hand"));            // 칸이 둘(hand, mark)인 묶음: 그림을 골라야 해요
        Assert.Throws<InvalidOperationException>(() => s.AddImage("hand", "star", small));
        s.SelectSlot("hand");
        Assert.Equal("hand", s.AddImageSlot("hand"));
        s.AddImage("hand", "star", small);

        var c = s.Character;
        var a = c.Attachments["hand/star/hand"];
        Assert.Equal("root", a.Bone);
        Assert.Equal(new RectF(97, 96, 14, 16), a.Rect);   // 10×12 + 여백 2, 손 그림(100,100,8,8)의 가운데에
        Assert.True(File.Exists(Path.Combine(s.Doc.Folder, "images", "hand", "star", "hand.png")));
        Assert.Equal("hand/star/hand", c.Swaps["hand"]["star"]["hand"]);
        Assert.Null(c.Swaps["hand"]["star"]["mark"]);      // 나머지 칸은 보이던 그대로
        Assert.Equal("star", s.Animation!.FindSwapTrack("hand")!.Keys.Single(k => k.T == 0.5f).Value);
        Assert.Equal("hand/star/hand", s.CurrentPose().SlotAttachments[0]);
        Assert.Throws<InvalidOperationException>(() => s.AddImage("hand", "star", small));   // 같은 값 이름

        s.Doc.Undo();                                      // 등록과 키가 한 번에 되돌려져요
        Assert.False(s.Character.Swaps["hand"].ContainsKey("star"));
        Assert.Null(s.Animation!.FindSwapTrack("hand"));
        s.Doc.Redo();                                      // 다시 하면 그림도 폴더에서 다시 읽어요
        Assert.NotNull(s.Character.Attachments["hand/star/hand"].Texture);

        s.Doc.Save();
        var again = CharacterIO.Load(s.Doc.Folder);
        Assert.NotNull(again.Attachments["hand/star/hand"].Texture);
        Assert.Equal("star", again.Animations["a"].FindSwapTrack("hand")!.Keys[0].Value);
    }

    [Fact]
    public void 설정에서_묶음이_없는_칸에_그림을_더하고_그림_파일을_갈아_끼워요()
    {
        var (s, small, full) = SessionOnDisk();
        s.SelectSlot("strip");
        s.AddImage("strip", "alt", full);                  // strip 은 어느 묶음에도 없어요 → 칸 이름으로 묶음을 만들어요
        var c = s.Character;
        Assert.Equal(["default", "alt"], c.Swaps["strip"].Keys);
        Assert.Equal("strip", c.Swaps["strip"]["default"]["strip"]);
        Assert.Equal(new RectF(298, 48, 14, 14), c.Attachments["strip/alt"].Rect);   // 캔버스 크기 그림은 그려진 자리 그대로
        Assert.Equal("head", c.Attachments["strip/alt"].Bone);                       // 메시였던 strip 의 부모 뼈
        Assert.Equal("alt", s.SwapValue("strip"));         // 설정 모드에서는 미리 보기로 골라져요
        Assert.Equal("strip/alt", s.CurrentPose().SlotAttachments[2]);

        var before = c.Attachments["hand"].Texture;
        s.Doc.ReplaceImage("hand", small);
        var hand = s.Character.Attachments["hand"];
        Assert.Equal("images/hand~2.png", hand.Image);     // 있던 파일은 덮어쓰지 않아요
        Assert.Equal(new RectF(97, 96, 14, 16), hand.Rect);
        Assert.NotSame(before, hand.Texture);
        s.Doc.Undo();
        Assert.Equal("images/hand.png", s.Character.Attachments["hand"].Image);
        Assert.Equal(8, s.Character.Attachments["hand"].Texture!.Width);             // 되돌리면 옛 그림을 다시 읽어요

        s.Doc.ReplaceImage("strip", small);                // 메시는 같은 체인으로 다시 만들어요
        var strip = s.Character.Attachments["strip"];
        Assert.Equal(Attachment.Mesh, strip.Type);
        Assert.Equal(strip.Vertices.Length / 2, strip.Weights.Length);
        s.Character.Validate();
    }

    [Fact]
    public void 뼈를_뒤집으면_크기와_보정한_회전_키가_들어가고_그림은_제자리에_있어요()
    {
        // 기준점 (100,100) 에서 오른쪽으로 누운 팔: 그림 가운데가 (130,100). 접는 축 = 가로(-90°)
        var c = new ChibiCharacter { Name = "t", CanvasWidth = 300, CanvasHeight = 300 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 100, PivotY = 250 });
        c.Bones.Add(new Bone { Name = "arm", Parent = "root", PivotX = 100, PivotY = 100 });
        c.Attachments["arm"] = TestArt.Region("arm", "arm", 100, 90, 60, 20, SKColors.Blue);
        c.Slots.Add(new Slot { Name = "arm", Attachment = "arm" });
        c.Animations["a"] = new ChibiAnimation { Name = "a", Duration = 2, Loop = false };
        var s = new EditorSession(new EditorDocument("unused", c));
        s.SetMode(EditorMode.Animate);

        float lean = s.RestLean("arm");
        Assert.InRange(lean, -91, -89);

        (float X, float Y) Center()
        {
            var cc = s.Character;
            var pts = ChibiRenderer.DeformedPoints(cc, cc.Attachments["arm"], Skeleton.ComputeSkinning(cc, s.CurrentPose()));
            return (pts.Average(p => p.X), pts.Average(p => p.Y));
        }

        s.Doc.SetBoneKey("a", "arm", BoneProp.Rotate, 0, 0);
        s.Doc.SetBoneKey("a", "arm", BoneProp.Rotate, 1.5f, 10);   // 뒤에 있던 키
        s.SetTime(0.25);
        var early = Center();
        s.SetTime(0.5);
        var (bx, by) = Center();
        float shown = s.Value("arm", BoneProp.Rotate).X;
        Assert.False(s.IsFlipped("arm"));
        s.ToggleFlip("arm");
        Assert.True(s.IsFlipped("arm"));
        var scale = s.Animation!.FindBoneTrack("arm", BoneProp.Scale)!;
        Assert.Equal([(0f, 1f), (0.5f, -1f)], scale.Keys.Select(k => (k.T, k.X)));
        Assert.All(scale.Keys, k => Assert.Equal(CurveKind.Step, k.Curve.Kind));
        var rot = s.Animation!.FindBoneTrack("arm", BoneProp.Rotate)!;
        Assert.Equal([0f, 0.499f, 0.5f, 1.5f], rot.Keys.Select(k => k.T));
        Assert.Equal(shown + 2 * lean, rot.Keys[2].X, 1);
        Assert.Equal(10 + 2 * lean, rot.Keys[3].X, 2);              // 뒤의 키도 같이 옮겨져요
        var (fx, fy) = Center();
        Assert.InRange(fx, bx - 2, bx + 2);   // 뒤집어도 그림이 제자리
        Assert.InRange(fy, by - 2, by + 2);

        s.SetTime(0.25);                  // 뒤집기 전 구간은 그대로
        Assert.False(s.IsFlipped("arm"));
        Assert.InRange(Center().X, early.X - 1, early.X + 1);
        Assert.InRange(Center().Y, early.Y - 1, early.Y + 1);

        s.SetTime(1);
        s.ToggleFlip("arm");              // 다시 누르면 풀려요
        Assert.False(s.IsFlipped("arm"));
        Assert.Equal(10, s.Animation!.FindBoneTrack("arm", BoneProp.Rotate)!.Keys.Single(k => k.T == 1.5f).X, 2);   // 풀면 뒤의 키도 돌아와요
        s.SetTime(0.75);
        Assert.True(s.IsFlipped("arm"));

        s.Doc.Undo();
        s.Doc.Undo();                     // 뒤집기 한 번 = 되돌리기 한 번
        Assert.Null(s.Animation!.FindBoneTrack("arm", BoneProp.Scale));
        Assert.Equal(2, s.Animation!.FindBoneTrack("arm", BoneProp.Rotate)!.Keys.Count);
    }

    [Fact]
    public void 손_뼈를_만들면_손_그림들이_옮겨_붙고_모습은_그대로예요()
    {
        // 아래로 늘어진 아래팔(팔꿈치 50,50) 끝에 손(46,90)-(54,100). 주먹은 바꿔 끼우는 그림.
        var c = new ChibiCharacter { Name = "t", CanvasWidth = 120, CanvasHeight = 120 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 50, PivotY = 110 });
        c.Bones.Add(new Bone { Name = "forearm_l", Parent = "root", PivotX = 50, PivotY = 50 });
        c.Attachments["forearm_l"] = TestArt.Region("forearm_l", "forearm_l", 46, 50, 8, 40, SKColors.Gray);
        c.Attachments["hand_l"] = TestArt.Region("hand_l", "forearm_l", 46, 90, 8, 10, SKColors.Yellow);
        c.Attachments["hand_l/fist"] = TestArt.Region("hand_l/fist", "forearm_l", 46, 90, 8, 8, SKColors.Orange);
        c.Slots.Add(new Slot { Name = "hand_l", Attachment = "hand_l" });
        c.Slots.Add(new Slot { Name = "forearm_l", Attachment = "forearm_l" });
        c.Swaps["hand_l"] = new() { ["default"] = new() { ["hand_l"] = "hand_l" }, ["fist"] = new() { ["hand_l"] = "hand_l/fist" } };
        string dir = TestArt.TempFolder();
        foreach (var a in c.Attachments.Values)
        {
            using var bmp = SKBitmap.FromImage(a.Texture!);
            TestArt.SavePng(bmp, Path.Combine(dir, a.Image));
        }
        using var before = ChibiRenderer.RenderToBitmap(c, ChibiPose.Setup(c), 120, 120);

        Assert.Equal(1, HandBones.Add(c, dir));             // 오른손은 없어서 왼손만
        c.Validate();
        var hand = c.Bones[c.BoneIndex("hand_l")];
        Assert.Equal("forearm_l", hand.Parent);
        Assert.Equal(50, hand.PivotX, 1);
        // 손목 = 팔꿈치에서 정해진 거리(캔버스 1024 에서 77.5px). 손 그림이 어디서 시작하든(소매에 가려 손끝만 있어도) 같아요
        Assert.Equal(50 + HandBones.ForearmLength * 120 / 1024, hand.PivotY, 1);
        Assert.Equal("hand_l", c.Attachments["hand_l"].Bone);
        Assert.Equal("hand_l", c.Attachments["hand_l/fist"].Bone);
        Assert.Equal("forearm_l", c.Attachments["forearm_l"].Bone);   // 팔은 그대로
        Assert.Equal(0, HandBones.Add(c, dir));             // 다시 불러도 그대로

        using var after = ChibiRenderer.RenderToBitmap(c, ChibiPose.Setup(c), 120, 120);
        Assert.Equal(before.Bytes, after.Bytes);            // 기본 자세는 똑같이 보여요

        var pose = ChibiPose.Setup(c);                      // 손 뼈만 돌리면 손만 움직여요
        pose.Bones[c.BoneIndex("hand_l")].Rotate = 90;
        using var turned = ChibiRenderer.RenderToBitmap(c, pose, 120, 120);
        Assert.Equal(SKColors.Gray, turned.GetPixel(50, 70));
        Assert.NotEqual(SKColors.Yellow, turned.GetPixel(50, 98));
    }
}
