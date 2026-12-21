using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ChibiRig.Authoring;
using Microsoft.Win32;

namespace ChibiRig.Editor;

/// <summary>
/// 편집기 화면. 상태와 조작은 <see cref="EditorSession"/>, 파일에 남는 고치기는 <see cref="EditorDocument"/> 가 하고,
/// 여기는 보여 주고 마우스·키를 넘기기만 해요. (DESIGN.md 12장)
/// </summary>
public partial class EditorView : UserControl
{
    public EditorDocument? Doc { get; private set; }
    public EditorSession? Session { get; private set; }
    public event Action<string>? TitleChanged;

    /// <summary>기억해 둔 위치(최근 캐릭터 등). null 이면 기억하지 않아요(검증용 실행). (DESIGN.md 19장)</summary>
    public EditorSettings? Settings { get; set; }
    /// <summary>Settings 를 적어 둘 파일.</summary>
    public string? SettingsFile { get; set; }

    private readonly CommonMotions _common = CommonMotions.LoadDefault();
    private readonly Stopwatch _clock = new();
    private TimeSpan _lastFrame;
    private bool _refreshing;
    private double _timelineHeight = 250;
    private string? _valueSignature, _selectionSignature;
    private readonly List<(BoneProp Prop, int Part, NumBox Box)> _valueBoxes = [];
    private readonly List<(BoneProp Prop, Button Button)> _keyButtons = [];

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Brush KeyNone = Solid(0x4F, 0xC0, 0x6A), KeyKeyed = Solid(0xE8, 0x55, 0x4E), KeyChanged = Solid(0xF5, 0xA6, 0x30);

    private static Brush Solid(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private Brush Res(string key) => (Brush)Application.Current.Resources[key];

    public EditorView()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        Timeline.ExtentChanged += SyncTimeScroll;
        SidePanel.SideToggleRequested += OnSideToggle;
        SidePanel.Applied += BuildOrderTab;   // 그리는 순서 탭은 보일 때만 채워요
        Loaded += (_, _) =>
        {
            _clock.Restart();
            _lastFrame = TimeSpan.Zero;
            CompositionTarget.Rendering += OnFrame;
        };
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
        RefreshPanels();
    }

    // ───────────────────────── 열기·저장 ─────────────────────────

    private BlinkStyle _blinkStyle = BlinkStyle.LidAndImage;

    /// <summary>미리보기의 깜빡임 방식을 바꿔요(스크린샷 모드도 써요).</summary>
    public void SetBlinkStyle(BlinkStyle style)
    {
        _blinkStyle = style;
        if (Session != null) Session.BlinkStyle = style;
        Canvas.InvalidateVisual();
    }

    public void Open(string folder)
    {
        if (Session != null) Session.Changed -= OnSessionChanged;
        Doc = EditorDocument.Open(folder);
        Session = new EditorSession(Doc, _common)
        {
            AutoKey = AutoKeyBox.IsChecked == true,
            ShowCommon = CommonBox.IsChecked == true,
            BlinkStyle = _blinkStyle,
            ShowBones = ShowBonesBox.IsChecked == true,
        };
        Session.Changed += OnSessionChanged;
        Canvas.Session = Session;
        Timeline.Session = Session;
        Tree.Session = Session;
        _valueSignature = _selectionSignature = null;
        MessageText.Text = "";
        RefreshPanels();
        Canvas.Fit();
        var warnings = Doc.Character.Warnings;
        if (warnings.Count > 0) SetMessage("경고: " + string.Join(" / ", warnings));
        if (Settings != null)
        {
            Settings.AddRecent(folder);
            SaveSettings();
        }
    }

    private void SaveSettings()
    {
        if (Settings != null && SettingsFile != null) Settings.Save(SettingsFile);
    }

    /// <summary>폴더 고르기 창이 열릴 자리: 기억해 둔 곳, 없으면 문서 폴더.</summary>
    private static string StartFolder(string? remembered) =>
        remembered ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private void OnRecent(object sender, RoutedEventArgs e)
    {
        RecentList.Children.Clear();
        var folders = Settings?.ExistingRecent() ?? [];
        if (folders.Count == 0)
            RecentList.Children.Add(new TextBlock { Text = "최근에 연 캐릭터가 없어요", Margin = new Thickness(6, 4, 6, 4), Foreground = (Brush)FindResource("TextDim") });
        foreach (string folder in folders)
        {
            var button = new Button
            {
                Content = System.IO.Path.GetFileName(folder) + "   (" + System.IO.Path.GetDirectoryName(folder) + ")",
                ToolTip = folder,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 1, 0, 1),
            };
            button.Click += (_, _) =>
            {
                RecentPopup.IsOpen = false;
                if (ConfirmLeave()) Try(() => Open(folder));
            };
            RecentList.Children.Add(button);
        }
        RecentPopup.IsOpen = true;
    }

    private void OnRecentClosed(object? sender, EventArgs e) => RecentButton.IsChecked = false;

    /// <summary>저장 안 한 것이 있으면 다른 캐릭터를 열기 전에 물어요. 열어도 되면 true.</summary>
    private bool ConfirmLeave()
    {
        if (Doc?.Dirty != true) return true;
        var r = MessageBox.Show(Window.GetWindow(this), "저장하지 않은 내용이 있어요. 저장할까요?", "chibi-rig 편집기",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) Doc.Save();
        return true;
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (AskFolderByFile("열 캐릭터의 character.json 고르기 (그 폴더를 열어요)", "character.json", Settings?.CharacterStart()) is not { } folder) return;
        if (ConfirmLeave()) Try(() => Open(folder));
    }

    /// <summary>
    /// 폴더를 그 안의 파일로 골라요: 폴더 고르기 창은 파일이 안 보여서 찾기 힘들어요 [사용자 2026-12-10].
    /// 모든 파일이 보이고, 어느 파일을 고르든 그 파일이 든 폴더를 돌려줘요. (DESIGN.md 19장)
    /// </summary>
    private static string? AskFolderByFile(string title, string marker, string? start)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = $"모든 파일|*.*|{marker}|{marker}",
            InitialDirectory = StartFolder(start),
            CheckFileExists = true,
        };
        return dialog.ShowDialog() == true ? System.IO.Path.GetDirectoryName(dialog.FileName) : null;
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        if (AskFolderByFile("불러올 final_v2 폴더의 rig.json 고르기", "rig.json", Settings?.ImportStart()) is not { } sourceFolder) return;
        var target = new OpenFolderDialog
        {
            Title = "만들 캐릭터 폴더 고르기 (비어 있는 새 폴더)",
            InitialDirectory = StartFolder(Settings?.CharacterStart()),
        };
        if (target.ShowDialog() != true) return;
        if (!ConfirmLeave()) return;
        Try(() =>
        {
            var result = FinalV2Importer.Import(sourceFolder, target.FolderName);
            if (Settings != null) Settings.LastImportSource = sourceFolder;
            Open(target.FolderName);
            if (result.Warnings.Count > 0) SetMessage("불러옴. 경고: " + string.Join(" / ", result.Warnings));
        });
    }

    private void OnSave(object sender, RoutedEventArgs e) => Try(() => Doc?.Save());
    private void OnUndo(object sender, RoutedEventArgs e) => Try(() => Doc?.Undo());
    private void OnRedo(object sender, RoutedEventArgs e) => Try(() => Doc?.Redo());
    private void OnFit(object sender, RoutedEventArgs e) => Canvas.Fit();

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            SetMessage(ex.Message);
        }
    }

    private void SetMessage(string text) => MessageText.Text = text.Length > 0 ? text + "    " : "";

    // ───────────────────────── 위 막대·도구·보기 ─────────────────────────

    private void OnMode(object sender, RoutedEventArgs e)
    {
        if (_refreshing) return;
        SetMode(AnimateMode.IsChecked == true ? EditorMode.Animate : EditorMode.Setup);
    }

    public void SetMode(EditorMode mode)
    {
        if (Session == null) RefreshPanels();
        else Session.SetMode(mode);
    }

    private void OnTool(object sender, RoutedEventArgs e)
    {
        if (_refreshing || Session == null) return;
        Session.SetTool(TranslateTool.IsChecked == true ? EditorTool.Translate
            : ScaleTool.IsChecked == true ? EditorTool.Scale
            : CreateTool.IsChecked == true ? EditorTool.Create
            : WeightsTool.IsChecked == true ? EditorTool.Weights : EditorTool.Rotate);
    }

    private void OnViewOption(object sender, RoutedEventArgs e) => ApplyViewOptions();

    /// <summary>보기 단추의 상태를 캔버스에 옮겨요(스크린샷 모드도 써요).</summary>
    public void SetView(bool? mesh = null, bool? weights = null, bool? flip = null)
    {
        if (mesh is { } m) ShowMeshBox.IsChecked = m;
        if (weights is { } w) ShowWeightsBox.IsChecked = w;
        if (flip is { } f) FlipBox.IsChecked = f;
        ApplyViewOptions();
    }

    private void ApplyViewOptions()
    {
        Canvas.ShowMesh = ShowMeshBox.IsChecked == true;
        Canvas.ShowWeights = ShowWeightsBox.IsChecked == true;
        Canvas.FacingRight = FlipBox.IsChecked == true;
        if (Session != null)
        {
            Session.ShowBones = ShowBonesBox.IsChecked == true;
            Session.ShowCommon = CommonBox.IsChecked == true;
        }
        Canvas.InvalidateVisual();
    }

    private void OnAutoKey(object sender, RoutedEventArgs e)
    {
        if (Session != null) Session.AutoKey = AutoKeyBox.IsChecked == true;
        UpdateHint();
    }

    private void OnFilter(object sender, TextChangedEventArgs e)
    {
        FilterHint.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Tree.Filter = FilterBox.Text;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool typing = Keyboard.FocusedElement is TextBox;
        bool inList = Keyboard.FocusedElement is ComboBox or ComboBoxItem;
        var s = Session;
        bool handled = true;
        if (ctrl && e.Key == Key.S) Try(() => Doc?.Save());
        else if (typing) handled = false;
        else if (ctrl && e.Key == Key.Z) Try(() => Doc?.Undo());
        else if (ctrl && e.Key == Key.Y) Try(() => Doc?.Redo());
        else if (s == null || inList) handled = false;
        else if (ctrl && e.Key == Key.C) s.CopyKeys();
        else if (ctrl && e.Key == Key.V) Try(s.PasteKeys);
        else if (ctrl && e.Key == Key.Left) s.JumpKey(-1);
        else if (ctrl && e.Key == Key.Right) s.JumpKey(1);
        else if (ctrl) handled = false;
        else
        {
            bool animate = s.Mode == EditorMode.Animate;
            switch (e.Key)
            {
                case Key.D1 or Key.NumPad1: s.SetMode(EditorMode.Setup); break;
                case Key.D2 or Key.NumPad2: s.SetMode(EditorMode.Animate); break;
                case Key.C: s.SetTool(EditorTool.Rotate); break;
                case Key.V: s.SetTool(EditorTool.Translate); break;
                case Key.X: s.SetTool(EditorTool.Scale); break;
                case Key.N: s.SetTool(EditorTool.Create); break;
                case Key.B: s.SetTool(EditorTool.Weights); break;
                case Key.F: Canvas.Fit(); break;
                case Key.Escape:
                    s.ClearKeys();
                    s.ClearSelection();
                    break;
                case Key.K when animate: Try(s.KeySelected); break;
                case Key.Space when animate: s.TogglePlay(); break;
                case Key.Home when animate: s.Scrub(0); break;
                case Key.Left when animate: s.StepTime(-1); break;
                case Key.Right when animate: s.StepTime(1); break;
                case Key.Delete when animate: Try(s.DeleteSelectedKeys); break;
                default: handled = false; break;
            }
        }
        if (handled) e.Handled = true;
    }

    // ───────────────────────── 다시 그리기 ─────────────────────────

    private void OnSessionChanged(SessionChange what)
    {
        if (_refreshing) return;
        var s = Session!;
        Canvas.InvalidateVisual();
        UpdateValues();
        // 재생 중에는 타임라인을 다시 그리기만 해요(행이 늘 수 있는 끌기·고치기 때만 크기를 다시 맞춰요).
        if (s.Playing && (what & SessionChange.Structure) == 0) Timeline.InvalidateVisual();
        else Timeline.Refresh();
        UpdateTimeText();
        if (s.Dragging) return;
        if ((what & (SessionChange.Selection | SessionChange.Structure | SessionChange.Mode)) != 0)
        {
            MessageText.Text = "";
            RefreshPanels();
        }
        else if ((what & SessionChange.Time) != 0 && s.Mode == EditorMode.Animate && !s.Playing)
        {
            BuildProps(); // 지금 시각의 바꿔 끼우기 값·키 상태
        }
    }

    private void RefreshPanels()
    {
        _refreshing = true;
        try
        {
            var s = Session;
            bool animate = s?.Mode == EditorMode.Animate;
            SetupMode.IsChecked = !animate;
            AnimateMode.IsChecked = animate;
            var tool = s?.Tool ?? EditorTool.Rotate;
            RotateTool.IsChecked = tool == EditorTool.Rotate;
            TranslateTool.IsChecked = tool == EditorTool.Translate;
            ScaleTool.IsChecked = tool == EditorTool.Scale;
            CreateTool.IsChecked = tool == EditorTool.Create;
            CreateTool.IsEnabled = !animate;
            WeightsTool.IsChecked = tool == EditorTool.Weights;
            WeightsTool.IsEnabled = !animate;
            RenameAnimButton.IsEnabled = s?.Animation != null;
            DuplicateAnimButton.IsEnabled = s?.Animation != null;
            UndoButton.IsEnabled = Doc?.CanUndo == true;
            RedoButton.IsEnabled = Doc?.CanRedo == true;
            EmptyHint.Visibility = s == null ? Visibility.Visible : Visibility.Collapsed;

            // 타임라인은 애니메이트 모드에서만
            if (animate && TimelinePanel.Visibility != Visibility.Visible)
            {
                TimelineRow.Height = new GridLength(_timelineHeight);
                TimelineRow.MinHeight = 120;
                TimelinePanel.Visibility = TimelineSplitter.Visibility = Visibility.Visible;
            }
            else if (!animate && TimelinePanel.Visibility == Visibility.Visible)
            {
                if (TimelineRow.ActualHeight >= 120) _timelineHeight = TimelineRow.ActualHeight; // 아직 배치 전이면 0 이라 그대로 둬요
                TimelineRow.MinHeight = 0;
                TimelineRow.Height = new GridLength(0);
                TimelinePanel.Visibility = TimelineSplitter.Visibility = Visibility.Collapsed;
            }

            Tree.Rebuild();
            string selection = $"{s?.Bone}|{s?.Slot}";
            if (selection != _selectionSignature)
            {
                _selectionSignature = selection;
                Tree.ShowSelected();
            }
            string values = $"{s?.Mode}|{s?.Bone}|{s?.Animation != null}|{s?.Painting}|{s?.PaintTarget}";
            if (values != _valueSignature || s == null)
            {
                _valueSignature = values;
                BuildValuePanel();
            }
            UpdateValues();
            BuildProps();
            RefreshAnimationBar();
            Timeline.Refresh();
            UpdateTimeText();
            UpdateHint();
            RefreshTitle();
            Canvas.InvalidateVisual();
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void RefreshTitle()
    {
        if (Doc == null)
        {
            TitleText.Text = "";
            TitleChanged?.Invoke("chibi-rig 편집기");
            return;
        }
        var c = Doc.Character;
        int meshes = c.Attachments.Values.Count(a => a.Type == Attachment.Mesh);
        TitleText.Text = $"{c.Name} · 뼈 {c.Bones.Count} · 그림 {c.Slots.Count} · 메시 {meshes} · 동작 {c.Animations.Count}" + (Doc.Dirty ? " · 저장 안 됨" : "");
        TitleChanged?.Invoke($"{c.Name}{(Doc.Dirty ? " *" : "")} - chibi-rig 편집기");
    }

    private void UpdateHint()
    {
        var s = Session;
        const string view = " · 휠 = 확대 · 오른쪽 끌기 = 화면 이동";
        if (s == null) HintText.Text = "캐릭터를 열어요.";
        else if (s.Mode == EditorMode.Setup)
        {
            HintText.Text = s.Tool switch
            {
                EditorTool.Rotate => "회전(시험 자세, 저장 안 됨): 뼈를 누르면 고르고, 캔버스 아무 데서나 끌면 돌아요 · Shift = 15°" + view,
                EditorTool.Translate => "이동: 끌면 고른 뼈의 기준점이 옮겨져요(그림은 제자리). 화살표를 잡으면 한 축만 · 흰 동그라미 = 끝점 · 지금은 기본 자세로 보여요",
                EditorTool.Scale => "크기(시험 자세, 저장 안 됨): 오른쪽·위로 끌면 커져요 · 막대 끝을 잡으면 한 축만" + view,
                EditorTool.Weights => s.PaintTarget == null
                    ? "가중치: 먼저 트리나 캔버스에서 메시 그림([메시])을 골라요. 조각이면 오른쪽 속성에서 '메시로 만들기'"
                    : "가중치: 뼈를 눌러 칠할 뼈를 고르고, 끌어서 칠해요(빨갈수록 그 뼈를 많이 따라가요) · Shift+끌기 = 덜어 내기 · 회전 도구(C)로 돌려 확인",
                _ => "뼈 만들기: 누른 자리에 고른 뼈의 자식을 만들어요. 누른 채 끌면 끝점까지 정해요 · 지금은 기본 자세로 보여요",
            };
        }
        else if (s.Animation == null) HintText.Text = "동작이 없어요. 아래의 '새 동작'을 눌러 만들어요.";
        else
        {
            string tool = s.Tool switch
            {
                EditorTool.Translate => "이동: 끌면 지금 시각의 이동값이 바뀌어요. 화살표를 잡으면 한 축만",
                EditorTool.Scale => "크기: 끌면 지금 시각의 크기값이 바뀌어요",
                _ => "회전: 뼈를 누르면 고르고, 캔버스 아무 데서나 끌면 돌아요 · Shift = 15°",
            };
            HintText.Text = tool + (s.AutoKey ? " · 자동 키 켜짐: 바로 키가 들어가요" : " · 자동 키 꺼짐: 주황 ◆ 나 K 를 눌러야 키가 돼요") + " · Space = 재생";
        }
    }

    private void UpdateTimeText()
    {
        var s = Session;
        if (!_timeEditing)
            TimeBox.Text = s is { Playing: false, SelectedKeyTime: { } key } ? $"키 {TimeNumber(key)} 초" : $"{TimeNumber(s?.Time ?? 0)} 초";
        PlayButton.Content = s?.Playing == true ? "■ 멈춤" : "▶ 재생";
    }

    // ---- 시각 칸에 숫자로 적기 (DESIGN.md 12.10) ----
    private bool _timeEditing;

    private static string TimeNumber(double t) => t.ToString("0.00#", Inv);

    private void OnTimeBoxMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (TimeBox.IsKeyboardFocusWithin) return;
        TimeBox.Focus();   // 처음 누를 때는 숫자를 모두 골라 바로 적을 수 있게
        e.Handled = true;
    }

    private void OnTimeBoxFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (Session is not { Animation: not null } s) return;
        if (s.Playing) s.Scrub(s.Time);
        _timeEditing = true;
        TimeBox.Text = TimeNumber(s.SelectedKeyTime ?? s.Time);
        TimeBox.SelectAll();
    }

    private void OnTimeBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_timeEditing) CommitTime();
    }

    private void OnTimeBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter && e.Key != Key.Escape) return;
        if (e.Key == Key.Enter) CommitTime();
        _timeEditing = false;
        UpdateTimeText();
        Canvas.Focus();
        e.Handled = true;
    }

    private void CommitTime()
    {
        _timeEditing = false;
        if (Session is { } s && double.TryParse(TimeBox.Text.Replace("초", "").Replace("키", "").Trim(), NumberStyles.Float, Inv, out double t))
            Try(() => s.TypeTime(t));
        UpdateTimeText();
    }

    private void RefreshAnimationBar()
    {
        AnimCombo.Items.Clear();
        var s = Session;
        if (s == null) return;
        foreach (string name in s.Character.Animations.Keys.Order(StringComparer.Ordinal)) AnimCombo.Items.Add(name);
        AnimCombo.SelectedItem = s.AnimationName;
        var a = s.Animation;
        if (!DurationBox.IsKeyboardFocused) DurationBox.Text = a?.Duration.ToString("0.##", Inv) ?? "";
        LoopBox.IsChecked = a?.Loop ?? false;
        DurationBox.IsEnabled = LoopBox.IsEnabled = a != null;
    }

    private void SyncTimeScroll()
    {
        bool was = _refreshing;
        _refreshing = true;
        try
        {
            Sync(TimeScrollH, Timeline.ExtentWidth, Timeline.ViewportWidth, Timeline.ScrollX);
            Sync(TimeScrollV, Timeline.ExtentHeight, Timeline.ViewportHeight, Timeline.ScrollY);
        }
        finally
        {
            _refreshing = was;
        }

        static void Sync(ScrollBar bar, double extent, double viewport, double value)
        {
            double max = Math.Max(0, extent - viewport);
            bar.Visibility = max > 0.5 ? Visibility.Visible : Visibility.Collapsed;
            bar.Maximum = max;
            bar.ViewportSize = viewport;
            bar.LargeChange = viewport;
            bar.Value = Math.Min(value, max);
        }
    }

    private void OnTimeScroll(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing) return;
        Timeline.ScrollX = TimeScrollH.Value;
        Timeline.ScrollY = TimeScrollV.Value;
        Timeline.InvalidateVisual();
    }

    // ───────────────────────── 타임라인 막대 ─────────────────────────

    private void OnAnimSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_refreshing && AnimCombo.SelectedItem is string name) Session?.SelectAnimation(name);
    }

    private void OnNewAnim(object sender, RoutedEventArgs e)
    {
        if (Doc == null || Session == null) return;
        string? name = InputDialog.Ask(Window.GetWindow(this), "새 동작", "동작 이름 (파일 이름이 돼요)", "motion");
        if (string.IsNullOrWhiteSpace(name)) return;
        Try(() =>
        {
            Doc.NewAnimation(name.Trim());
            Session.SelectAnimation(name.Trim());
        });
    }

    private void OnAddStockMotions(object sender, RoutedEventArgs e) => AddStockMotions();

    /// <summary>공용 동작 가운데 이 캐릭터에 없는 것을 넣어요. (DESIGN.md 19장)</summary>
    public void AddStockMotions()
    {
        if (Doc == null || Session == null) return;
        Try(() =>
        {
            int added = Doc.AddStockMotions();
            int total = StockMotions.Names.Count;
            SetMessage(added == 0
                ? $"공용 동작 {total}개가 이미 다 들어 있어요."
                : added == total
                    ? $"공용 동작 {added}개를 넣었어요. 저장하면 파일이 생겨요."
                    : $"공용 동작 {added}개를 넣었어요(이미 있던 {total - added}개는 그대로). 저장하면 파일이 생겨요.");
            if (added > 0 && Session.AnimationName == null && Doc.Character.Animations.Count > 0)
                Session.SelectAnimation(Doc.Character.Animations.Keys.Order(StringComparer.Ordinal).First());
        });
    }

    /// <summary>공용 표정·손 가운데 이 캐릭터에 없는 값을 넣어요. (DESIGN.md 20장)</summary>
    public void AddCommonParts()
    {
        if (Doc == null) return;
        Try(() =>
        {
            var r = Doc.AddCommonParts();
            string skipped = r.Skipped.Count > 0 ? " " + string.Join(" ", r.Skipped) : "";
            SetMessage((r.Values == 0
                ? "넣을 공용 표정·손이 없어요(이미 다 있어요)."
                : $"공용 표정·손을 넣었어요(값 {r.Values}개, 그림 {r.Images}장). 저장하면 캐릭터에 남아요.") + skipped);
        });
    }

    private void OnDuplicateAnim(object sender, RoutedEventArgs e)
    {
        if (Doc == null || Session?.AnimationName is not { } source) return;
        string? name = InputDialog.Ask(Window.GetWindow(this), "동작 복제", "새 동작 이름 (파일 이름이 돼요)", source + "_2");
        if (string.IsNullOrWhiteSpace(name)) return;
        Try(() =>
        {
            Doc.DuplicateAnimation(source, name.Trim());
            Session.SelectAnimation(name.Trim());
        });
    }

    private void OnRenameAnim(object sender, RoutedEventArgs e)
    {
        if (Doc == null || Session?.AnimationName is not { } old) return;
        string? name = InputDialog.Ask(Window.GetWindow(this), "동작 이름 바꾸기", "새 이름 (파일 이름이 돼요)", old);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == old) return;
        Try(() => Doc.RenameAnimation(old, name.Trim()));
    }

    private void OnDeleteAnim(object sender, RoutedEventArgs e)
    {
        if (Doc == null || Session?.AnimationName == null) return;
        Try(() => Doc.DeleteAnimation(Session.AnimationName));
    }

    private void OnAnimInfo(object sender, RoutedEventArgs e)
    {
        if (_refreshing || Doc == null || Session?.Animation is not { } a) return;
        if (!float.TryParse(DurationBox.Text, NumberStyles.Float, Inv, out float duration)) duration = a.Duration;
        bool loop = LoopBox.IsChecked == true;
        if (duration == a.Duration && loop == a.Loop) return;
        Try(() => Doc.SetAnimationInfo(a.Name, duration, loop));
    }

    private void OnBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnAnimInfo(sender, e);
    }

    private void OnPlay(object sender, RoutedEventArgs e) => Session?.TogglePlay();
    private void OnHome(object sender, RoutedEventArgs e) => Session?.Scrub(0);
    private void OnPrevKey(object sender, RoutedEventArgs e) => Session?.JumpKey(-1);
    private void OnNextKey(object sender, RoutedEventArgs e) => Session?.JumpKey(1);

    private bool _framePending;

    /// <summary>
    /// 재생: 화면 갱신 때마다 바로 그리지 않고 낮은 우선순위로 한 번씩만 예약해요.
    /// 그리기가 무거워도(큰 창·높은 화면 배율) 마우스·키 입력과 타이머가 먼저 처리돼요.
    /// </summary>
    private void OnFrame(object? sender, EventArgs e)
    {
        if (Session?.Playing != true)
        {
            _lastFrame = _clock.Elapsed;
            return;
        }
        if (_framePending) return;
        _framePending = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            _framePending = false;
            var now = _clock.Elapsed;
            double dt = (now - _lastFrame).TotalSeconds;
            _lastFrame = now;
            if (Session?.Advance(dt) == true) SmokeFrames++;
        });
    }

    // ───────────────────────── 검증용 ─────────────────────────

    /// <summary>재생하며 그린 프레임 수.</summary>
    public int SmokeFrames { get; private set; }

    /// <summary>
    /// 화면의 값 칸·고르기가 부르는 것과 같은 조작으로 동작 "nod"(끄덕이며 왼팔 들기)를 만들어 저장해요. 있는 뼈·묶음만 써요.
    /// </summary>
    public void MakeDemoAnimation()
    {
        if (Doc == null || Session is not { } s) return;
        var c = Doc.Character;
        const string name = "nod";
        if (c.Animations.ContainsKey(name)) Doc.DeleteAnimation(name);
        Doc.NewAnimation(name);
        Doc.SetAnimationInfo(name, 1.6f, true);
        s.SetMode(EditorMode.Animate);
        s.SelectAnimation(name);
        s.AutoKey = true;
        void Keys(string bone, params (float T, float Deg)[] keys)
        {
            if (c.BoneIndex(bone) < 0) return;
            s.SelectBone(bone);
            foreach (var (t, deg) in keys)
            {
                s.Scrub(t);
                s.SetValue(bone, BoneProp.Rotate, deg);
            }
        }
        Keys("head", (0, 0), (0.4f, 10), (0.8f, -4), (1.2f, 8), (1.6f, 0));
        Keys("upperarm_l", (0, 0), (0.6f, 55), (1.1f, 55), (1.6f, 0));
        Keys("forearm_l", (0, 0), (0.6f, 35), (0.85f, 10), (1.1f, 35), (1.6f, 0));
        if (c.Swaps.TryGetValue("face", out var faces) && faces.Keys.FirstOrDefault(v => v != "default") is { } face)
        {
            s.Scrub(0.4);
            s.SetSwap("face", face);
            s.Scrub(1.2);
            s.SetSwap("face", "default");
        }
        s.Scrub(0);
        Doc.Save();
    }

    /// <summary>두 모드를 차례로 열고, 마우스 조작(누르기·끌기)을 흉내 낸 뒤 애니메이트 모드에서 재생을 켜요. 문서는 처음대로 되돌려요.</summary>
    public void SmokeRun()
    {
        if (Doc == null || Session is not { } s) return;
        var c = Doc.Character;
        s.PixelSize = 1;
        var last = c.Bones[^1];
        // 설정: 뼈를 눌러 고르고, 아무 데서나 끌어 시험 자세로 돌려요
        s.SetMode(EditorMode.Setup);
        s.SetTool(EditorTool.Rotate);
        s.PointerDown(last.PivotX, last.PivotY);
        s.PointerUp(last.PivotX, last.PivotY);
        s.PointerDown(last.PivotX + 80, last.PivotY);
        s.PointerMove(last.PivotX + 60, last.PivotY + 40);
        s.PointerUp(last.PivotX + 60, last.PivotY + 40);
        s.SelectSlot(c.Slots.FirstOrDefault(slot => slot.Attachment != null && c.Attachments[slot.Attachment].Type == Attachment.Mesh)?.Name);
        s.ClearTestPose();
        // 애니메이트: 끌어서 키를 넣었다가 되돌리고, 재생
        s.SetMode(EditorMode.Animate);
        s.SelectBone(last.Name);
        if (s.Animation != null)
        {
            bool dirty = Doc.Dirty;
            s.PointerDown(last.PivotX + 80, last.PivotY);
            s.PointerMove(last.PivotX + 60, last.PivotY + 40);
            s.PointerUp(last.PivotX + 60, last.PivotY + 40);
            if (!dirty && Doc.CanUndo) Doc.Undo();
            s.TogglePlay();
        }
    }

    // ───────────────────────── 도구 막대의 값 ─────────────────────────

    private sealed class NumBox : TextBox
    {
        private string _shown = "";
        public event Action<float>? Committed;
        public event Action<string>? Invalid;

        public NumBox()
        {
            Style = (Style)Application.Current.Resources[typeof(TextBox)]; // 물려받은 클래스에는 기본 스타일이 저절로 안 붙어요
            Width = 56;
            Margin = new Thickness(0, 0, 4, 0);
            LostFocus += (_, _) => Commit();
            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) Commit();
            };
        }

        public void Set(float value, string format = "0.##")
        {
            string text = value.ToString(format, Inv);
            if (IsKeyboardFocused && Text != _shown) return; // 적는 중에는 덮어쓰지 않아요
            _shown = text;
            if (Text != text) Text = text;
        }

        private void Commit()
        {
            if (Text == _shown) return;
            if (float.TryParse(Text, NumberStyles.Float, Inv, out float v))
            {
                _shown = Text;
                Committed?.Invoke(v);
            }
            else
            {
                Invalid?.Invoke(Text);
                Text = _shown;
            }
        }
    }

    private TextBlock ValueLabel(string text) =>
        new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), Foreground = Res("TextDim") };

    private void BuildValuePanel()
    {
        ValuePanel.Children.Clear();
        _valueBoxes.Clear();
        _keyButtons.Clear();
        var s = Session;
        if (s == null) return;
        if (s.Painting)
        {
            BuildBrushPanel(s);
            return;
        }
        if (s.Bone == null)
        {
            ValuePanel.Children.Add(new TextBlock
            {
                Text = "뼈를 골라요 (캔버스나 트리에서 누르기)", Foreground = Res("TextDim"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4),
            });
            return;
        }
        bool animate = s.Mode == EditorMode.Animate;
        if (animate && s.Animation == null)
        {
            ValuePanel.Children.Add(new TextBlock
            {
                Text = "동작이 없어요. 아래의 '새 동작'을 눌러요", Foreground = Res("TextDim"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4),
            });
            return;
        }

        void Group(string label, BoneProp prop, int parts)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 4) };
            row.Children.Add(ValueLabel(label));
            for (int part = 0; part < parts; part++)
            {
                int p = part;
                var box = new NumBox();
                box.Committed += v => Try(() =>
                {
                    if (Session is not { Bone: { } bone } cur) return;
                    var now = cur.Value(bone, prop);
                    cur.SetValue(bone, prop, p == 0 ? v : now.X, parts == 1 ? 0 : p == 1 ? v : now.Y);
                });
                box.Invalid += text => SetMessage($"숫자가 아니에요: {text}");
                _valueBoxes.Add((prop, p, box));
                row.Children.Add(box);
            }
            if (animate)
            {
                var key = new Button { Content = "◆", Padding = new Thickness(6, 0, 6, 1), MinWidth = 26, FontSize = 14 };
                key.Click += (_, _) => Try(() =>
                {
                    if (Session is { Bone: { } bone } cur) cur.ToggleKey(bone, prop);
                });
                _keyButtons.Add((prop, key));
                row.Children.Add(key);
            }
            ValuePanel.Children.Add(row);
        }

        if (animate)
        {
            Group("회전", BoneProp.Rotate, 1);
            Group("이동", BoneProp.Translate, 2);
            Group("크기", BoneProp.Scale, 2);
        }
        else
        {
            Group("기준점", BoneProp.Translate, 2);
            Group("시험 회전", BoneProp.Rotate, 1);
            Group("시험 크기", BoneProp.Scale, 2);
            var clear = new Button { Content = "시험 자세 지우기", Margin = new Thickness(0, 0, 0, 4), ToolTip = "시험 자세는 저장되지 않아요. 메시가 어떻게 휘는지 볼 때 써요" };
            clear.Click += (_, _) => Session?.ClearTestPose();
            ValuePanel.Children.Add(clear);
        }
    }

    /// <summary>가중치 도구일 때의 도구 막대: 칠할 메시·뼈, 붓 크기·세기.</summary>
    private void BuildBrushPanel(EditorSession s)
    {
        string target = s.PaintTarget is { } att
            ? $"메시 {att} · 뼈 {s.Bone ?? "(뼈를 눌러 골라요)"}"
            : "메시 그림을 골라요 (트리의 [메시] 줄)";
        ValuePanel.Children.Add(new TextBlock
        {
            Text = target, Foreground = Res(s.PaintTarget != null && s.Bone != null ? "Text" : "Warn"), VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 4), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 360,
        });
        void Num(string label, float value, string tip, Action<float> set)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 4), ToolTip = tip };
            row.Children.Add(ValueLabel(label));
            var box = new NumBox();
            box.Set(value);
            box.Committed += v =>
            {
                set(v);
                Canvas.InvalidateVisual();
                BuildValuePanel();
            };
            box.Invalid += text => SetMessage($"숫자가 아니에요: {text}");
            row.Children.Add(box);
            ValuePanel.Children.Add(row);
        }
        Num("붓 크기", s.BrushRadius, "붓의 반지름(캐릭터 캔버스 픽셀)", v => s.BrushRadius = Math.Clamp(v, 4, 400));
        Num("세기", s.BrushStrength, "한 번 지나갈 때 더하는 양(0.05 ~ 1). 여러 번 지나가면 쌓여요", v => s.BrushStrength = Math.Clamp(v, 0.05f, 1));
    }

    private void UpdateValues()
    {
        if (Session is { Painting: true }) return;
        if (Session is not { Bone: { } bone } s) return;
        foreach (var (prop, part, box) in _valueBoxes)
        {
            var v = s.Value(bone, prop);
            box.Set(part == 0 ? v.X : v.Y, prop == BoneProp.Scale ? "0.###" : "0.##");
        }
        foreach (var (prop, button) in _keyButtons) PaintKeyButton(button, s.KeyStateOf(bone, prop));
    }

    private static void PaintKeyButton(Button button, KeyState state)
    {
        button.Foreground = state switch { KeyState.Keyed => KeyKeyed, KeyState.Changed => KeyChanged, _ => KeyNone };
        button.ToolTip = state switch
        {
            KeyState.Keyed => "지금 시각에 키가 있어요. 누르면 지워요",
            KeyState.Changed => "값을 바꿨는데 아직 키가 아니에요. 누르면 키를 넣어요 (K)",
            _ => "지금 시각에 키가 없어요. 누르면 지금 값으로 키를 넣어요 (K)",
        };
    }

    // ───────────────────────── 속성 패널 ─────────────────────────

    /// <summary>지금 채우는 탭. Header·Row·Buttons 같은 도우미가 여기에 더해요.</summary>
    private StackPanel _panel = null!;

    private void BuildProps()
    {
        PropPanel.Children.Clear();
        SwapPanel.Children.Clear();
        CommonPanel.Children.Clear();
        _panel = PropPanel;
        var s = Session;
        if (s == null)
        {
            Hint("캐릭터 폴더를 열면 여기에 나와요.");
            return;
        }
        // "속성" 탭: 고른 뼈·그림·키에 하는 일
        if (s.Mode == EditorMode.Setup)
        {
            if (s.Slot != null) BuildImageProps(s);
            else if (s.Bone != null) BuildBoneProps(s);
        }
        else
        {
            BuildOrderProps(s);
            BuildKeyProps(s);
        }
        if (PropPanel.Children.Count == 0)
        {
            Header("속성");
            Hint(s.Mode == EditorMode.Setup ? "뼈나 그림을 고르면 그것의 값이 여기에 나와요." : "뼈나 그림을 고르면 뒤집기·그리는 순서가, 키를 고르면 키 곡선이 여기에 나와요.");
        }
        // "그림 바꾸기" 탭
        _panel = SwapPanel;
        BuildSwapProps(s);
        if (SwapPanel.Children.Count == 0)
        {
            Header("그림 바꾸기 (표정·손)");
            Hint(s.Character.Swaps.Count == 0 ? "이 캐릭터에는 바꿔 끼울 그림이 없어요. 아래 단추로 공용 표정·손을 넣을 수 있어요." : "동작을 고르면 그 동작에서 바꿀 그림을 정할 수 있어요.");
        }
        var common = new Button
        {
            Content = "공용 표정·손 넣기", Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "미리 넣어 둔 공용 표정(웃음·놀람·울음 등)과 손 모양(주먹·편 손 등)을 이 캐릭터에 넣어요. 이미 있는 값은 건드리지 않아요",
        };
        common.Click += (_, _) => AddCommonParts();
        SwapPanel.Children.Add(common);
        // "공통 동작" 탭: 설정에서는 이 캐릭터의 공통 동작, 애니메이트에서는 이 동작 동안 끌 것
        _panel = CommonPanel;
        if (s.Mode == EditorMode.Setup) BuildCommonProps(s);
        else BuildCommonOffProps(s);
        BuildBlinkStyle(s);
        if (CommonPanel.Children.Count == 0)
        {
            Header("공통 동작");
            Hint(s.Mode == EditorMode.Setup ? "공통 동작이 없어요." : "동작을 고르면 그 동작 동안 끌 공통 동작을 정할 수 있어요.");
        }
        _panel = PropPanel;
        BuildOrderTab();
    }

    // ───────────────────────── "그리는 순서" 탭 ─────────────────────────

    private readonly List<(string Slot, FrameworkElement Row)> _orderRows = [];
    private string? _orderDrag;
    private int _orderDrop = -1;

    /// <summary>칸을 지금 그려지는 순서대로 한 줄씩(위 = 앞). ≡ 를 끌어 옮겨요. 줄이 많아서 이 탭이 보일 때만 채워요.</summary>
    private void BuildOrderTab()
    {
        if (OrderPanel == null) return;
        OrderPanel.Children.Clear();
        _orderRows.Clear();
        _orderDrag = null;
        OrderMark.Visibility = Visibility.Collapsed;
        if (!SidePanel.IsActive("order")) return;
        var saved = _panel;
        _panel = OrderPanel;
        try
        {
            Header("그리는 순서");
            var s = Session;
            if (s == null)
            {
                Hint("캐릭터 폴더를 열면 여기에 나와요.");
                return;
            }
            bool animate = s.Mode == EditorMode.Animate;
            if (animate && s.Animation == null)
            {
                Hint("동작을 고르면 그 동작 중의 그리는 순서를 바꿀 수 있어요.");
                return;
            }
            Hint(animate
                ? "≡ 를 끌어 위아래로 옮겨요 (위 = 앞). 지금 시각부터 그 순서로 그려요(키가 바로 들어가요)."
                : "≡ 를 끌어 위아래로 옮겨요 (위 = 앞). 늘 이 순서로 그려요. 동작 중에만 바꾸려면 애니메이트 모드에서 옮겨요.");
            var list = s.OrderList();
            if (animate)
            {
                var reset = Btn("모두 원래 자리로", s.ResetOrders);
                reset.IsEnabled = list.Any(n => s.OrderValue(n) != OrderTrack.Default);
                reset.Margin = new Thickness(0, 0, 0, 6);
                reset.ToolTip = "지금 시각에 옮겨져 있는 그림을 모두 원래 자리로 돌려요";
                Buttons(reset);
            }
            var pose = s.CurrentPose();
            var c = s.Character;
            foreach (string name in list)
            {
                string value = animate ? s.OrderValue(name) : OrderTrack.Default;
                bool moved = value != OrderTrack.Default;
                bool empty = pose.SlotAttachments[c.SlotIndex(name)] == null;
                var dock = new DockPanel { LastChildFill = true };
                var grip = new TextBlock
                {
                    Text = "≡", Width = 24, FontSize = 16, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = Res("TextDim"), Background = Brushes.Transparent, Cursor = Cursors.SizeNS, ToolTip = "끌어서 위아래로 옮겨요",
                };
                string slot = name;
                grip.MouseLeftButtonDown += (_, e) => OnOrderGripDown(grip, slot, e);
                grip.MouseMove += OnOrderGripMove;
                grip.MouseLeftButtonUp += OnOrderGripUp;
                grip.LostMouseCapture += (_, _) => EndOrderDrag();
                dock.Children.Add(grip);
                if (moved)
                {
                    var back = new Button { Content = "↺", Padding = new Thickness(6, 0, 6, 1), MinWidth = 26, Margin = new Thickness(4, 0, 0, 0), ToolTip = "지금 시각부터 원래 자리로" };
                    back.Click += (_, _) => Try(() => s.SetOrder(slot, OrderTrack.Default));
                    DockPanel.SetDock(back, Dock.Right);
                    dock.Children.Add(back);
                    var badge = new Border
                    {
                        Background = Res("Accent"), CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(6, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock { Text = "옮김", FontSize = 11.5, Foreground = Brushes.White },
                        ToolTip = value switch
                        {
                            OrderTrack.Front => "맨 앞으로 옮겼어요",
                            OrderTrack.Back => "맨 뒤로 옮겼어요",
                            _ => $"{value[OrderTrack.AbovePrefix.Length..]} 바로 앞으로 옮겼어요",
                        },
                    };
                    DockPanel.SetDock(badge, Dock.Right);
                    dock.Children.Add(badge);
                }
                var label = new TextBlock
                {
                    Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Cursor = Cursors.Hand,
                    Foreground = empty ? Res("TextDim") : Res("Text"), Background = Brushes.Transparent, Padding = new Thickness(2, 3, 2, 3),
                    ToolTip = empty ? $"{name} (지금 비어 있는 칸). 누르면 골라요" : $"{name}. 누르면 이 그림을 골라요",
                };
                label.MouseLeftButtonDown += (_, _) => Try(() => s.SelectSlot(slot));
                dock.Children.Add(label);
                var row = new Border
                {
                    Child = dock, BorderBrush = Res("Line"), BorderThickness = new Thickness(0, 0, 0, 1),
                    Background = s.Slot == name ? Res("Panel2") : Brushes.Transparent,
                };
                OrderPanel.Children.Add(row);
                _orderRows.Add((name, row));
            }
        }
        finally
        {
            _panel = saved;
        }
    }

    private void OnOrderGripDown(UIElement grip, string slot, MouseButtonEventArgs e)
    {
        _orderDrag = slot;
        _orderDrop = -1;
        grip.CaptureMouse();
        e.Handled = true;
    }

    private void OnOrderGripMove(object sender, MouseEventArgs e)
    {
        if (_orderDrag == null || e.LeftButton != MouseButtonState.Pressed || _orderRows.Count == 0) return;
        // 목록 끝에 가까우면 저절로 스크롤
        double sy = e.GetPosition(OrderScroll).Y;
        if (sy < 28) OrderScroll.ScrollToVerticalOffset(OrderScroll.VerticalOffset - 16);
        else if (sy > OrderScroll.ActualHeight - 28) OrderScroll.ScrollToVerticalOffset(OrderScroll.VerticalOffset + 16);
        double y = e.GetPosition(OrderPanel).Y;
        int at = 0;
        double markY = 0;
        for (int i = 0; i < _orderRows.Count; i++)
        {
            var row = _orderRows[i].Row;
            double top = row.TranslatePoint(new Point(0, 0), OrderPanel).Y;
            if (y > top + row.ActualHeight / 2)
            {
                at = i + 1;
                markY = top + row.ActualHeight;
            }
            else if (i == 0) markY = top;
        }
        int from = _orderRows.FindIndex(r => r.Slot == _orderDrag);
        _orderDrop = at > from ? at - 1 : at;   // 끄는 줄을 뺀 목록에서 센 자리
        bool same = _orderDrop == from;
        OrderMark.Margin = new Thickness(10, Math.Max(0, markY - 1), 10, 0);
        OrderMark.Visibility = same ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnOrderGripUp(object sender, MouseButtonEventArgs e)
    {
        string? slot = _orderDrag;
        int drop = _orderDrop;
        ((UIElement)sender).ReleaseMouseCapture();
        EndOrderDrag();
        if (slot != null && drop >= 0 && Session is { } s) Try(() => s.MoveOrder(slot, drop));
    }

    private void EndOrderDrag()
    {
        _orderDrag = null;
        _orderDrop = -1;
        OrderMark.Visibility = Visibility.Collapsed;
    }

    // ───────────────────────── 옆 패널 배치 ─────────────────────────

    /// <summary>지금 배치(탭 자리·좌우·크기). 창을 닫을 때 저장해요.</summary>
    public DockLayout CaptureLayout()
    {
        var l = SidePanel.Capture();
        if (SidePanel.ActualWidth >= 230) l.Width = SidePanel.ActualWidth;
        return l;
    }

    public void SetLayout(DockLayout layout)
    {
        SidePanel.SetLayout(layout);
        ApplySide();
    }

    /// <summary>검증용: 탭 보이기·옮기기.</summary>
    public void ShowPanel(string id) => SidePanel.Activate(id);

    public void MovePanel(string id, bool toTop) => SidePanel.Move(id, toTop);

    private void OnSideToggle()
    {
        var l = CaptureLayout();
        l.Left = !l.Left;
        SidePanel.SetLayout(l);
        ApplySide();
    }

    /// <summary>옆 패널을 왼쪽이나 오른쪽 열에 놓아요.</summary>
    private void ApplySide()
    {
        var l = SidePanel.Layout;
        var (panelCol, canvasCol) = l.Left ? (ColA, ColB) : (ColB, ColA);
        // 열 최소 너비 때문에 잠깐 어긋나지 않게 캔버스 열부터
        canvasCol.MinWidth = 320;
        canvasCol.Width = new GridLength(1, GridUnitType.Star);
        panelCol.MinWidth = 230;
        panelCol.Width = new GridLength(l.Width);
        Grid.SetColumn(SidePanel, l.Left ? 0 : 2);
        Grid.SetColumn(CanvasArea, l.Left ? 2 : 0);
    }

    private void Header(string text) => _panel.Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.Resources["Header"] });

    private void Hint(string text) =>
        _panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Res("TextDim"), Margin = new Thickness(0, 2, 0, 6) });

    private void Row(string label, params UIElement[] controls)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        UIElement content;
        if (controls.Length == 1)
        {
            content = controls[0];
        }
        else
        {
            var inner = new Grid();
            for (int i = 0; i < controls.Length; i++)
            {
                inner.ColumnDefinitions.Add(new ColumnDefinition { Width = controls[i] is Button ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(controls[i], i);
                if (controls[i] is FrameworkElement fe && i > 0) fe.Margin = new Thickness(4, 0, 0, 0);
                inner.Children.Add(controls[i]);
            }
            content = inner;
        }
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        _panel.Children.Add(grid);
    }

    private static TextBox Box(string value, Action<string> commit)
    {
        var box = new TextBox { Text = value };
        string original = value;
        void Commit()
        {
            if (box.Text == original) return;
            original = box.Text;
            commit(box.Text);
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !box.AcceptsReturn) Commit();
        };
        return box;
    }

    private TextBox NumberBox(float value, Action<float> commit) => Box(value.ToString("0.##", Inv), text =>
    {
        if (float.TryParse(text, NumberStyles.Float, Inv, out float v)) Try(() => commit(v));
        else SetMessage($"숫자가 아니에요: {text}");
    });

    private ComboBox Combo(IEnumerable<string> items, string? selected, Action<string> changed)
    {
        var combo = new ComboBox();
        foreach (string item in items) combo.Items.Add(item);
        combo.SelectedItem = selected;
        combo.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && combo.SelectedItem is string value && value != selected) Try(() => changed(value));
        };
        return combo;
    }

    private Button Btn(string text, Action click)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 4, 4, 0) };
        b.Click += (_, _) => Try(click);
        return b;
    }

    private void Buttons(params Button[] buttons)
    {
        var panel = new WrapPanel();
        foreach (var b in buttons) panel.Children.Add(b);
        _panel.Children.Add(panel);
    }

    /// <summary>슬라이더 + 값. 놓았을 때 commit.</summary>
    private void SliderRow(string label, double min, double max, double value, Action<float> commit)
    {
        var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), VerticalAlignment = VerticalAlignment.Center };
        var text = new TextBlock { Text = value.ToString("0.#", Inv), Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        double committed = slider.Value;
        slider.ValueChanged += (_, _) => text.Text = slider.Value.ToString("0.#", Inv);
        void Commit()
        {
            if (Math.Abs(slider.Value - committed) < 1e-6) return;
            committed = slider.Value;
            float v = (float)Math.Round(slider.Value, 1);
            Dispatcher.BeginInvoke(() => Try(() => commit(v)));
        }
        slider.PreviewMouseLeftButtonUp += (_, _) => Commit();
        slider.LostMouseCapture += (_, _) => Commit();
        slider.KeyUp += (_, _) => Commit();
        var dock = new DockPanel();
        DockPanel.SetDock(text, Dock.Right);
        dock.Children.Add(text);
        dock.Children.Add(slider);
        Row(label, dock);
    }

    private static string MotionLabel(string name) => name switch
    {
        "breath" => "숨쉬기",
        "hair_sway" => "머리카락 흔들림",
        "blink" => "눈 깜빡임",
        _ => name,
    };

    /// <summary>좁은 칸에 맞게 뼈 이름의 앞머리말을 줄여요.</summary>
    private static string Short(string bone) =>
        bone.StartsWith("hair_") ? bone[5..] : bone.StartsWith("cloth_") ? bone[6..] : bone;

    // ── 설정: 뼈 ──

    private void BuildBoneProps(EditorSession s)
    {
        var doc = s.Doc;
        var c = s.Character;
        string name = s.Bone!;
        var b = c.Bones[c.BoneIndex(name)];
        Header($"뼈: {name}");
        Row("이름", Box(name, text =>
        {
            string renamed = text.Trim();
            Try(() =>
            {
                doc.RenameBone(name, renamed);
                s.SelectBone(renamed);
            });
        }));
        Hint("표준 이름: body, head, upperarm_l/r, forearm_l/r, thigh_l/r, shin_l/r, hair_<이름>_<l/r/c>_<번호>, cloth_<이름>_<l/r/c>_<번호>");
        if (b.Parent != null)
        {
            var descendants = new HashSet<string> { name };
            foreach (var o in c.Bones)
                if (o.Parent != null && descendants.Contains(o.Parent)) descendants.Add(o.Name);
            Row("부모", Combo(c.Bones.Select(o => o.Name).Where(n => !descendants.Contains(n)), b.Parent, p => doc.SetParent(name, p)));
        }
        Row("기준점 X, Y", NumberBox(b.PivotX, v => doc.MoveBone(name, v, b.PivotY)), NumberBox(b.PivotY, v => doc.MoveBone(name, b.PivotX, v)));
        if (b.Tip is { } tip)
            Row("끝점 X, Y", NumberBox(tip.X, v => doc.MoveTip(name, v, tip.Y)), NumberBox(tip.Y, v => doc.MoveTip(name, tip.X, v)));

        var buttons = new List<Button>
        {
            Btn("자식 뼈 더하기", () =>
            {
                int n = 1;
                while (c.BoneIndex($"bone_{n}") >= 0) n++;
                doc.AddBone($"bone_{n}", name, b.PivotX, b.PivotY + 40);
                s.SelectBone($"bone_{n}");
            }),
        };
        if (name.Length > 2 && char.IsDigit(name[^1]) && name.Contains('_'))
            buttons.Add(Btn("체인 이어 붙이기", () => s.SelectBone(doc.ExtendChain(name))));
        if (b.Parent != null) buttons.Add(Btn("뼈 지우기", () => doc.RemoveBone(name)));
        Buttons([.. buttons]);
        Hint("기준점을 옮기면 그 뼈를 쓰는 메시의 가중치가 바로 다시 계산돼요. '가중치' 보기를 켜면 이 뼈가 당기는 곳이 빨갛게 보여요.");
    }

    // ── 설정: 아무것도 안 고름 ──

    private void BuildCommonProps(EditorSession s)
    {
        var doc = s.Doc;
        var c = s.Character;
        Header("이 캐릭터의 공통 동작");
        Hint("모든 캐릭터에 같은 규칙이 붙어요. 여기서는 이 캐릭터만 끄거나 세기를 바꿔요.");
        foreach (var motion in _common.Motions)
        {
            string motionName = motion.Name;
            var setting = c.Common.GetValueOrDefault(motionName) ?? new CommonSetting();
            var check = new CheckBox { Content = MotionLabel(motionName), IsChecked = setting.Enabled, VerticalAlignment = VerticalAlignment.Center };
            check.Click += (_, _) => Try(() => doc.SetCommon(motionName, check.IsChecked == true, setting.Scale));
            var scaleBox = NumberBox(setting.Scale, v => doc.SetCommon(motionName, setting.Enabled, v));
            scaleBox.Width = 56;
            var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            DockPanel.SetDock(scaleBox, Dock.Right);
            line.Children.Add(scaleBox);
            line.Children.Add(check);
            _panel.Children.Add(line);
        }
        Hint("오른쪽 숫자는 세기(1 = 그대로)예요. 뼈나 그림을 고르면 그 속성이 여기에 보여요.");
    }

    private static readonly (BlinkStyle Style, string Label)[] BlinkStyles =
    [
        (BlinkStyle.LidAndImage, "감은 눈 그림"),
        (BlinkStyle.LidOnly, "일자 눈"),
    ];

    /// <summary>눈꺼풀 뼈가 있는 캐릭터에서만: 미리보기의 깜빡임 방식 고르기.</summary>
    private void BuildBlinkStyle(EditorSession s)
    {
        if (!s.Character.Bones.Any(b => b.Name.StartsWith("eyelid_", StringComparison.Ordinal))) return;
        var combo = new ComboBox();
        foreach (var (_, label) in BlinkStyles) combo.Items.Add(label);
        combo.SelectedIndex = Array.FindIndex(BlinkStyles, x => x.Style == _blinkStyle);
        combo.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && combo.SelectedIndex >= 0) SetBlinkStyle(BlinkStyles[combo.SelectedIndex].Style);
        };
        Row("깜빡임 방식", combo);
        Hint("미리보기용이에요. 캐릭터에 저장되지 않고, 앱에서는 BlinkStyle 로 골라요.");
    }

    // ── 설정: 그림(칸) ──

    private void BuildImageProps(EditorSession s)
    {
        var doc = s.Doc;
        var c = s.Character;
        string slot = s.Slot!;
        Header($"그림: {slot}");
        BuildSlotOrderProps(s, slot);
        string? att = s.ShownAttachment(slot);
        if (att == null)
        {
            Hint("이 칸은 지금 비어 있어요(표정 등에 따라 덧붙는 표시). 아래 '그림 바꾸기'에서 이 칸에 그림이 들어가는 값을 고르면 그 그림을 고칠 수 있어요.");
            return;
        }
        var a = c.Attachments[att];
        bool isMesh = a.Type == Attachment.Mesh;
        var fileButtons = new List<Button>
        {
            Btn("그림 파일 바꾸기…", () =>
            {
                if (AskPng($"'{att}' 을 갈아 끼울 그림(PNG) 고르기") is { } file) doc.ReplaceImage(att, file);
            }),
        };
        if (!c.Swaps.Values.Any(v => v.Values.Any(m => m.ContainsKey(slot))))
            fileButtons.Add(Btn("새 그림 더하기…", () => AskAddImage(s, slot)));
        Buttons([.. fileButtons]);
        Hint("'그림 파일 바꾸기'는 이 그림을 쓰는 모든 동작에 반영돼요. 동작 중에만 다른 그림을 쓰려면 아래 '그림 바꾸기'의 + 로 새 값을 더해요.");
        var bones = c.Bones.Select(b => b.Name).ToList();
        Row("지금 그림", new TextBlock { Text = att, TextWrapping = TextWrapping.Wrap });
        Row("종류", Combo(["조각 (통째로 회전)", "메시 (휘어짐)"], isMesh ? "메시 (휘어짐)" : "조각 (통째로 회전)", kind =>
        {
            if (kind.StartsWith("메시")) doc.SetMesh(att, a.Bone!, []);
            else doc.SetRegion(att, MeshAuthoring.ReadGen(a).Parent);
        }));

        if (!isMesh)
        {
            Row("붙은 뼈", Combo(bones, a.Bone, bone => doc.SetRegion(att, bone)));
            Buttons(Btn("메시로 만들기", () => doc.SetMesh(att, a.Bone!, [])));
            Hint("메시로 만들면 체인 뼈를 따라 부드럽게 휘어요. 의상·머리카락은 메시로, 팔다리·얼굴은 조각으로 둬요. 만든 뒤 아래에서 체인을 정해요.");
            return;
        }

        var gen = MeshAuthoring.ReadGen(a);
        Buttons(
            Btn("가중치 칠하기  B", () => s.SetTool(EditorTool.Weights)),
            Btn("메시 없애기 (조각으로)", () => doc.SetRegion(att, gen.Parent)));
        Hint("가중치 = 메시의 각 부분이 어느 뼈를 얼마나 따라가는지예요. 보려면 뼈를 고르고 위 막대의 '가중치'를 켜요(빨갈수록 많이 따라감). 원하는 곳만 고치려면 '가중치 칠하기'.");
        if (gen.Manual)
        {
            _panel.Children.Add(new TextBlock
            {
                Text = "손으로 칠한 가중치예요. 뼈를 옮기거나 휘는 폭을 바꿔도 다시 계산하지 않아요. (체인·격자 간격을 바꾸면 칠한 것이 없어져요)",
                TextWrapping = TextWrapping.Wrap, Foreground = Res("Warn"), Margin = new Thickness(0, 2, 0, 2),
            });
            Buttons(Btn("칠한 것 버리고 규칙으로 다시 계산", () => doc.ResetWeights(att)));
        }
        Row("부모 뼈", Combo(bones, gen.Parent, parent => doc.SetMesh(att, parent, gen.Chains, gen.Spacing)));
        var chainBox = Box(string.Join("\n", gen.Chains.Select(ch => string.Join(", ", ch))), text => Try(() =>
        {
            var chains = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList())
                .Where(ch => ch.Count > 0).ToList();
            doc.SetMesh(att, gen.Parent, chains, gen.Spacing);
        }));
        chainBox.AcceptsReturn = true;
        chainBox.MinHeight = 46;
        chainBox.TextWrapping = TextWrapping.Wrap;
        chainBox.VerticalContentAlignment = VerticalAlignment.Top;
        Row("체인", chainBox);
        Hint("한 줄에 체인 하나, 뼈 이름을 뿌리부터 쉼표로. 칸 밖을 누르면 적용돼요.");
        Buttons(Btn("늘어지는 체인 자동으로 더하기", () =>
        {
            var box = MeshAuthoring.OpaqueBounds(a);
            string prefix = att.Contains("hair") ? "hair" : "cloth";
            string baseName = $"{prefix}_{att.Replace('/', '_')}_c";
            int n = 1;
            while (c.BoneIndex($"{baseName}_1") >= 0) baseName = $"{prefix}_{att.Replace('/', '_')}{++n}_c";
            doc.BeginChange();
            try
            {
                var chain = MeshAuthoring.AddHangingChain(c, baseName, gen.Parent, box.X + box.W / 2, box.Y, box.Y + box.H);
                doc.SetMesh(att, gen.Parent, gen.Chains.Append(chain), gen.Spacing);
            }
            finally
            {
                doc.EndChange();
            }
        }));

        SliderRow("격자 간격", 4, 64, gen.Spacing, v => doc.SetSpacing(att, v));
        Hint($"점 {a.Vertices.Length / 2}개 · 삼각형 {a.Triangles.Length / 3}개. 간격이 좁을수록 가는 가닥까지 따로 휘어요. '격자' 보기를 켜면 보여요.");

        var chainBones = gen.Chains.SelectMany(ch => ch).ToList();
        if (chainBones.Count == 0) return;
        Header("휘는 폭 (px)");
        Hint("관절 앞뒤로 이 폭만큼 두 뼈를 섞어요. 넓으면 둥글게, 좁으면 꺾이듯 휘어요. 회전 도구로 체인 뼈를 돌려 보면서 맞춰요.");
        foreach (string bone in chainBones)
        {
            string bn = bone;
            SliderRow(Short(bn), 0, 240, MeshAuthoring.EffectiveBlend(c, a, bn), v => doc.SetBlend(att, bn, v));
        }
        Buttons(Btn("폭을 처음 값으로", () =>
        {
            doc.BeginChange();
            try
            {
                foreach (string bone in chainBones) doc.SetBlend(att, bone, null);
            }
            finally
            {
                doc.EndChange();
            }
        }));
    }

    // ── 애니메이트: 고른 키 ──

    private static string CurveName(CurveKind kind) => kind switch
    {
        CurveKind.Linear => "직선",
        CurveKind.Step => "계단",
        CurveKind.Smooth => "부드럽게",
        _ => "베지어",
    };

    private void BuildKeyProps(EditorSession s)
    {
        var doc = s.Doc;
        var anim = s.Animation;
        Header("고른 키");
        if (anim == null)
        {
            Hint("아래 막대에서 '새 동작'을 만들어요. 동작이 없을 때는 기본 자세에 공통 동작만 보여요.");
            return;
        }
        var keys = new List<(KeyRef Ref, BoneKey Key)>();
        foreach (var k in s.SelectedKeys)
            if (k.Track.Find(anim) is BoneTrack bt && bt.Keys.FindIndex(o => Math.Abs(o.T - k.T) < EditorDocument.KeyEpsilon) is >= 0 and var i)
                keys.Add((k, bt.Keys[i]));
        int orderKeys = s.SelectedKeys.Count(k => k.Track.Order != null);
        int swapKeys = s.SelectedKeys.Count - keys.Count - orderKeys;
        if (s.SelectedKeys.Count == 0)
        {
            Hint("타임라인에서 키를 누르면 골라져요. Ctrl+누르기로 더하고, 빈 곳에서 끌면 네모로 여러 개를 골라요. 고른 키는 끌어서 옮기고 Delete 로 지워요.");
            return;
        }
        Hint($"뼈 키 {keys.Count}개" + (swapKeys > 0 ? $" · 그림 바꾸기 키 {swapKeys}개" : "") + (orderKeys > 0 ? $" · 그리는 순서 키 {orderKeys}개" : "") + " · 끌어서 옮기기 · Delete 지우기 · Ctrl+C / Ctrl+V");
        if (keys.Count == 0) return;
        var kinds = keys.Select(k => k.Key.Curve.Kind).Distinct().ToList();
        string anName = anim.Name;
        Row("곡선", Combo(["직선", "계단", "부드럽게"], kinds.Count == 1 ? CurveName(kinds[0]) : null, choice =>
        {
            var curve = choice == "직선" ? Curve.Linear : choice == "계단" ? Curve.Step : Curve.Smooth;
            doc.BeginChange();
            try
            {
                foreach (var (r, key) in keys) doc.SetBoneKey(anName, r.Track.Bone!, r.Track.Prop, key.T, key.X, key.Y, curve);
            }
            finally
            {
                doc.EndChange();
            }
        }));
        Hint("곡선은 이 키에서 다음 키까지 가는 모양이에요.");
    }

    // ── 설정: 그리는 순서(칸 순서) ──

    private void BuildSlotOrderProps(EditorSession s, string slot)
    {
        var doc = s.Doc;
        var c = s.Character;
        int i = c.SlotIndex(slot);
        Row("그리는 순서", new TextBlock { Text = $"앞에서 {i + 1}번째 / {c.Slots.Count}", VerticalAlignment = VerticalAlignment.Center });
        Buttons(
            Btn("한 칸 앞으로", () => doc.MoveSlot(slot, i - 1)),
            Btn("한 칸 뒤로", () => doc.MoveSlot(slot, i + 1)));
        Row("바로 앞으로", Combo(c.Slots.Select(o => o.Name).Where(n => n != slot), null, target =>
        {
            int t = c.SlotIndex(target);
            doc.MoveSlot(slot, t > i ? t - 1 : t);
        }));
        Hint("늘 이 순서로 그려요. 동작 중에만 잠깐 바꾸려면 애니메이트 모드에서 그림을 고르고 '그리는 순서'에 키를 넣어요.");
    }

    // ── 애니메이트: 그리는 순서 키 ──

    private const string OrderDefault = "원래 자리", OrderFront = "맨 앞", OrderBack = "맨 뒤", OrderAboveSuffix = " 바로 앞";

    private void BuildOrderProps(EditorSession s)
    {
        if (s.Animation == null || (s.Slot == null && s.Bone == null)) return;
        var c = s.Character;
        Header(s.Slot != null ? "그리는 순서" : "뒤집기 · 그리는 순서");
        if (s.Slot is { } slot)
        {
            static string Show(string v) => v switch
            {
                OrderTrack.Default => OrderDefault,
                OrderTrack.Front => OrderFront,
                OrderTrack.Back => OrderBack,
                _ => v[OrderTrack.AbovePrefix.Length..] + OrderAboveSuffix,
            };
            var items = new List<string> { OrderDefault, OrderFront, OrderBack };
            items.AddRange(c.Slots.Select(o => o.Name).Where(n => n != slot).Select(n => n + OrderAboveSuffix));
            var combo = Combo(items, Show(s.OrderValue(slot)), choice => s.SetOrder(slot, choice switch
            {
                OrderDefault => OrderTrack.Default,
                OrderFront => OrderTrack.Front,
                OrderBack => OrderTrack.Back,
                _ => OrderTrack.AbovePrefix + choice[..^OrderAboveSuffix.Length],
            }));
            var key = new Button { Content = "◆", Padding = new Thickness(6, 0, 6, 1), MinWidth = 26, FontSize = 14 };
            PaintKeyButton(key, s.OrderKeyState(slot));
            key.Click += (_, _) => Try(() => s.ToggleOrderKey(slot));
            Row(slot, combo, key);
            Hint("고르면 지금 시각부터 이 그림을 그 깊이에 그려요(키가 바로 들어가요). 다시 내리려면 그 시각에 '원래 자리'를 골라요.");
        }
        else if (s.Bone is { } bone)
        {
            Buttons(Btn(s.IsFlipped(bone) ? "뒤집기 풀기 (지금 시각부터)" : "이 뼈 좌우 뒤집기 (지금 시각부터)", () => s.ToggleFlip(bone)));
            Hint("이 뼈에 붙은 그림과 자식 뼈가 같이 뒤집혀요. 팔다리가 제자리에 있게 회전도 같이 맞춰 키를 넣어요.");
            int count = s.SlotsUnder(bone).Count;
            if (count == 0)
            {
                Hint("이 뼈와 자식 뼈에 붙은 그림이 없어요.");
                return;
            }
            Buttons(
                Btn("모두 맨 앞으로", () => s.SetOrderUnder(bone, OrderTrack.Front)),
                Btn("모두 원래 자리로", () => s.SetOrderUnder(bone, OrderTrack.Default)));
            Hint($"이 뼈와 자식 뼈에 붙은 그림 {count}개에 지금 시각의 순서 키를 넣어요(팔 하나를 한 번에 올릴 때). 그림 하나만 바꾸려면 그 그림을 골라요.");
        }
    }

    // ── 두 모드: 바꿔 끼우기 ──

    private void BuildSwapProps(EditorSession s)
    {
        var c = s.Character;
        if (c.Swaps.Count == 0) return;
        bool animate = s.Mode == EditorMode.Animate;
        if (animate && s.Animation == null) return;
        Header("그림 바꾸기 (표정·손)");
        Hint(animate
            ? "값을 고르면 지금 시각부터 그 그림으로 바뀌어요(자동 키가 꺼져 있으면 ◆ 를 눌러야 키가 돼요). 고른 그림이 든 묶음은 ▶ 로 표시돼요."
            : "값을 고르면 캔버스에서 미리 봐요(저장 안 됨). 기본이 아닌 그림을 고칠 때도 여기서 골라 보이게 해요.");
        if (c.Swaps.Keys.Any(k => k.Contains('.')))
            Hint("└ 줄은 그 파츠만 바꿔요(표정 위에 덮어씀). default = 표정을 따라감 · normal = 기본 표정의 그림 · none = 안 그림.");
        // 고른 그림(칸)을 바꾸는 묶음을 먼저 보여 줘요.
        bool Touches(Dictionary<string, Dictionary<string, string?>> values) => s.Slot != null && values.Values.Any(map => map.ContainsKey(s.Slot));
        foreach (var (group, values) in c.Swaps.OrderByDescending(kv => !kv.Key.Contains('.') && Touches(kv.Value)))
        {
            string g = group;
            // 파츠 묶음(face.eyes)은 표정 아래에 들여 써요.
            string shown = group.Contains('.') ? "└ " + group[(group.IndexOf('.') + 1)..] : group;
            string label = Touches(values) ? "▶ " + shown : shown;
            // 키가 하나도 없으면 처음 그림(default)이 보이는 중이에요.
            var combo = Combo(values.Keys, s.SwapValue(g) ?? (values.ContainsKey("default") ? "default" : null), v => s.SetSwap(g, v));
            var plus = new Button { Content = "+", Padding = new Thickness(6, 0, 6, 1), MinWidth = 26, FontSize = 14 };
            string? target = s.AddImageSlot(g);
            plus.IsEnabled = target != null;
            plus.ToolTip = target != null
                ? $"그림 더하기: PNG 를 골라 '{g}' 의 새 값으로 등록해요 (바뀌는 칸: {target})" + (animate ? ". 지금 시각에 키도 넣어요." : "")
                : "그림 더하기: 이 묶음은 칸이 여럿이에요. 바꿀 그림을 캔버스에서 먼저 골라요.";
            ToolTipService.SetShowOnDisabled(plus, true);
            plus.Click += (_, _) => AskAddImage(s, g);
            if (!animate)
            {
                Row(label, combo, plus);
                continue;
            }
            var key = new Button { Content = "◆", Padding = new Thickness(6, 0, 6, 1), MinWidth = 26, FontSize = 14 };
            PaintKeyButton(key, s.SwapKeyState(g));
            key.Click += (_, _) => Try(() => s.ToggleSwapKey(g));
            Row(label, combo, key, plus);
        }
    }

    private static string? AskPng(string title)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = "PNG 그림|*.png" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void AskAddImage(EditorSession s, string swap)
    {
        if (AskPng($"'{swap}' 에 더할 그림(PNG) 고르기") is not { } file) return;
        string initial = FinalV2Importer.Normalize(System.IO.Path.GetFileNameWithoutExtension(file));
        string? value = InputDialog.Ask(Window.GetWindow(this), "그림 더하기", $"'{swap}' 의 새 값 이름", initial);
        if (string.IsNullOrWhiteSpace(value)) return;
        Try(() => s.AddImage(swap, value.Trim(), file));
    }

    // ── 애니메이트: 이 동작 동안 끌 공통 동작 ──

    private void BuildCommonOffProps(EditorSession s)
    {
        if (s.Animation is not { } anim) return;
        var doc = s.Doc;
        string an = anim.Name;
        Header("이 동작 동안 끌 공통 동작");
        foreach (var motion in _common.Motions)
        {
            string motionName = motion.Name;
            var check = new CheckBox { Content = MotionLabel(motionName) + " 끄기", IsChecked = anim.CommonOff.Contains(motionName), Margin = new Thickness(0, 3, 0, 3) };
            check.Click += (_, _) => Try(() => doc.SetCommonOff(an, motionName, check.IsChecked == true));
            _panel.Children.Add(check);
        }
    }
}

/// <summary>이름 하나를 묻는 작은 창.</summary>
internal static class InputDialog
{
    public static string? Ask(Window? owner, string title, string prompt, string initial)
    {
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 10) };
        var ok = new Button { Content = "확인", IsDefault = true, Padding = new Thickness(16, 3, 16, 3), Margin = new Thickness(0, 0, 6, 0) };
        var cancel = new Button { Content = "취소", IsCancel = true, Padding = new Thickness(16, 3, 16, 3) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = prompt });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var window = new Window
        {
            Title = title, Content = panel, Owner = owner, Width = 340, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontFamily = new FontFamily("Malgun Gothic"), FontSize = 13,
            Background = (Brush)Application.Current.Resources["Panel"], Foreground = (Brush)Application.Current.Resources["Text"],
        };
        ok.Click += (_, _) => window.DialogResult = true;
        box.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return window.ShowDialog() == true ? box.Text : null;
    }
}
