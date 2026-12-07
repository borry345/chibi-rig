using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ChibiRig.Authoring;

namespace ChibiRig.Editor;

/// <summary>
/// 타임라인(도프시트): 맨 위 "전체" 행 + 키가 있는 뼈·묶음 행, 열 = 시간.
/// 눈금 = 시각 이동, 키 누르기·Ctrl+누르기·네모 = 고르기, 고른 키 끌기 = 같이 옮기기, Ctrl+휠 = 가로 확대. (DESIGN.md 12.10)
/// 이름 칸과 눈금 줄은 스크롤해도 제자리에 있어요.
/// </summary>
public sealed class TimelineControl : FrameworkElement
{
    public const double LabelWidth = 190, RulerHeight = 24, RowHeight = 22, LeftPad = 12, RightPad = 24;

    public EditorSession? Session;
    public double ScrollX, ScrollY;

    /// <summary>내용 크기나 보이는 크기가 바뀜(스크롤 막대를 맞추라는 신호).</summary>
    public event Action? ExtentChanged;

    private double _zoom = 1;
    private enum Drag { None, Scrub, Move, Box, Row }
    private int _rowFrom = -1, _rowTo = -1;
    private Drag _drag;
    private Point _downAt, _boxTo;
    private float _moveFrom;
    private double _moveDelta;
    private bool _moved, _boxAdd;

    private static readonly Typeface Face = new("Malgun Gothic");
    private static readonly Brush Back = B(0x1F, 0x20, 0x26), RowA = B(0x25, 0x26, 0x2D), RowB = B(0x2A, 0x2B, 0x33), RowBone = B(0x33, 0x3D, 0x50);
    private static readonly Brush RulerBack = B(0x30, 0x32, 0x3B), LabelBack = B(0x25, 0x26, 0x2D), Text = B(0xDA, 0xDC, 0xE3), Dim = B(0x92, 0x97, 0xA4);
    private static readonly Brush KeyFill = B(0x6F, 0xA8, 0xF0), SwapFill = B(0x58, 0xC8, 0x8A), SummaryFill = B(0xB8, 0xBC, 0xC8), OrderFill = B(0xC9, 0x8A, 0xE8), KeySelected = B(0xFF, 0xB0, 0x30);
    private static readonly Brush BoxFill = new SolidColorBrush(Color.FromArgb(50, 0x3D, 0x7F, 0xD9));
    private static readonly Pen Grid = P(0x3A, 0x3C, 0x47, 1), GridMinor = P(0x4A, 0x4D, 0x58, 1), Head = P(0xF0, 0x50, 0x50, 1.5), KeyEdge = P(0x15, 0x16, 0x1A, 1);
    private static readonly Pen BoxPen = P(0x3D, 0x7F, 0xD9, 1), Split = P(0x15, 0x16, 0x1A, 1);

    private static Brush B(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen P(byte r, byte g, byte b, double w)
    {
        var p = new Pen(B(r, g, b), w);
        p.Freeze();
        return p;
    }

    private ChibiAnimation? Animation => Session?.Animation;
    private double Duration => Animation is { Duration: > 0 } a ? a.Duration : 1;
    private double ViewWidth => Math.Max(1, ActualWidth - LabelWidth);
    private double ViewHeight => Math.Max(1, ActualHeight - RulerHeight);
    private double PixelsPerSecond => Math.Max(1, ViewWidth - LeftPad - RightPad) / Duration * _zoom;

    public double ExtentWidth => LeftPad + Duration * PixelsPerSecond + RightPad;
    public double ExtentHeight => ((Session?.Rows().Count ?? 0) + 1) * RowHeight;
    public double ViewportWidth => ViewWidth;
    public double ViewportHeight => ViewHeight;

    private double X(double t) => LabelWidth + LeftPad + t * PixelsPerSecond - ScrollX;
    private double TimeAt(double x) => Math.Clamp((x - LabelWidth - LeftPad + ScrollX) / PixelsPerSecond, 0, Duration);
    private static double Snap(double t) => Math.Round(t / EditorSession.TimeStep) * EditorSession.TimeStep;
    private double RowY(int row) => RulerHeight + row * RowHeight - ScrollY;

    private void ClampScroll()
    {
        ScrollX = Math.Clamp(ScrollX, 0, Math.Max(0, ExtentWidth - ViewWidth));
        ScrollY = Math.Clamp(ScrollY, 0, Math.Max(0, ExtentHeight - ViewHeight));
    }

    /// <summary>동작·행이 바뀌었을 때 불러요.</summary>
    public void Refresh()
    {
        ClampScroll();
        ExtentChanged?.Invoke();
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Refresh();
    }

    public static string RowLabel(TrackRef t) =>
        t.Order != null ? $"그리는 순서 · {t.Order}" : t.Swap != null ? $"그림 바꾸기 · {t.Swap}" : $"{t.Bone} · {PropLabel(t.Prop)}";

    public static string PropLabel(BoneProp p) => p switch
    {
        BoneProp.Rotate => "회전",
        BoneProp.Translate => "이동",
        _ => "크기",
    };

    private FormattedText Label(string s, Brush brush, double size = 12) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static void Diamond(DrawingContext dc, Brush fill, double x, double cy, double r = 6)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(x, cy - r - 1), true, true);
            ctx.LineTo(new Point(x + r, cy), true, false);
            ctx.LineTo(new Point(x, cy + r + 1), true, false);
            ctx.LineTo(new Point(x - r, cy), true, false);
        }
        dc.DrawGeometry(fill, KeyEdge, g);
    }

    private List<float> SummaryTimes(List<TrackRef> rows)
    {
        var a = Animation;
        if (a == null) return [];
        return rows.SelectMany(r => EditorSession.KeyTimes(r.Find(a))).Select(t => MathF.Round(t, 3)).Distinct().Order().ToList();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Back, null, new Rect(0, 0, w, h));
        var s = Session;
        var a = Animation;
        if (s == null || a == null)
        {
            dc.DrawRectangle(RulerBack, null, new Rect(0, 0, w, RulerHeight));
            dc.DrawText(Label("동작이 없어요. 위의 '새 동작'으로 만들어요.", Dim, 13), new Point(12, RulerHeight + 8));
            return;
        }
        var rows = s.Rows();
        var selected = s.SelectedKeys;
        bool moving = _drag == Drag.Move && _moved;
        double Shown(KeyRef k) => moving && selected.Contains(k) ? Math.Clamp(k.T + _moveDelta, 0, Duration) : k.T;

        // ── 행 바탕 (이름 칸까지) ──
        dc.PushClip(new RectangleGeometry(new Rect(0, RulerHeight, w, Math.Max(0, h - RulerHeight))));
        for (int r = 0; r <= rows.Count; r++)
        {
            double y = RowY(r);
            if (y + RowHeight < RulerHeight || y > h) continue;
            bool bone = r > 0 && (rows[r - 1].Bone != null ? rows[r - 1].Bone == s.Bone : rows[r - 1].Order != null && rows[r - 1].Order == s.Slot);
            dc.DrawRectangle(bone ? RowBone : r % 2 == 0 ? RowA : RowB, null, new Rect(0, y, w, RowHeight));
        }
        dc.Pop();

        // ── 키 영역 ──
        dc.PushClip(new RectangleGeometry(new Rect(LabelWidth, 0, Math.Max(0, w - LabelWidth), h)));
        dc.DrawRectangle(RulerBack, null, new Rect(LabelWidth, 0, w - LabelWidth, RulerHeight));
        // 눈금: 숫자 사이가 60px 이상 되게 간격을 골라요
        double pps = PixelsPerSecond;
        double major = new[] { 0.1, 0.25, 0.5, 1, 2, 5, 10 }.FirstOrDefault(v => v * pps >= 60, 20);
        double minor = major / 5;
        for (int i = 0; i * minor <= Duration + 1e-6; i++)
        {
            double t = i * minor, x = Math.Round(X(t)) + 0.5;
            if (x < LabelWidth - 1 || x > w + 1) continue;
            bool isMajor = i % 5 == 0;
            dc.DrawLine(isMajor ? GridMinor : Grid, new Point(x, isMajor ? 0 : RulerHeight - 6), new Point(x, isMajor ? h : RulerHeight));
            if (isMajor) dc.DrawText(Label(t.ToString("0.##", CultureInfo.InvariantCulture), Text, 11), new Point(x + 4, 4));
        }
        dc.PushClip(new RectangleGeometry(new Rect(LabelWidth, RulerHeight, Math.Max(0, w - LabelWidth), Math.Max(0, h - RulerHeight))));
        // "전체" 행
        double cy0 = RowY(0) + RowHeight / 2;
        foreach (float t in SummaryTimes(rows))
        {
            bool all = rows.Any(r => selected.Contains(new KeyRef(r, t)));
            double shown = moving && all ? Math.Clamp(t + _moveDelta, 0, Duration) : t;
            Diamond(dc, all ? KeySelected : SummaryFill, X(shown), cy0, 5);
        }
        for (int r = 0; r < rows.Count; r++)
        {
            double cy = RowY(r + 1) + RowHeight / 2;
            if (cy < RulerHeight - RowHeight || cy > h + RowHeight) continue;
            foreach (float kt in EditorSession.KeyTimes(rows[r].Find(a)))
            {
                var key = new KeyRef(rows[r], kt);
                Diamond(dc, selected.Contains(key) ? KeySelected : rows[r].Order != null ? OrderFill : rows[r].Swap != null ? SwapFill : KeyFill, X(Shown(key)), cy);
            }
        }
        if (_drag == Drag.Box && _moved) dc.DrawRectangle(BoxFill, BoxPen, new Rect(_downAt, _boxTo));
        dc.Pop();
        // 재생 머리
        double hx = X(Math.Min(s.Time, Duration));
        dc.DrawLine(Head, new Point(hx, 0), new Point(hx, h));
        dc.DrawRectangle(Head.Brush, null, new Rect(hx - 5, 0, 10, 9));
        dc.Pop();

        // ── 이름 칸 ──
        dc.DrawRectangle(RulerBack, null, new Rect(0, 0, LabelWidth, RulerHeight));
        dc.DrawText(Label("0.05초 단위", Dim, 11), new Point(8, 4));
        dc.PushClip(new RectangleGeometry(new Rect(0, RulerHeight, LabelWidth, Math.Max(0, h - RulerHeight))));
        for (int r = 0; r <= rows.Count; r++)
        {
            double y = RowY(r);
            if (y + RowHeight < RulerHeight || y > h) continue;
            var label = Label(r == 0 ? "전체" : RowLabel(rows[r - 1]), r == 0 ? Dim : Text);
            label.MaxTextWidth = LabelWidth - 14;
            label.MaxLineCount = 1;
            label.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(label, new Point(8, y + (RowHeight - label.Height) / 2));
        }
        if (_drag == Drag.Row && _moved && _rowTo >= 0)
        {
            double ly = Math.Round(RowY(_rowTo + 1)) + 0.5;
            dc.DrawLine(Head, new Point(0, ly), new Point(LabelWidth, ly));
        }
        dc.Pop();
        dc.DrawLine(Split, new Point(LabelWidth - 0.5, 0), new Point(LabelWidth - 0.5, h));
        if (rows.Count == 0)
            dc.DrawText(Label("키가 없어요. 뼈를 고르고 캔버스에서 끌거나 값 옆의 ◆ 를 눌러요.", Dim, 13), new Point(LabelWidth + 14, RulerHeight + RowHeight + 6));
    }

    /// <summary>그 자리의 키들(전체 행이면 그 시각의 키 모두).</summary>
    private List<KeyRef> HitKeys(Point p)
    {
        var a = Animation;
        if (a == null || p.Y < RulerHeight || p.X < LabelWidth) return [];
        var rows = Session!.Rows();
        int r = (int)((p.Y - RulerHeight + ScrollY) / RowHeight);
        if (r < 0 || r > rows.Count) return [];
        if (r == 0)
        {
            foreach (float t in SummaryTimes(rows))
                if (Math.Abs(X(t) - p.X) <= 7)
                    return rows.SelectMany(row => EditorSession.KeyTimes(row.Find(a)).Where(k => Math.Abs(k - t) < 1e-3).Select(k => new KeyRef(row, k))).ToList();
            return [];
        }
        foreach (float kt in EditorSession.KeyTimes(rows[r - 1].Find(a)))
            if (Math.Abs(X(kt) - p.X) <= 7) return [new KeyRef(rows[r - 1], kt)];
        return [];
    }

    /// <summary>그 높이의 행 번호(0 = 첫 트랙 행). "전체" 행이나 행 밖이면 -1.</summary>
    private int RowAt(double y)
    {
        if (y < RulerHeight) return -1;
        int r = (int)((y - RulerHeight + ScrollY) / RowHeight) - 1;
        return r >= 0 && r < (Session?.Rows().Count ?? 0) ? r : -1;
    }

    private static bool Ctrl => (Keyboard.Modifiers & ModifierKeys.Control) != 0;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var s = Session;
        if (s == null || Animation == null) return;
        var p = e.GetPosition(this);
        _downAt = _boxTo = p;
        _moved = false;
        _drag = Drag.None;
        if (p.X < LabelWidth - 4 && RowAt(p.Y) is >= 0 and var labelRow)
        {
            // 이름 칸: 누르면 그 행의 뼈를 고르고, 끌면 행 순서를 바꿔요.
            _drag = Drag.Row;
            _rowFrom = _rowTo = labelRow;
            s.SelectRow(s.Rows()[labelRow]);
        }
        else if (e.ClickCount == 2 && p.X >= LabelWidth && HitKeys(p).Count == 0 && RowAt(p.Y) is >= 0 and var keyRow)
        {
            // 빈 자리 더블클릭 = 그 행의 그 시각에 키 넣기
            s.AddKeyAt(s.Rows()[keyRow], Snap(TimeAt(p.X)));
        }
        else if (p.X >= LabelWidth - 4 && p.Y < RulerHeight)
        {
            _drag = Drag.Scrub;
            s.Scrub(Snap(TimeAt(p.X)));
        }
        else if (p.X >= LabelWidth && HitKeys(p) is { Count: > 0 } hit)
        {
            bool already = hit.All(s.SelectedKeys.Contains);
            if (Ctrl)
            {
                if (hit.Count == 1) s.SelectKey(hit[0], add: true);
                else s.SelectKeys(hit, add: true);
            }
            else if (!already)
            {
                if (hit.Count == 1) s.SelectKey(hit[0]);
                else s.SelectKeys(hit);
            }
            if (hit.Any(s.SelectedKeys.Contains))
            {
                _drag = Drag.Move;
                _moveFrom = hit[0].T;
                _moveDelta = 0;
            }
        }
        else if (p.X >= LabelWidth)
        {
            _drag = Drag.Box;
            _boxAdd = Ctrl;
        }
        if (_drag != Drag.None) CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag == Drag.None || Session is not { } s) return;
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _downAt.X) + Math.Abs(p.Y - _downAt.Y) > 4) _moved = true;
        switch (_drag)
        {
            case Drag.Scrub:
                s.Scrub(Snap(TimeAt(p.X)));
                break;
            case Drag.Move:
                _moveDelta = Snap(TimeAt(p.X)) - _moveFrom;
                InvalidateVisual();
                break;
            case Drag.Box:
                _boxTo = p;
                InvalidateVisual();
                break;
            case Drag.Row:
                // 끼워 넣을 자리: 행의 위쪽 반이면 그 행 앞, 아래쪽 반이면 그 행 뒤
                _rowTo = Math.Clamp((int)Math.Round((p.Y - RulerHeight + ScrollY) / RowHeight) - 1, 0, s.Rows().Count);
                InvalidateVisual();
                break;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var drag = _drag;
        _drag = Drag.None;
        ReleaseMouseCapture();
        if (Session is not { } s || Animation is not { } a) return;
        if (drag == Drag.Row)
        {
            var rows = s.Rows();
            if (_moved && _rowFrom >= 0 && _rowFrom < rows.Count) s.MoveRow(rows[_rowFrom], _rowTo);
        }
        else if (drag == Drag.Move)
        {
            if (_moved) s.MoveSelectedKeys((float)_moveDelta);
            else s.Scrub(_moveFrom); // 끌지 않고 뗌 = 그 키의 시각으로
        }
        else if (drag == Drag.Box)
        {
            if (!_moved)
            {
                if (!_boxAdd) s.ClearKeys();
            }
            else
            {
                var box = new Rect(_downAt, _boxTo);
                var rows = s.Rows();
                var inside = new List<KeyRef>();
                for (int r = 0; r < rows.Count; r++)
                {
                    double cy = RowY(r + 1) + RowHeight / 2;
                    if (cy < box.Top || cy > box.Bottom) continue;
                    foreach (float kt in EditorSession.KeyTimes(rows[r].Find(a)))
                        if (X(kt) >= box.Left && X(kt) <= box.Right) inside.Add(new KeyRef(rows[r], kt));
                }
                s.SelectKeys(inside, _boxAdd);
            }
        }
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Animation == null) return;
        var p = e.GetPosition(this);
        if (Ctrl)
        {
            double t = TimeAt(p.X);
            _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.25 : 0.8), 1, 40);
            // 마우스 아래의 시각이 제자리에 있게
            ScrollX = LeftPad + t * PixelsPerSecond - (p.X - LabelWidth);
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            ScrollX -= e.Delta / 2.0;
        }
        else
        {
            ScrollY -= e.Delta / 120.0 * RowHeight * 2;
        }
        Refresh();
        e.Handled = true;
    }
}
