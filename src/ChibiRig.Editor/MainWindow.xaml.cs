using System.ComponentModel;
using System.Windows;

namespace ChibiRig.Editor;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        View.TitleChanged += title => Title = title;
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
        base.OnClosing(e);
    }
}
