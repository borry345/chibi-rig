using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ChibiRig.Authoring;
using ChibiRig.Wpf;

namespace ChibiRig.Editor;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // 드롭다운에서 마우스가 맨 위·맨 아래의 반쯤 보이는 항목에 닿으면 목록이 저절로 밀려 올라가요. 불편해서 꺼요(사용자 요청 2026-12-08).
        // 마우스가 올라간 항목이 "나를 보이게 해 줘"라고 할 때만 막아요. 키보드로 옮길 때와 열 때 고른 항목으로 가는 것은 그대로예요.
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ComboBoxItem), FrameworkElement.RequestBringIntoViewEvent,
            new RequestBringIntoViewEventHandler((sender, ev) =>
            {
                if (sender is System.Windows.Controls.ComboBoxItem { IsMouseOver: true }) ev.Handled = true;
            }));
        var args = e.Args;
        int shot = Array.IndexOf(args, "--screenshot");
        if (shot >= 0)
        {
            int code = 0;
            try
            {
                Screenshot(args);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("실패: " + ex);
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "chibi-rig-editor-error.txt"), ex.ToString());
                code = 1;
            }
            Shutdown(code);
            return;
        }

        var window = new MainWindow(remember: Arg(args, "--exit-after") == null);
        int open = Array.IndexOf(args, "--open");
        if (open >= 0 && open + 1 < args.Length) window.View.Open(args[open + 1]);
        window.Show();

        // 검증용: 창을 띄워 재생까지 해 보고 스스로 닫아요. 처리 안 된 오류가 나면 종료 코드 1.
        if (Arg(args, "--exit-after") is { } seconds)
        {
            window.SkipSavePrompt = true;
            DispatcherUnhandledException += (_, ex) =>
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "chibi-rig-editor-error.txt"), ex.Exception.ToString());
                ex.Handled = true;
                Shutdown(1);
            };
            try
            {
                if (args.Contains("--demo-anim")) window.View.MakeDemoAnimation();
                window.View.SmokeRun();
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "chibi-rig-editor-error.txt"), ex.ToString());
                Shutdown(1);
                return;
            }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(double.Parse(seconds, CultureInfo.InvariantCulture)) };
            timer.Tick += (_, _) =>
            {
                if (Arg(args, "--window-shot") is { } shotPath)
                {
                    // 실제 창을 이 화면의 진짜 배율로 찍어요.
                    double dpi = VisualTreeHelper.GetDpi(window.View).DpiScaleX;
                    var rtb = new RenderTargetBitmap((int)(window.View.ActualWidth * dpi), (int)(window.View.ActualHeight * dpi), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
                    rtb.Render(window.View);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(rtb));
                    using var fs = File.Create(shotPath);
                    encoder.Save(fs);
                }
                Shutdown(window.View.SmokeFrames > 0 ? 0 : 1);
            };
            timer.Start();
        }
    }

    private static string? Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>
    /// 검증용: 창을 띄우지 않고 정한 크기·배율로 그려 PNG 로 저장해요. (DESIGN.md 12.13)
    /// --screenshot 폴더 --open 캐릭터 [--mode setup|animate] [--tool rotate|translate|scale|create|weights] [--size 1280x720] [--scale 1.5]
    /// [--bone 이름] [--slot 이름] [--anim 이름] [--t 초] [--show mesh,weights,flip] [--select-keys] [--type-time 초] [--blink lid] [--name 파일이름]
    /// </summary>
    private static void Screenshot(string[] args)
    {
        string outDir = Arg(args, "--screenshot")!;
        var size = (Arg(args, "--size") ?? "1280x720").Split('x');
        double w = double.Parse(size[0], CultureInfo.InvariantCulture), h = double.Parse(size[1], CultureInfo.InvariantCulture);
        double scale = double.Parse(Arg(args, "--scale") ?? "1", CultureInfo.InvariantCulture);
        // 전의 --tab bones|mesh|anim 도 받아 줘요.
        string mode = Arg(args, "--mode") ?? (Arg(args, "--tab") == "anim" ? "animate" : "setup");
        string tab = mode;

        SkiaSurface.ExtraScale = scale;
        var view = new EditorView();
        if (Arg(args, "--open") is { } folder) view.Open(folder);
        view.SetMode(mode == "animate" ? EditorMode.Animate : EditorMode.Setup);
        // 검증용: --side left (옆 패널을 왼쪽으로), --dock-top 탭 / --dock-bottom 탭 (탭을 위·아래 칸으로), --panel 탭 (그 탭 보이기)
        if (Arg(args, "--side") == "left") view.SetLayout(new DockLayout { Left = true });
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--dock-top") view.MovePanel(args[i + 1], true);
            else if (args[i] == "--dock-bottom") view.MovePanel(args[i + 1], false);
            else if (args[i] == "--panel") view.ShowPanel(args[i + 1]);
        }
        if (Arg(args, "--blink") == "lid") view.SetBlinkStyle(BlinkStyle.LidOnly);   // 검증용: 깜빡임 방식을 일자 눈으로
        if (args.Contains("--add-parts")) view.AddCommonParts();   // 검증용: 공용 표정·손 넣기 단추를 누른 것처럼
        if (args.Contains("--add-stock")) view.AddStockMotions();   // 검증용: 공용 동작 넣기 단추를 누른 것처럼
        string show = Arg(args, "--show") ?? "";
        view.SetView(mesh: show.Contains("mesh"), weights: show.Contains("weights"), flip: show.Contains("flip"));
        if (view.Session is { } s)
        {
            if (Arg(args, "--anim") is { } anim) s.SelectAnimation(anim);
            if (Arg(args, "--t") is { } t) s.Scrub(double.Parse(t, CultureInfo.InvariantCulture));
            bool weights = Arg(args, "--tool") == "weights";
            if (!weights && Arg(args, "--bone") is { } bone) s.SelectBone(bone);
            if (Arg(args, "--slot") is { } slot) s.SelectSlot(slot);
            s.SetTool(Arg(args, "--tool") switch
            {
                "weights" => EditorTool.Weights,
                "translate" => EditorTool.Translate,
                "scale" => EditorTool.Scale,
                "create" => EditorTool.Create,
                _ => EditorTool.Rotate,
            });
            if (weights && Arg(args, "--bone") is { } paintBone) s.SelectBone(paintBone); // 가중치 도구: 메시를 고른 뒤 칠할 뼈
            // 검증용: --add-image 묶음 값 파일  (파일 고르기 창 없이 "그림 더하기"를 해요. 복사본에만 써요)
            int add = Array.IndexOf(args, "--add-image");
            if (add >= 0 && add + 3 < args.Length) s.AddImage(args[add + 1], args[add + 2], args[add + 3]);
            // 검증용: --flip 뼈  (지금 시각에 "이 뼈 좌우 뒤집기"를 눌러요. 복사본에만 써요)
            if (Arg(args, "--flip") is { } flipBone) s.ToggleFlip(flipBone);
            if (args.Contains("--select-keys") && s.Animation is { } a && s.Bone != null)
                s.SelectKeys(s.Rows().Where(r => r.Bone == s.Bone).SelectMany(r => EditorSession.KeyTimes(r.Find(a)).Select(k => new KeyRef(r, k))));
            if (Arg(args, "--type-time") is { } typed) s.TypeTime(double.Parse(typed, CultureInfo.InvariantCulture));   // 검증용: 시각 칸에 숫자를 적은 것처럼
        }

        // 창 내용에 배율을 곱해 "확대 150%" 화면을 흉내 내요.
        var host = new System.Windows.Controls.Border
        {
            Background = (Brush)Current.Resources["Bg"],
            Child = view,
            LayoutTransform = new ScaleTransform(scale, scale),
        };
        var px = new Size(w * scale, h * scale);
        host.Measure(px);
        host.Arrange(new Rect(px));
        host.UpdateLayout();
        host.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        host.UpdateLayout();

        var rtb = new RenderTargetBitmap((int)Math.Round(px.Width), (int)Math.Round(px.Height), 96, 96, PixelFormats.Pbgra32);
        rtb.Render(host);
        Directory.CreateDirectory(outDir);
        string name = Arg(args, "--name") ?? $"editor_{tab}_{size[0]}x{size[1]}_x{scale.ToString("0.##", CultureInfo.InvariantCulture)}";
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(Path.Combine(outDir, name + ".png"));
        encoder.Save(fs);
    }
}
