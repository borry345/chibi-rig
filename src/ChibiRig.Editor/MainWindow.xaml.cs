using System.ComponentModel;
using System.IO;
using System.Windows;
using ChibiRig.Authoring;

namespace ChibiRig.Editor;

public partial class MainWindow : Window
{
    /// <summary>remember = 최근에 연 캐릭터 같은 위치를 기억할지. 검증용 실행은 false. (DESIGN.md 19장)</summary>
    public MainWindow(bool remember = true)
    {
        InitializeComponent();
        if (remember)
        {
            EditorViewHost.SettingsFile = SettingsFile;
            EditorViewHost.Settings = EditorSettings.Load(SettingsFile);
        }
        View.TitleChanged += title => Title = title;
        try
        {
            if (File.Exists(LayoutFile) && DockLayout.FromJson(File.ReadAllText(LayoutFile)) is { } layout) View.SetLayout(layout);
        }
        catch (IOException)
        {
            // 못 읽으면 처음 배치로 시작해요
        }
    }

    /// <summary>옆 패널 배치를 기억해 두는 파일(이 PC 의 사용자별 폴더).</summary>
    private static string LayoutFile => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "chibi-rig", "editor-layout.json");

    /// <summary>최근에 연 캐릭터 등을 기억해 두는 파일(배치 파일 옆).</summary>
    private static string SettingsFile => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "chibi-rig", "editor-settings.json");

    private void SaveLayout()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LayoutFile)!);
            File.WriteAllText(LayoutFile, View.CaptureLayout().ToJson());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 배치를 못 적어도 닫는 것은 막지 않아요
        }
    }

    public EditorView View => EditorViewHost;

    /// <summary>검증용 실행(--exit-after)은 묻지 않고 닫아요.</summary>
    public bool SkipSavePrompt { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!SkipSavePrompt && View.Doc?.Dirty == true)
        {
            var r = MessageBox.Show(this, "저장하지 않은 내용이 있어요. 저장할까요?", "chibi-rig 편집기",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) e.Cancel = true;
            else if (r == MessageBoxResult.Yes) View.Doc.Save();
        }
        if (!e.Cancel && !SkipSavePrompt) SaveLayout();
        base.OnClosing(e);
    }
}
