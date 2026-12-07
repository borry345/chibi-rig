namespace ChibiRig.Tests;

public class AnimationTests
{
    private const string Wave = """
    {
      "format": "chibi-rig-animation", "version": 1,
      "name": "wave", "duration": 2.0, "loop": true,
      "commonOff": ["blink"],
      "tracks": [
        {"type": "bone", "bone": "arm", "prop": "rotate",
         "keys": [{"t": 0, "v": 0}, {"t": 1.0, "v": -80, "curve": "smooth"}, {"t": 2.0, "v": 0}]},
        {"type": "bone", "bone": "body", "prop": "translate", "keys": [{"t": 0.5, "v": [4, -2], "curve": "step"}, {"t": 1.5, "v": [8, 6]}]},
        {"type": "bone", "bone": "body", "prop": "scale", "keys": [{"t": 0, "v": [1, 1], "curve": [0.42, 0, 0.58, 1]}, {"t": 2, "v": [2, 3]}]},
        {"type": "swap", "swap": "hand", "keys": [{"t": 0.5, "v": "open"}, {"t": 1.5, "v": "fist"}]},
        {"type": "sheet", "image": "x.png", "keys": []}
      ]
    }
    """;

    private static void Near(float expected, float actual) => Assert.Equal(expected, actual, 4);

    [Fact]
    public void 곡선마다_식이_맞아요()
    {
        Near(0.25f, Curve.Linear.Apply(0.25f));
        Near(0f, Curve.Step.Apply(0.99f));
        Near(0.15625f, Curve.Smooth.Apply(0.25f));              // u²(3 − 2u)
        var linearBezier = new Curve(CurveKind.Bezier, 0.25f, 0.25f, 0.75f, 0.75f);
        Near(0.3f, linearBezier.Apply(0.3f));                   // 대각선 베지어 = 직선
        var easeInOut = new Curve(CurveKind.Bezier, 0.42f, 0, 0.58f, 1);
        Near(0.5f, easeInOut.Apply(0.5f));                      // 대칭이라 가운데는 반
        Assert.True(easeInOut.Apply(0.2f) < 0.2f);              // 천천히 시작
    }

    [Fact]
    public void 키_사이는_곡선으로_키_밖은_그_키의_값이에요()
    {
        var a = ChibiAnimation.Parse(Wave);
        var rot = a.FindBoneTrack("arm", BoneProp.Rotate)!;
        Near(-40, rot.Sample(0.5f).X);                          // 직선
        Near(-80, rot.Sample(1.0f).X);
        Near(-80 + 80 * 0.15625f, rot.Sample(1.25f).X);         // smooth 는 1.0 키의 곡선
        Near(0, rot.Sample(5).X);

        var move = a.FindBoneTrack("body", BoneProp.Translate)!;
        Assert.Equal((4f, -2f), move.Sample(0));                // 첫 키 앞
        Assert.Equal((4f, -2f), move.Sample(1.49f));            // step: 다음 키 전까지 앞 값
        Assert.Equal((8f, 6f), move.Sample(1.5f));
    }

    [Fact]
    public void 바꿔_끼우기는_계단식이에요()
    {
        var swap = ChibiAnimation.Parse(Wave).FindSwapTrack("hand")!;
        Assert.Equal("open", swap.Sample(0));                   // 첫 키 앞은 첫 키의 값
        Assert.Equal("open", swap.Sample(1.49f));
        Assert.Equal("fist", swap.Sample(1.5f));
    }

    [Fact]
    public void 반복이면_되감고_아니면_끝에서_멈춰요()
    {
        var a = ChibiAnimation.Parse(Wave);
        Near(0.5f, a.LocalTime(2.5));
        Near(0f, a.LocalTime(2.0));
        a.Loop = false;
        Near(2f, a.LocalTime(2.5));
        Near(1.2f, a.LocalTime(1.2));
    }

    [Fact]
    public void 모르는_트랙은_건너뛰지만_저장할_때_남겨요()
    {
        var a = ChibiAnimation.Parse(Wave);
        Assert.Single(a.Warnings);
        Assert.Contains("sheet", a.Warnings[0]);
        Assert.Equal(["blink"], a.CommonOff);

        string json = a.ToJson();
        Assert.Contains("\"sheet\"", json);
        Assert.Contains("x.png", json);
        Assert.Equal(json, ChibiAnimation.Parse(json).ToJson()); // 저장 → 읽기 → 같은 내용
    }
}
