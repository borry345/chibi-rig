using System.Windows;
using System.Windows.Input;
using ChibiRig.Authoring;
using ChibiRig.Wpf;
using SkiaSharp;

namespace ChibiRig.Editor;

/// <summary>
/// 가운데 캔버스: 재생 라이브러리로 캐릭터를 그리고, 뼈·격자·가중치·도구 손잡이를 겹쳐 그려요.
/// 왼쪽 단추는 캔버스 좌표로 바꿔 <see cref="EditorSession"/> 에 넘기기만 해요. 휠 = 확대, 오른쪽·가운데 끌기 = 화면 이동.
/// </summary>
public sealed class EditorCanvas : SkiaSurface
{
    public EditorSession? Session;
    public bool ShowMesh, ShowWeights, FacingRight;

    private float _zoom = 1, _panX, _panY;
    private bool _autoFit = true, _panning, _pointing;
    private Point _lastMouse;

    public EditorCanvas()
    {
        Focusable = true;
        SizeChanged += (_, _) =>
        {
            if (_autoFit) Fit();
        };
    }

    public void Fit()
    {
        _autoFit = true;
        var c = Session?.Character;
        if (c == null || ActualWidth < 1 || ActualHeight < 1) return;
        _zoom = (float)Math.Min(ActualWidth / c.CanvasWidth, ActualHeight / c.CanvasHeight) * 0.94f;
        _panX = ((float)ActualWidth - c.CanvasWidth * _zoom) / 2;
        _panY = ((float)ActualHeight - c.CanvasHeight * _zoom) / 2;
        InvalidateVisual();
    }

    private SKRect Dest(ChibiCharacter c) => new(_panX, _panY, _panX + c.CanvasWidth * _zoom, _panY + c.CanvasHeight * _zoom);

    protected override void OnPaint(SKCanvas canvas, float width, float height)
    {
        var s = Session;
        if (s == null) return;
        var c = s.Character;
        if (_autoFit && _zoom == 1 && _panX == 0) Fit();
        s.PixelSize = 1 / _zoom;
        var dest = Dest(c);
        var pose = s.DrawPose();

        // 캐릭터 캔버스 영역: 바둑판 바탕
        using (var board = new SKPaint { Color = new SKColor(46, 47, 55) })
        using (var board2 = new SKPaint { Color = new SKColor(52, 53, 62) })
        {
            canvas.Save();
            canvas.ClipRect(dest);
            canvas.DrawRect(dest, board);
            float cell = 32 * _zoom;
            if (cell >= 4)
            {
                for (int j = 0; j * cell < dest.Height; j++)
                    for (int i = j % 2; i * cell < dest.Width; i += 2)
                        canvas.DrawRect(dest.Left + i * cell, dest.Top + j * cell, cell, cell, board2);
            }
            canvas.Restore();
        }

        ChibiRenderer.Draw(canvas, c, pose, dest, FacingRight);

        // 격자·가중치는 고른 그림이 메시면 그것만, 아니면 전부
        string? only = s.Slot != null && s.ShownAttachment(s.Slot) is { } att && c.Attachments[att].Type == Attachment.Mesh ? att : null;
        bool painting = s.Painting && s.PaintTarget != null;
        if ((ShowWeights || painting) && s.Bone != null) Overlay.DrawWeights(canvas, c, pose, dest, s.Bone, FacingRight, only);
        if (ShowMesh || painting) Overlay.DrawMesh(canvas, c, pose, dest, FacingRight, only);
        if (s.ShowBones) Overlay.DrawBones(canvas, c, pose, dest, FacingRight, s.Bone, s.HiddenBones);
        DrawHandles(canvas, s, ChibiRenderer.ViewMatrix(c, dest, FacingRight));
        if (s.Painting && (IsMouseOver || BrushAt != null))
        {
            // 붓: 칠해지는 범위
            var at = BrushAt ?? _lastMouse;
            using var ring = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, Color = SKColors.White };
            using var ringShadow = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.5f, Color = new SKColor(0, 0, 0, 110) };
            canvas.DrawCircle((float)at.X, (float)at.Y, s.BrushRadius * _zoom, ringShadow);
            canvas.DrawCircle((float)at.X, (float)at.Y, s.BrushRadius * _zoom, ring);
        }
    }

    /// <summary>스크린샷용: 붓 동그라미를 그릴 자리(화면 좌표). 평소에는 마우스 자리.</summary>
    public Point? BrushAt;

    private static readonly SKColor AxisXColor = new(235, 80, 80), AxisYColor = new(90, 205, 110), Gold = new(255, 214, 64);

    private static void DrawHandles(SKCanvas canvas, EditorSession s, SKMatrix view)
    {
        if (s.Handles() is not { } h) return;
        var o = view.MapPoint(new SKPoint(h.X, h.Y));
        SKPoint Dir((float X, float Y) v)
        {
            var d = view.MapVector(new SKPoint(v.X, v.Y));
            float len = d.Length;
            return len < 1e-6f ? new SKPoint(1, 0) : new SKPoint(d.X / len, d.Y / len);
        }
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
        using var shadow = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 4, Color = new SKColor(0, 0, 0, 110) };
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };

        if (h.Tool == EditorTool.Rotate)
        {
            double r = h.Angle * Math.PI / 180;
            var d = Dir(((float)Math.Cos(r), (float)Math.Sin(r)));
            var end = new SKPoint(o.X + d.X * EditorSession.RingRadius, o.Y + d.Y * EditorSession.RingRadius);
            canvas.DrawCircle(o, EditorSession.RingRadius, shadow);
            stroke.Color = Gold;
            canvas.DrawCircle(o, EditorSession.RingRadius, stroke);
            canvas.DrawLine(o, end, shadow);
            canvas.DrawLine(o, end, stroke);
            fill.Color = Gold;
            canvas.DrawCircle(end, 4.5f, fill);
            return;
        }

        var dx = Dir(h.AxisX);
        var dy = Dir(h.AxisY);
        void Axis(SKPoint d, SKColor color)
        {
            var end = new SKPoint(o.X + d.X * EditorSession.AxisLength, o.Y + d.Y * EditorSession.AxisLength);
            canvas.DrawLine(o, end, shadow);
            stroke.Color = color;
            canvas.DrawLine(o, end, stroke);
            fill.Color = color;
            if (h.Tool == EditorTool.Translate)
            {
                // 화살촉
                var n = new SKPoint(-d.Y, d.X);
                using var path = new SKPath();
                path.MoveTo(end.X + d.X * 9, end.Y + d.Y * 9);
                path.LineTo(end.X + n.X * 5.5f, end.Y + n.Y * 5.5f);
                path.LineTo(end.X - n.X * 5.5f, end.Y - n.Y * 5.5f);
                path.Close();
                canvas.DrawPath(path, fill);
            }
            else
            {
                float half = EditorSession.HandleSize / 2;
                canvas.DrawRect(end.X - half, end.Y - half, half * 2, half * 2, fill);
            }
        }
        Axis(dx, AxisXColor);
        Axis(dy, AxisYColor);
        fill.Color = Gold;
        canvas.DrawRect(o.X - 4, o.Y - 4, 8, 8, fill);

        if (h.Tip is { } tip)
        {
            var t = view.MapPoint(new SKPoint(tip.X, tip.Y));
            fill.Color = SKColors.White;
            canvas.DrawCircle(t, EditorSession.TipRadius, fill);
            stroke.Color = Gold;
            canvas.DrawCircle(t, EditorSession.TipRadius, stroke);
        }
    }

    private SKPoint ToCanvas(Point p)
    {
        var c = Session!.Character;
        var view = ChibiRenderer.ViewMatrix(c, Dest(c), FacingRight);
        return view.TryInvert(out var inv) ? inv.MapPoint(new SKPoint((float)p.X, (float)p.Y)) : default;
    }

    private static bool Shift => (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        _lastMouse = e.GetPosition(this);
        if (Session == null) return;
        if (e.ChangedButton is MouseButton.Middle or MouseButton.Right)
        {
            _panning = true;
            CaptureMouse();
        }
        else if (e.ChangedButton == MouseButton.Left)
        {
            Session.PixelSize = 1 / _zoom;
            var p = ToCanvas(_lastMouse);
            _pointing = true;
            CaptureMouse();
            Session.PointerDown(p.X, p.Y, Shift);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_panning)
        {
            _autoFit = false;
            _panX += (float)(p.X - _lastMouse.X);
            _panY += (float)(p.Y - _lastMouse.Y);
            InvalidateVisual();
        }
        else if (_pointing && Session != null)
        {
            var q = ToCanvas(p);
            Session.PointerMove(q.X, q.Y, Shift);
        }
        _lastMouse = p;
        if (Session is { Painting: true }) InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (Session is { Painting: true }) InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panning && e.ChangedButton is MouseButton.Middle or MouseButton.Right)
        {
            _panning = false;
            ReleaseMouseCapture();
        }
        else if (_pointing && e.ChangedButton == MouseButton.Left)
        {
            _pointing = false;
            ReleaseMouseCapture();
            if (Session == null) return;
            var q = ToCanvas(e.GetPosition(this));
            Session.PointerUp(q.X, q.Y);
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Session == null) return;
        _autoFit = false;
        var p = e.GetPosition(this);
        float factor = e.Delta > 0 ? 1.15f : 1 / 1.15f;
        float zoom = Math.Clamp(_zoom * factor, 0.1f, 16f);
        factor = zoom / _zoom;
        // 마우스 아래의 점이 제자리에 있게
        _panX = (float)p.X - ((float)p.X - _panX) * factor;
        _panY = (float)p.Y - ((float)p.Y - _panY) * factor;
        _zoom = zoom;
        InvalidateVisual();
    }
}
