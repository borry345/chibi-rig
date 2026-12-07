using ChibiRig.Authoring;
using SkiaSharp;

namespace ChibiRig.Tests;

public class MeshTests
{
    private static MeshAuthoring.AlphaMask Mask(int w, int h, Func<int, int, bool> opaque)
    {
        var alpha = new byte[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                alpha[y * w + x] = opaque(x, y) ? (byte)255 : (byte)0;
        return new MeshAuthoring.AlphaMask { Width = w, Height = h, Alpha = alpha };
    }

    /// <summary>머리(head) 아래로 곧게 내려가는 체인 2개: 기준점 (50,100), (50,200), 끝 (50,300).</summary>
    private static ChibiCharacter ChainCharacter()
    {
        var c = new ChibiCharacter { CanvasWidth = 400, CanvasHeight = 400 };
        c.Bones.Add(new Bone { Name = "head", Parent = null, PivotX = 50, PivotY = 50 });
        c.Bones.Add(new Bone { Name = "hair_t_c_1", Parent = "head", PivotX = 50, PivotY = 100, Tip = (50, 200) });
        c.Bones.Add(new Bone { Name = "hair_t_c_2", Parent = "hair_t_c_1", PivotX = 50, PivotY = 200, Tip = (50, 300) });
        return c;
    }

    private static readonly string[][] OneChain = [["hair_t_c_1", "hair_t_c_2"]];
    private static readonly Dictionary<string, float> NoOverride = [];

    private static float W(BoneWeight[] ws, string bone) => ws.Where(w => w.Bone == bone).Sum(w => w.Weight);

    private static BoneWeight[] At(ChibiCharacter c, float x, float y, Dictionary<string, float>? blend = null) =>
        MeshAuthoring.ComputeWeights(c, [x, y], "head", OneChain, blend ?? NoOverride)[0];

    [Fact]
    public void 간격의_처음_값은_넓이에_맞추고_8에서_48_사이예요()
    {
        Assert.Equal(8, MeshAuthoring.DefaultSpacing(100));
        Assert.Equal(16, MeshAuthoring.DefaultSpacing(200 * 200));
        Assert.Equal(48, MeshAuthoring.DefaultSpacing(1000 * 1000));
    }

    [Fact]
    public void 격자는_불투명_픽셀이_든_칸만_남겨요()
    {
        // 30×20 그림에서 왼쪽 위 10×10 만 불투명, 간격 10 → 칸 1개
        var mask = Mask(30, 20, (x, y) => x < 10 && y < 10);
        var (v, t) = MeshAuthoring.BuildGrid(mask, new RectF(100, 200, 30, 20), 10);
        Assert.Equal(new float[] { 100, 200, 110, 200, 110, 210, 100, 210 }, v);
        Assert.Equal(new ushort[] { 0, 1, 2, 0, 2, 3 }, t);
    }

    [Fact]
    public void 이웃한_칸은_점을_같이_써요()
    {
        var mask = Mask(20, 10, (_, _) => true);
        var (v, t) = MeshAuthoring.BuildGrid(mask, new RectF(0, 0, 20, 10), 10);
        Assert.Equal(6, v.Length / 2);  // 2칸 = 점 6개
        Assert.Equal(12, t.Length);     // 삼각형 4개
    }

    [Fact]
    public void 같은_입력은_같은_메시예요()
    {
        var mask = Mask(64, 48, (x, y) => (x * 7 + y * 13) % 5 == 0);
        var a = MeshAuthoring.BuildGrid(mask, new RectF(3, 4, 64, 48), 9.5f);
        var b = MeshAuthoring.BuildGrid(mask, new RectF(3, 4, 64, 48), 9.5f);
        Assert.Equal(a.Vertices, b.Vertices);
        Assert.Equal(a.Triangles, b.Triangles);
    }

    [Fact]
    public void 가중치의_합은_1이고_휘는_구간_밖은_한_뼈_100이에요()
    {
        var c = ChainCharacter(); // 뼈 길이 100 씩 → 휘는 폭 60 (관절 ±30)
        foreach (float y in new[] { 0f, 60, 85, 100, 115, 150, 185, 200, 215, 260, 350 })
            Assert.Equal(1f, At(c, 55, y).Sum(w => w.Weight), 4);

        Assert.Equal(1f, W(At(c, 50, 69), "head"), 4);          // 관절 1 (100) − 30 보다 뿌리 쪽
        Assert.Equal(1f, W(At(c, 50, 131), "hair_t_c_1"), 4);   // 관절 1 과 2 사이
        Assert.Equal(1f, W(At(c, 50, 169), "hair_t_c_1"), 4);
        Assert.Equal(1f, W(At(c, 50, 231), "hair_t_c_2"), 4);   // 관절 2 (200) + 30 너머
    }

    [Fact]
    public void 관절_가운데는_반반이고_부드럽게_넘어가요()
    {
        var c = ChainCharacter();
        var mid = At(c, 50, 100);
        Assert.Equal(0.5f, W(mid, "head"), 4);
        Assert.Equal(0.5f, W(mid, "hair_t_c_1"), 4);
        // smoothstep: 구간의 1/4 지점(85) → u = 0.25 → 0.15625
        Assert.Equal(0.15625f, W(At(c, 50, 85), "hair_t_c_1"), 4);
        var mid2 = At(c, 50, 200);
        Assert.Equal(0.5f, W(mid2, "hair_t_c_1"), 4);
        Assert.Equal(0.5f, W(mid2, "hair_t_c_2"), 4);
    }

    [Fact]
    public void 뿌리보다_앞은_부모에_끝_너머는_마지막_뼈에_붙어요()
    {
        var c = ChainCharacter();
        Assert.Equal(1f, W(At(c, 80, 10), "head"), 4);          // 첫 기준점보다 훨씬 위 (s 음수)
        Assert.Equal(1f, W(At(c, 20, 380), "hair_t_c_2"), 4);   // 끝점 너머
    }

    [Fact]
    public void 휘는_폭을_바꿀_수_있고_0이면_딱_잘려요()
    {
        var c = ChainCharacter();
        var wide = new Dictionary<string, float> { ["hair_t_c_1"] = 100 };
        Assert.True(W(At(c, 50, 60, wide), "hair_t_c_1") > 0);  // ±50 이라 60 도 섞여요
        var zero = new Dictionary<string, float> { ["hair_t_c_1"] = 0 };
        Assert.Equal(1f, W(At(c, 50, 99, zero), "head"), 4);
        Assert.Equal(1f, W(At(c, 50, 101, zero), "hair_t_c_1"), 4);
    }

    [Fact]
    public void 이웃한_휘는_구간이_겹치면_줄여서_맞닿게_해요()
    {
        var c = ChainCharacter();
        // 둘 다 150 이면 (150+150)/2 = 150 > 관절 사이 100 → 각각 100 으로 줄어요.
        var big = new Dictionary<string, float> { ["hair_t_c_1"] = 150, ["hair_t_c_2"] = 150 };
        var mid = At(c, 50, 150, big); // 두 구간이 맞닿는 곳: 1번 뼈 100%
        Assert.Equal(1f, W(mid, "hair_t_c_1"), 4);
        Assert.True(At(c, 50, 120, big).Length <= 2);
    }

    [Fact]
    public void 체인이_여러_줄이면_가까운_줄을_더_따라가요()
    {
        var c = new ChibiCharacter { CanvasWidth = 400, CanvasHeight = 400 };
        c.Bones.Add(new Bone { Name = "body", Parent = null, PivotX = 100, PivotY = 50 });
        c.Bones.Add(new Bone { Name = "cloth_s_l_1", Parent = "body", PivotX = 50, PivotY = 100, Tip = (50, 200) });
        c.Bones.Add(new Bone { Name = "cloth_s_r_1", Parent = "body", PivotX = 150, PivotY = 100, Tip = (150, 200) });
        string[][] chains = [["cloth_s_l_1"], ["cloth_s_r_1"]];
        var ws = MeshAuthoring.ComputeWeights(c, [60, 180, 100, 180, 140, 180], "body", chains, NoOverride);
        Assert.True(W(ws[0], "cloth_s_l_1") > 0.9f);
        Assert.Equal(W(ws[1], "cloth_s_l_1"), W(ws[1], "cloth_s_r_1"), 4);  // 한가운데는 반반
        Assert.True(W(ws[2], "cloth_s_r_1") > 0.9f);
        foreach (var w in ws) Assert.Equal(1f, w.Sum(x => x.Weight), 4);
    }

    private static ChibiCharacter MeshCharacter()
    {
        var c = ChainCharacter();
        var strip = TestArt.Region("strip", "head", 40, 60, 20, 240, SKColors.Lime);
        c.Attachments["strip"] = strip;
        c.Slots.Add(new Slot { Name = "strip", Attachment = "strip" });
        MeshAuthoring.MakeMesh(c, "strip", "head", OneChain, 20);
        c.Validate();
        return c;
    }

    [Fact]
    public void 메시로_만들어도_기본_자세는_그대로고_뼈를_돌리면_아래만_휘어요()
    {
        var c = MeshCharacter();
        Assert.Equal(Attachment.Mesh, c.Attachments["strip"].Type);
        using var setup = ChibiRenderer.RenderToBitmap(c, ChibiPose.Setup(c), 400, 400);
        Assert.Equal(SKColors.Lime, setup.GetPixel(40, 60));
        Assert.Equal(SKColors.Lime, setup.GetPixel(59, 299));
        Assert.Equal(0, setup.GetPixel(60, 100).Alpha);

        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("hair_t_c_2")].Rotate = -90; // 아래 마디를 오른쪽으로
        using var bent = ChibiRenderer.RenderToBitmap(c, pose, 400, 400);
        Assert.Equal(SKColors.Lime, bent.GetPixel(50, 80));     // 위는 제자리
        Assert.Equal(SKColors.Lime, bent.GetPixel(50, 150));
        Assert.Equal(0, bent.GetPixel(50, 280).Alpha);          // 아래는 떠났고
        Assert.Equal(SKColors.Lime, bent.GetPixel(120, 200));   // 오른쪽으로 뻗어요
    }

    [Fact]
    public void 뼈를_옮기고_다시_계산하면_가중치가_따라와요()
    {
        var c = MeshCharacter();
        var a = c.Attachments["strip"];
        int i = Enumerable.Range(0, a.Vertices.Length / 2).First(k => a.Vertices[k * 2] == 40 && a.Vertices[k * 2 + 1] == 160);
        Assert.Equal(1f, W(a.Weights[i], "hair_t_c_1"), 4);     // 관절 2 (200) − 30 보다 위

        c.Bones[c.BoneIndex("hair_t_c_2")].PivotY = 160;        // 관절 2 를 위로
        c.Bones[c.BoneIndex("hair_t_c_1")].Tip = (50, 160);
        MeshAuthoring.RecomputeWeights(c, "strip");
        Assert.Equal(0.5f, W(a.Weights[i], "hair_t_c_2"), 4);   // 이제 관절 한가운데
        Assert.Contains("strip", MeshAuthoring.MeshesUsingBone(c, "hair_t_c_2"));
    }

    [Fact]
    public void 메시를_저장하고_다시_읽어도_같아요()
    {
        var c = MeshCharacter();
        string json = CharacterIO.ToJson(c);
        var again = CharacterIO.Parse(json);
        Assert.Equal(json, CharacterIO.ToJson(again));
        var gen = MeshAuthoring.ReadGen(again.Attachments["strip"]);
        Assert.Equal(20f, gen.Spacing);
        Assert.Equal("head", gen.Parent);
    }

    [Fact]
    public void 조각으로_되돌릴_수_있어요()
    {
        var c = MeshCharacter();
        MeshAuthoring.MakeRegion(c, "strip", "head");
        var a = c.Attachments["strip"];
        Assert.Equal(Attachment.Region, a.Type);
        Assert.Empty(a.Vertices);
        Assert.Null(a.Gen);
        c.Validate();
    }
}
