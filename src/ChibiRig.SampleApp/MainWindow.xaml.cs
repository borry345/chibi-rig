using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ChibiRig.Wpf;

namespace ChibiRig.SampleApp;

public partial class MainWindow : Window
{
    public MainWindow(ChibiCharacter character)
    {
        InitializeComponent();
        Chibi.Character = character;
        MouseLeftButtonDown += (_, _) => DragMove();   // 캐릭터를 끌어 옮기기
        ContextMenu = BuildMenu(character);            // 오른쪽 클릭
    }

    public ChibiView View => Chibi;

    private ContextMenu BuildMenu(ChibiCharacter character)
    {
        var menu = new ContextMenu();

        var motions = new MenuItem { Header = "동작" };
        motions.Items.Add(Item("없음 (공통 동작만)", () => Chibi.AnimationName = null));
        foreach (string name in character.Animations.Keys)
            motions.Items.Add(Item(name, () => Chibi.AnimationName = name));
        menu.Items.Add(motions);

        // 바꿔 끼우기 묶음마다 메뉴 하나: 캐릭터에 무엇이 있든 코드를 고치지 않아요.
        foreach (var (group, values) in character.Swaps)
        {
            var swap = new MenuItem { Header = group };
            swap.Items.Add(Item("동작에 맡기기", () => Chibi.Player?.SetSwap(group, null)));
            foreach (string value in values.Keys)
                swap.Items.Add(Item(value, () => Chibi.Player?.SetSwap(group, value)));
            menu.Items.Add(swap);
        }

        menu.Items.Add(Item("좌우 반전", () => Chibi.FacingRight = !Chibi.FacingRight));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("끝내기", Close));
        return menu;
    }

    private static MenuItem Item(string header, Action click)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => click();
        return item;
    }
}
