using Forge.Core;
using Godot;

namespace Forge.Mod;

internal static class SettingsShortcut
{
    private sealed record Placement(float X, float Y);

    internal static Button Attach(Control menu, bool main, bool chinese, string path, Action open)
    {
        var button = SettingsWindow.StyledButton(chinese ? "涅奥的陪伴  ·  设置" : "Neow’s Company  ·  Settings");
        button.Name = "NeowsCompanySettings";
        button.CustomMinimumSize = new(248, 54);
        button.AddThemeFontOverride("font", SettingsWindow.CreateFont());
        button.AddThemeFontSizeOverride("font_size", 20);
        button.TooltipText = chinese ? "左键拖动位置，右键复位" : "Drag to move, right-click to reset";
        menu.AddChild(button);
        button.ResetSize();

        Placement? saved = null;
        Bootstrap.Safe(() =>
        {
            if (File.Exists(path)) saved = Wire.Decode<Placement>(File.ReadAllText(path));
        });
        // Store fractions of the available travel, so the whole button stays on screen after resizing.
        Vector2 Travel() => (menu.Size - button.Size).Max(Vector2.Zero).Floor();
        void Layout()
        {
            var travel = Travel();
            var position = saved is null
                ? new Vector2(travel.X - 48, menu.Size.Y * (main ? 0.79f : 0.5f) - button.Size.Y / 2)
                : new Vector2(saved.X, saved.Y) * travel;
            button.Position = position.Clamp(Vector2.Zero, travel).Round();
        }
        menu.Resized += Layout;
        button.TreeExiting += () => menu.Resized -= Layout;
        button.Resized += Layout;
        Layout();

        Vector2? start = null;
        Vector2 origin = default;
        bool dragging = false;
        button.Pressed += () =>
        {
            if (!dragging) Bootstrap.Safe(open);
        };
        button.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } && start is null)
            {
                saved = null;
                Layout();
                Bootstrap.Safe(() => File.Delete(path));
            }
            else if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
            {
                if (click.Pressed)
                {
                    origin = button.Position;
                    start = origin + click.Position;
                    dragging = false;
                }
                else
                {
                    start = null;
                    if (!dragging) return;
                    // Keep the release from also activating the native Button.
                    Callable.From(() => dragging = false).CallDeferred();
                    var fraction = button.Position / Travel().Max(Vector2.One);
                    saved = new(fraction.X, fraction.Y);
                    Bootstrap.Safe(() => AtomicStore.Write(path, saved));
                }
            }
            else if (input is InputEventMouseMotion motion && start is { } anchor && motion.ButtonMask.HasFlag(MouseButtonMask.Left))
            {
                var delta = button.Position + motion.Position - anchor;
                if (!dragging && delta.Length() < 6) return;
                dragging = true;
                button.Position = (origin + delta).Clamp(Vector2.Zero, Travel()).Round();
            }
        };
        return button;
    }
}
