using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ChibiRig.Authoring;

namespace ChibiRig.Editor;

/// <summary>
/// 트리: 뼈를 부모·자식으로 접고 펴고, 뼈 아래에 그 뼈에 붙은 그림(칸)이 달려요.
/// 줄을 누르면 고르기, 세모는 접기·펴기, 오른쪽의 눈은 편집기에서만 숨기기. (DESIGN.md 12.8)
/// </summary>
public sealed class TreeControl : FrameworkElement
{
    public const double RowHeight = 23, Indent = 14, EyeWidth = 26;

    private sealed record Row(bool IsBone, string Name, int Depth, bool HasChildren, string Label, bool Dim);

    private readonly HashSet<string> _expanded = [];
    private List<Row> _rows = [];
    private EditorSession? _session;
    private string _filter = "";
    private string? _lastShown;

    public EditorSession? Session
    {
        get => _session;
        set
        {
            _session = value;
            _expanded.Clear();
            if (value != null)
            {
                // 처음에는 뿌리 아래 두 단계까지 펴 둬요.
                var depth = new Dictionary<string, int>();
                foreach (var b in value.Character.Bones)
                {
                    depth[b.Name] = b.Parent == null ? 0 : depth[b.Parent] + 1;
                    if (depth[b.Name] < 2) _expanded.Add(b.Name);
                }
            }
            Rebuild();
        }
    }

    public string Filter
    {
        get => _filter;
        set
        {
            _filter = value.Trim();
            Rebuild();
        }
    }

    private static readonly Typeface Face = new("Malgun Gothic");
    private static readonly Brush Text = Frozen(0xDA, 0xDC, 0xE3), Dim = Frozen(0x80, 0x85, 0x92), Back = Frozen(0x25, 0x26, 0x2D);
    private static readonly Brush Selected = Frozen(0x3D, 0x7F, 0xD9), Related = Frozen(0x34, 0x40, 0x55), SlotIcon = Frozen(0xB8, 0xBC, 0xC8);
    private static readonly Pen EyePen = FrozenPen(0xB8, 0xBC, 0xC8, 1.3), EyeOff = FrozenPen(0x5A, 0x5E, 0x6A, 1.3);

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(byte r, byte g, byte b, double w)
    {
        var p = new Pen(Frozen(r, g, b), w);
        p.Freeze();
        return p;
    }

    /// <summary>줄 목록을 다시 만들어요(뼈·그림·고르기·숨기기가 바뀌었을 때).</summary>
    public void Rebuild()
    {
        var rows = new List<Row>();
        if (_session is { } s)
        {
            var c = s.Character;
            var slotsOf = c.Slots.GroupBy(slot => s.BoneOfSlot(slot.Name)).ToDictionary(g => g.Key, g => g.ToList());
            var childrenOf = c.Bones.Where(b => b.Parent != null).GroupBy(b => b.Parent!).ToDictionary(g => g.Key, g => g.ToList());

            // 고른 것이 있는 가지는 저절로 펴요(고르기가 바뀐 때에만).
            string? shown = s.Slot != null ? "slot:" + s.Slot : s.Bone != null ? "bone:" + s.Bone : null;
            if (shown != _lastShown)
            {
                _lastShown = shown;
                string? from = s.Slot != null ? s.BoneOfSlot(s.Slot) : s.Bone != null && c.BoneIndex(s.Bone) >= 0 ? c.Bones[c.BoneIndex(s.Bone)].Parent : null;
                for (string? p = from; p != null; p = c.Bones[c.BoneIndex(p)].Parent) _expanded.Add(p);
            }

            string SlotLabel(Slot slot) =>
                slot.Attachment != null && c.Attachments.TryGetValue(slot.Attachment, out var a) && a.Type == Attachment.Mesh ? slot.Name + "  [메시]" : slot.Name;

            if (_filter.Length > 0)
            {
                foreach (var b in c.Bones)
                    if (b.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase)) rows.Add(new Row(true, b.Name, 0, false, b.Name, false));
                foreach (var slot in c.Slots)
                    if (slot.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase)) rows.Add(new Row(false, slot.Name, 0, false, SlotLabel(slot), slot.Attachment == null));
            }
            else
            {
                void Add(Bone b, int depth)
                {
                    var slots = slotsOf.GetValueOrDefault(b.Name) ?? [];
                    var children = childrenOf.GetValueOrDefault(b.Name) ?? [];
                    rows.Add(new Row(true, b.Name, depth, slots.Count + children.Count > 0, b.Name, false));
                    if (!_expanded.Contains(b.Name)) return;
                    foreach (var slot in slots) rows.Add(new Row(false, slot.Name, depth + 1, false, SlotLabel(slot), slot.Attachment == null));
                    foreach (var child in children) Add(child, depth + 1);
                }
                foreach (var b in c.Bones.Where(b => b.Parent == null)) Add(b, 0);
            }
        }
        _rows = rows;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>고른 줄이 보이게 스크롤해요.</summary>
    public void ShowSelected()
    {
        if (_session is not { } s) return;
        int i = _rows.FindIndex(r => s.Slot != null ? !r.IsBone && r.Name == s.Slot : r.IsBone && r.Name == s.Bone);
        if (i >= 0) BringIntoView(new Rect(0, i * RowHeight, 10, RowHeight));
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 260 : availableSize.Width, Math.Max(1, _rows.Count) * RowHeight + 4);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        dc.DrawRectangle(Back, null, new Rect(0, 0, w, ActualHeight));
        if (_session is not { } s) return;
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_rows.Count == 0)
        {
            dc.DrawText(new FormattedText("찾는 것이 없어요.", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, 12.5, Dim, dip), new Point(10, 4));
            return;
        }
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            double y = i * RowHeight, cy = y + RowHeight / 2;
            bool selected = r.IsBone ? s.Bone == r.Name && s.Slot == null : s.Slot == r.Name;
            bool related = r.IsBone && s.Slot != null && s.Bone == r.Name;
            if (selected) dc.DrawRectangle(Selected, null, new Rect(0, y, w, RowHeight));
            else if (related) dc.DrawRectangle(Related, null, new Rect(0, y, w, RowHeight));

            double x = 8 + r.Depth * Indent;
            if (r.HasChildren)
            {
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    if (_expanded.Contains(r.Name))
                    {
                        ctx.BeginFigure(new Point(x, cy - 2.5), true, true);
                        ctx.LineTo(new Point(x + 8, cy - 2.5), true, false);
                        ctx.LineTo(new Point(x + 4, cy + 3), true, false);
                    }
                    else
                    {
                        ctx.BeginFigure(new Point(x + 1.5, cy - 4), true, true);
                        ctx.LineTo(new Point(x + 7, cy), true, false);
                        ctx.LineTo(new Point(x + 1.5, cy + 4), true, false);
                    }
                }
                dc.DrawGeometry(selected ? Text : Dim, null, g);
            }
            x += 14;
            bool hidden = r.IsBone ? s.HiddenBones.Contains(r.Name) : s.HiddenSlots.Contains(r.Name);
            if (r.IsBone)
            {
                var sk = Overlay.BoneColor(r.Name);
                var color = new SolidColorBrush(Color.FromRgb(sk.Red, sk.Green, sk.Blue));
                dc.DrawEllipse(color, null, new Point(x + 4, cy), 4, 4);
            }
            else
            {
                dc.DrawRectangle(r.Dim ? Dim : SlotIcon, null, new Rect(x, cy - 4, 8, 8));
            }
            x += 14;
            var text = new FormattedText(r.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, 12.5,
                selected ? Brushes.White : r.Dim || hidden ? Dim : Text, dip)
            {
                MaxTextWidth = Math.Max(10, w - x - EyeWidth),
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis,
            };
            dc.DrawText(text, new Point(x, cy - text.Height / 2));

            // 눈
            double ex = w - EyeWidth / 2 - 2;
            var pen = hidden ? EyeOff : EyePen;
            dc.DrawEllipse(null, pen, new Point(ex, cy), 6.5, 4);
            if (hidden) dc.DrawLine(pen, new Point(ex - 6, cy + 5), new Point(ex + 6, cy - 5));
            else dc.DrawEllipse(pen.Brush, null, new Point(ex, cy), 2, 2);
        }
    }

    private int _tipRow = -2;

    /// <summary>줄 위에 마우스를 올리면 그 표시가 무엇인지 알려요.</summary>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        int i = (int)(p.Y / RowHeight);
        bool eye = p.X >= ActualWidth - EyeWidth - 2;
        int key = i < 0 || i >= _rows.Count ? -1 : eye ? i + 100000 : i;
        if (key == _tipRow) return;
        _tipRow = key;
        if (key < 0) ToolTip = null;
        else if (eye) ToolTip = "눈: 편집기에서만 숨겨요(저장 안 됨)";
        else if (_rows[i].IsBone) ToolTip = $"뼈 {_rows[i].Name} · 동그라미 색은 캔버스에 그려진 이 뼈의 색이에요";
        else ToolTip = _rows[i].Dim ? $"그림 칸 {_rows[i].Name} · 평소에는 비어 있어요(표정 등에 따라 그림이 들어와요)" : $"그림 {_rows[i].Name} · 위 뼈에 붙어 같이 움직여요";
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_session is not { } s) return;
        var p = e.GetPosition(this);
        int i = (int)(p.Y / RowHeight);
        if (i < 0 || i >= _rows.Count) return;
        var r = _rows[i];
        double x = 8 + r.Depth * Indent;
        if (p.X >= ActualWidth - EyeWidth - 2)
        {
            if (r.IsBone) s.ToggleBoneHidden(r.Name);
            else s.ToggleSlotHidden(r.Name);
        }
        else if (r.HasChildren && p.X >= x - 4 && p.X < x + 13)
        {
            if (!_expanded.Remove(r.Name)) _expanded.Add(r.Name);
            Rebuild();
        }
        else if (r.IsBone)
        {
            s.SelectBone(r.Name);
        }
        else
        {
            s.SelectSlot(r.Name);
        }
        e.Handled = true;
    }
}
