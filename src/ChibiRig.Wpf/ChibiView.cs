using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using SkiaSharp;

namespace ChibiRig.Wpf;

/// <summary>
/// 캐릭터를 재생하는 WPF 컨트롤. 앱과 편집기가 같은 재생 라이브러리로 그려요.
/// <code>
/// view.Character = CharacterIO.Load("characters/miku");
/// view.AnimationName = "wave";
/// view.Player!.SetSwap("face", "smile");
/// </code>
/// </summary>
public class ChibiView : SkiaSurface
{
    public static readonly DependencyProperty CharacterProperty = DependencyProperty.Register(
        nameof(Character), typeof(ChibiCharacter), typeof(ChibiView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((ChibiView)d).Rebuild()));

    public static readonly DependencyProperty AnimationNameProperty = DependencyProperty.Register(
        nameof(AnimationName), typeof(string), typeof(ChibiView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((ChibiView)d).ApplyAnimation()));

    public static readonly DependencyProperty FacingRightProperty = DependencyProperty.Register(
        nameof(FacingRight), typeof(bool), typeof(ChibiView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BlinkStyleProperty = DependencyProperty.Register(
        nameof(BlinkStyle), typeof(BlinkStyle), typeof(ChibiView),
        new FrameworkPropertyMetadata(BlinkStyle.LidAndImage, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsPlayingProperty = DependencyProperty.Register(
        nameof(IsPlaying), typeof(bool), typeof(ChibiView), new FrameworkPropertyMetadata(true));

    private readonly Stopwatch _clock = new();
    private TimeSpan _last;
    private bool _hooked;

    public ChibiView()
    {
        Loaded += (_, _) => Hook(true);
        Unloaded += (_, _) => Hook(false);
    }

    public ChibiCharacter? Character
    {
        get => (ChibiCharacter?)GetValue(CharacterProperty);
        set => SetValue(CharacterProperty, value);
    }

    /// <summary>틀 동작 이름. null 이면 기본 자세 + 공통 동작.</summary>
    public string? AnimationName
    {
        get => (string?)GetValue(AnimationNameProperty);
        set => SetValue(AnimationNameProperty, value);
    }

    public bool FacingRight
    {
        get => (bool)GetValue(FacingRightProperty);
        set => SetValue(FacingRightProperty, value);
    }

    /// <summary>눈꺼풀 뼈가 있는 캐릭터가 깜빡이는 방식.</summary>
    public BlinkStyle BlinkStyle
    {
        get => (BlinkStyle)GetValue(BlinkStyleProperty);
        set => SetValue(BlinkStyleProperty, value);
    }

    public bool IsPlaying
    {
        get => (bool)GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    /// <summary>공통 동작 규칙. 처음 값은 라이브러리에 든 기본 규칙.</summary>
    public CommonMotions? Common { get; set; } = CommonMotions.LoadDefault();

    /// <summary>재생기. 표정·손을 직접 바꿔 끼우거나 시각을 옮길 때 써요.</summary>
    public ChibiPlayer? Player { get; private set; }

    private void Rebuild()
    {
        Player = Character == null ? null : new ChibiPlayer(Character, Common);
        ApplyAnimation();
    }

    private void ApplyAnimation()
    {
        if (Player == null) return;
        if (AnimationName is { Length: > 0 } name) Player.Play(name);
        else Player.Stop();
    }

    private void Hook(bool on)
    {
        if (on == _hooked) return;
        _hooked = on;
        if (on)
        {
            _clock.Restart();
            _last = TimeSpan.Zero;
            CompositionTarget.Rendering += OnFrame;
        }
        else
        {
            CompositionTarget.Rendering -= OnFrame;
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed;
        double dt = (now - _last).TotalSeconds;
        _last = now;
        if (Player == null || !IsPlaying) return;
        Player.Update(dt);
        InvalidateVisual();
    }

    /// <summary>지금까지 그린 장 수와 그리는 데 쓴 시간(성능 확인용).</summary>
    public int FrameCount { get; private set; }
    public TimeSpan PaintTime { get; private set; }

    protected override void OnPaint(SKCanvas canvas, float width, float height)
    {
        if (Player == null) return;
        long start = Stopwatch.GetTimestamp();
        try
        {
            Player.FacingRight = FacingRight;
            Player.BlinkStyle = BlinkStyle;
            Player.Draw(canvas, new SKRect(0, 0, width, height));
        }
        finally
        {
            FrameCount++;
            PaintTime += Stopwatch.GetElapsedTime(start);
        }
    }
}
