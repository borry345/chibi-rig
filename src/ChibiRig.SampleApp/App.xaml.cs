using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ChibiRig.SampleApp;

/// <summary>
/// 본보기 앱: 투명 창에 ChibiView 하나. 앱에서 재생 라이브러리를 쓰는 법을 보여 줘요.
/// ChibiRig.SampleApp.exe [캐릭터 폴더] [--anim 이름] [--size 픽셀] [--flip]
/// 검증용: [--exit-after 초] [--report 파일] [--screenshot 파일]
/// </summary>
public partial class App : Application
{
    private static string? Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        string? folder = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : null;
        if (folder == null)
        {
            var dialog = new OpenFolderDialog { Title = "캐릭터 폴더(character.json 이 있는 곳) 고르기" };
            if (dialog.ShowDialog() != true)
            {
                Shutdown();
                return;
            }
            folder = dialog.FolderName;
        }

        // ── 앱에서 쓰는 법은 이 세 줄이 전부예요 ──
        var character = CharacterIO.Load(folder);
        var window = new MainWindow(character);
        window.View.AnimationName = Arg(args, "--anim");

        window.View.FacingRight = args.Contains("--flip");
        if (Arg(args, "--size") is { } size) window.Width = window.Height = double.Parse(size, CultureInfo.InvariantCulture);
        window.Show();

        if (Arg(args, "--exit-after") is { } seconds)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(double.Parse(seconds, CultureInfo.InvariantCulture)) };
            var started = DateTime.UtcNow;
            timer.Tick += (_, _) =>
            {
                var view = window.View;
                double elapsed = (DateTime.UtcNow - started).TotalSeconds;
                double scale = VisualTreeHelper.GetDpi(view).DpiScaleX;
                if (Arg(args, "--report") is { } report)
                {
                    File.WriteAllText(report, string.Create(CultureInfo.InvariantCulture,
                        $"창 {view.ActualWidth:0}x{view.ActualHeight:0} (화면 배율 {scale:0.##}, 실제 {view.ActualWidth * scale:0}px)\n" +
                        $"{elapsed:0.0}초 동안 {view.FrameCount}장 = 초당 {view.FrameCount / elapsed:0.0}장\n" +
                        $"한 장 그리는 데 평균 {view.PaintTime.TotalMilliseconds / Math.Max(1, view.FrameCount):0.00} ms\n"));
                }
                if (Arg(args, "--screenshot") is { } shot)
                {
                    var rtb = new RenderTargetBitmap((int)(view.ActualWidth * scale), (int)(view.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                    rtb.Render(view);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(rtb));
                    using var fs = File.Create(shot);
                    encoder.Save(fs);
                }
                Shutdown(view.FrameCount > 0 ? 0 : 1);
            };
            timer.Start();
        }
    }
}
