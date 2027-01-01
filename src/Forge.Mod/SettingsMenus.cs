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
        if (Bootstrap.Runtime is not { } runtime) return;
        var button = SettingsShortcut.Attach(menu, runtime, chinese, runtime.SettingsButtonPath(main), () =>
        {
            if (!menu.HasNode("NeowsCompanyOptions"))
                new SettingsWindow(runtime, chinese, !main).Open(menu);
        });
        button.Visible = visibility.Visible;
        visibility.VisibilityChanged += () => button.Visible = visibility.Visible;
    });
}
