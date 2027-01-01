using Forge.Core;
using Godot;

namespace Forge.Mod;

internal static class SettingsShortcut
{
    private sealed record Placement(float X, float Y);

    private static Texture2D? _portrait;

    internal static byte[] ReadPortrait()
    {
        using var stream = typeof(SettingsShortcut).Assembly.GetManifestResourceStream("NeowsCompany.Assets.neow-girl-ciallo-v10.png")
            ?? throw new InvalidOperationException("Missing Neow portrait.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static Texture2D LoadPortrait()
    {
        using var image = new Image();
        if (image.LoadPngFromBuffer(ReadPortrait()) != Error.Ok)
            throw new InvalidOperationException("Cannot decode Neow portrait.");
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    internal static Control Attach(Control menu, ForgeRuntime runtime, bool chinese, string path, Action open)
    {
        string T(string zh, string en) => chinese ? zh : en;
        var portrait = _portrait ??= LoadPortrait();
        var button = new TextureRect
        {
            Name = "NeowsCompanySettings",
            Texture = portrait,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = new(128, MathF.Round(128f * portrait.GetHeight() / portrait.GetWidth())),
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = T("左键拖动，右键打开菜单", "Drag to move, right-click for options")
        };
        menu.AddChild(button);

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
                ? new Vector2(0, travel.Y)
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
        var popup = new PopupMenu
        {
            Theme = new Theme { DefaultFont = SettingsWindow.CreateFont(), DefaultFontSize = 18 },
            HideOnCheckableItemSelection = false
        };
        button.AddChild(popup);
        string toggle = T("开启生成", "Enable generation");
        popup.AddCheckItem(toggle);
        popup.AddItem(T("打开设置", "Open settings"));
        popup.AddSeparator();
        popup.AddItem(T("恢复位置", "Reset position"));
        popup.IndexPressed += index => Bootstrap.Safe(() =>
        {
            switch (index)
            {
                case 0:
                    var config = runtime.Defaults;
                    try
                    {
                        runtime.SaveConfig(config with { Enabled = !config.Enabled });
                        popup.SetItemChecked(0, runtime.Defaults.Enabled);
                    }
                    catch
                    {
                        popup.SetItemText(0, T("保存失败，请在设置中重新读取配置", "Save failed. Reload file in settings."));
                        popup.SetItemDisabled(0, true);
                        throw;
                    }
                    break;
                case 1:
                    open();
                    break;
                case 3:
                    saved = null;
                    Layout();
                    File.Delete(path);
                    break;
            }
        });
        button.VisibilityChanged += () =>
        {
            if (button.IsVisibleInTree()) return;
            start = null;
            popup.Hide();
        };
        button.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } && start is null)
            {
                popup.SetItemText(0, toggle);
                popup.SetItemDisabled(0, false);
                popup.SetItemChecked(0, runtime.Defaults.Enabled);
                popup.ResetSize();
                popup.Position = (Vector2I)button.GetScreenPosition() - new Vector2I(0, popup.Size.Y);
                popup.Popup();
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
