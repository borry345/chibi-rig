using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using ChibiRig.Authoring;

namespace ChibiRig.Editor;

/// <summary>탭 하나의 내용. Id 는 배치를 저장할 때 쓰는 이름, Title 은 탭에 적히는 글자.</summary>
public sealed class DockItem : ContentControl
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";

    public DockItem()
    {
        // 글쇠(단축키)가 이 틀에 걸리지 않게
        Focusable = false;
        IsTabStop = false;
    }
}

/// <summary>
/// 옆 패널: 위 칸·아래 칸에 탭이 있고, 탭을 끌어 순서를 바꾸거나 다른 칸으로 옮겨요. 칸 사이 경계는 끌어서 조절해요.
/// 패널 전체를 왼쪽·오른쪽으로 보내는 단추가 있어요(실제로 옮기는 것은 바깥 화면). (DESIGN.md 12.11)
/// </summary>
[ContentProperty(nameof(Items))]
public sealed class DockArea : Grid
{
    public List<DockItem> Items { get; } = [];
    public DockLayout Layout { get; private set; } = new();

    /// <summary>"패널을 반대쪽으로" 단추를 눌렀어요.</summary>
    public event Action? SideToggleRequested;

    /// <summary>탭 배치를 다시 그렸어요(보이는 탭이 바뀌었을 수 있어요).</summary>
    public event Action? Applied;

    /// <summary>그 탭이 지금 보이는 탭인지.</summary>
    public bool IsActive(string id) => Layout.ActiveTop == id || Layout.ActiveBottom == id;

    private readonly Border[] _hosts = new Border[2];
    private readonly WrapPanel[] _strips = new WrapPanel[2];
    private readonly DockPanel[] _groups = new DockPanel[2];
    private readonly Button[] _sideButtons = new Button[2];
    private readonly GridSplitter _splitter = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };
    private readonly Rectangle _marker = new() { Visibility = Visibility.Collapsed };
    private bool _built;

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        Build();
    }

    private void Build()
    {
        if (_built) return;
        _built = true;
        Background = Res("Panel");
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
        RowDefinitions.Add(new RowDefinition());
        for (int g = 0; g < 2; g++)
        {
            var strip = new WrapPanel();
            var side = new Button { Content = "⇄", Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(4, 3, 4, 3), VerticalAlignment = VerticalAlignment.Top };
            side.Click += (_, _) => SideToggleRequested?.Invoke();
            DockPanel.SetDock(side, Dock.Right);
            var bar = new DockPanel { Background = Res("Bg") };
            bar.Children.Add(side);
            bar.Children.Add(strip);
            DockPanel.SetDock(bar, Dock.Top);
            var host = new Border();
            var group = new DockPanel();
            group.Children.Add(bar);
            group.Children.Add(host);
            SetRow(group, g * 2);
            Children.Add(group);
            (_strips[g], _hosts[g], _groups[g], _sideButtons[g]) = (strip, host, group, side);
        }
        SetRow(_splitter, 1);
        Children.Add(_splitter);
        SetRowSpan(_overlay, 3);
        _marker.Fill = Res("Accent");
        _overlay.Children.Add(_marker);
        Children.Add(_overlay);
        Layout = DockLayout.Default(Items.Select(i => i.Id).ToList());
        Apply();
    }

    /// <summary>배치를 바꿔요(저장해 둔 것을 읽었을 때 등). 모르는 탭은 빼고 빠진 탭은 채워요.</summary>
    public void SetLayout(DockLayout layout)
    {
        Build();
        layout.Normalize(Items.Select(i => i.Id).ToList());
        Layout = layout;
        Apply();
    }

    /// <summary>지금 화면의 크기(칸 높이 비율)까지 담은 배치.</summary>
    public DockLayout Capture()
    {
        double a = _groups[0].ActualHeight, b = _groups[1].ActualHeight;
        if (Layout.Top.Count > 0 && Layout.Bottom.Count > 0 && a + b > 1) Layout.Split = Math.Clamp(a / (a + b), 0.15, 0.85);
        return Layout;
    }

    public void Activate(string id)
    {
        Layout.Activate(id);
        Apply();
    }

    public void Move(string id, bool toTop, int index = int.MaxValue)
    {
        Capture();
        Layout.Move(id, toTop, index);
        Apply();
    }

    private List<string> Ids(int g) => g == 0 ? Layout.Top : Layout.Bottom;

    private void Apply()
    {
        foreach (var host in _hosts) host.Child = null;
        bool both = Layout.Top.Count > 0 && Layout.Bottom.Count > 0;
        for (int g = 0; g < 2; g++)
        {
            var ids = Ids(g);
            string? active = g == 0 ? Layout.ActiveTop : Layout.ActiveBottom;
            _strips[g].Children.Clear();
            foreach (string id in ids)
            {
                var item = Items.First(i => i.Id == id);
                bool on = id == active;
                var tab = new Border
                {
                    Tag = id,
                    Padding = new Thickness(11, 5, 11, 6),
                    Background = on ? Res("Panel") : Brushes.Transparent,
                    BorderBrush = on ? Res("Accent") : Brushes.Transparent,
                    BorderThickness = new Thickness(0, 2, 0, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = "누르면 이 탭이 보여요. 끌면 순서를 바꾸거나 위·아래 칸으로 옮겨요",
                    Child = new TextBlock { Text = item.Title, Foreground = on ? Res("Text") : Res("TextDim"), FontWeight = on ? FontWeights.Bold : FontWeights.Normal },
                };
                tab.MouseLeftButtonDown += OnTabDown;
                tab.MouseMove += OnTabMove;
                tab.MouseLeftButtonUp += OnTabUp;
                tab.LostMouseCapture += (_, _) => EndDrag();
                _strips[g].Children.Add(tab);
            }
            _groups[g].Visibility = ids.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (active != null) _hosts[g].Child = Items.First(i => i.Id == active);
            double share = g == 0 ? Layout.Split : 1 - Layout.Split;
            RowDefinitions[g * 2].Height = ids.Count == 0 ? new GridLength(0) : new GridLength(both ? share : 1, GridUnitType.Star);
            RowDefinitions[g * 2].MinHeight = ids.Count == 0 ? 0 : 70;
            // 옮기기 단추는 맨 위에 보이는 칸에만
            _sideButtons[g].Visibility = (g == 0) == (Layout.Top.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
            _sideButtons[g].ToolTip = Layout.Left ? "이 패널을 오른쪽으로 옮기기" : "이 패널을 왼쪽으로 옮기기";
        }
        _splitter.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
        RowDefinitions[1].Height = new GridLength(both ? 5 : 0);
        Applied?.Invoke();
    }

    // ───────────────────────── 탭 끌기 ─────────────────────────

    private string? _dragId;
    private Point _dragStart;
    private bool _dragging;
    private (bool Top, int Index)? _drop;

    private void OnTabDown(object sender, MouseButtonEventArgs e)
    {
        var tab = (Border)sender;
        string id = (string)tab.Tag;
        _dragStart = e.GetPosition(this);
        Layout.Activate(id);
        Apply();
        // Apply 가 탭을 다시 만들었으니 새 탭을 잡아요
        var fresh = _strips.SelectMany(s => s.Children.OfType<Border>()).First(b => (string)b.Tag == id);
        _dragId = id;
        _dragging = false;
        fresh.CaptureMouse();
        e.Handled = true;
    }

    private void OnTabMove(object sender, MouseEventArgs e)
    {
        if (_dragId == null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this);
        if (!_dragging && Math.Abs(p.X - _dragStart.X) + Math.Abs(p.Y - _dragStart.Y) < 8) return;
        _dragging = true;
        _drop = DropAt(p, out var mark);
        _marker.Visibility = _drop != null ? Visibility.Visible : Visibility.Collapsed;
        if (_drop == null) return;
        Canvas.SetLeft(_marker, mark.X);
        Canvas.SetTop(_marker, mark.Y);
        _marker.Width = mark.Width;
        _marker.Height = mark.Height;
        _marker.Opacity = mark.Width <= 3 ? 1 : 0.28;
    }

    private void OnTabUp(object sender, MouseButtonEventArgs e)
    {
        string? id = _dragId;
        var drop = _dragging ? _drop : null;
        ((UIElement)sender).ReleaseMouseCapture();
        EndDrag();
        if (id != null && drop is { } d) Move(id, d.Top, d.Index);
    }

    private void EndDrag()
    {
        _dragId = null;
        _dragging = false;
        _drop = null;
        _marker.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// 마우스 자리에 놓으면 어디로 가나. 탭 줄 위면 그 자리에 끼우고(세로 줄 표시), 그 밖이면 패널의 위 절반 = 위 칸, 아래 절반 = 아래 칸(넓게 표시).
    /// </summary>
    private (bool Top, int Index)? DropAt(Point p, out Rect mark)
    {
        mark = default;
        if (p.X < -40 || p.X > ActualWidth + 40 || p.Y < -40 || p.Y > ActualHeight + 40) return null;
        for (int g = 0; g < 2; g++)
        {
            var strip = _strips[g];
            if (strip.Children.Count == 0 || !strip.IsVisible) continue;
            var origin = strip.TranslatePoint(new Point(0, 0), this);
            if (p.Y < origin.Y || p.Y > origin.Y + strip.ActualHeight) continue;
            int index = strip.Children.Count;
            Rect last = default;
            for (int i = 0; i < strip.Children.Count; i++)
            {
                var tab = (FrameworkElement)strip.Children[i];
                var o = tab.TranslatePoint(new Point(0, 0), this);
                var r = new Rect(o.X, o.Y, tab.ActualWidth, tab.ActualHeight);
                last = r;
                if (p.Y >= r.Top && p.Y <= r.Bottom && p.X < r.Left + r.Width / 2)
                {
                    index = i;
                    mark = new Rect(Math.Max(0, r.Left - 1), r.Top, 3, r.Height);
                    return (g == 0, index);
                }
            }
            mark = new Rect(last.Right - 1, last.Top, 3, last.Height);
            return (g == 0, index);
        }
        bool top = p.Y < ActualHeight / 2;
        mark = new Rect(0, top ? 0 : ActualHeight / 2, ActualWidth, ActualHeight / 2);
        return (top, int.MaxValue);
    }
}
