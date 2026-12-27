using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;

namespace Forge.Mod;

internal static class SettingsMenus
{
    // Keep optional UI patch failures independent from card registration and saved games.
    internal static void Install(Harmony harmony)
    {
        foreach (var type in new[] { typeof(NMainMenu), typeof(NPauseMenu) })
            Bootstrap.Safe(() => harmony.Patch(AccessTools.DeclaredMethod(type, "_Ready"),
                postfix: new HarmonyMethod(typeof(SettingsMenus), nameof(Attach))));
    }

    private static void Attach(Control __instance) => Bootstrap.Safe(() =>
    {
        var menu = __instance;
        bool main = menu is NMainMenu;
        var visibility = main ? menu.GetNodeOrNull<Control>("MainMenuTextButtons") ?? menu : menu;
        bool chinese = LocManager.Instance?.Language is "zhs" or "zht";
        var button = SettingsWindow.StyledButton(chinese ? "涅奥的陪伴  ·  设置" : "Neow’s Company  ·  Settings");
        button.Name = "NeowsCompanySettings";
        button.CustomMinimumSize = new(248, 54);
        menu.AddChild(button);
        button.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterRight);
        button.OffsetRight = -48;
        button.OffsetLeft = -48 - Math.Max(button.GetCombinedMinimumSize().X, 248);
        button.AnchorTop = button.AnchorBottom = main ? 0.79f : 0.50f;
        button.OffsetTop = -27;
        button.OffsetBottom = 27;
        button.Visible = visibility.Visible;
        visibility.VisibilityChanged += () => button.Visible = visibility.Visible;
        button.Pressed += () => Bootstrap.Safe(() =>
        {
            if (Bootstrap.Runtime is { } runtime && !menu.HasNode("NeowsCompanyOptions"))
                new SettingsWindow(runtime, chinese, !main).Open(menu);
        });
    });
}
