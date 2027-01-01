using Forge.Core;
using Godot;

namespace Forge.Mod;

// Built from stock Godot nodes so the mod remains a single DLL, without a PCK or script registration.
internal sealed class SettingsWindow(ForgeRuntime runtime, bool chinese, bool inRun)
{
    private static readonly Color Gold = new("f6d688"), Ivory = new("fff3dc"), Muted = new("b0c6c9");
    private static readonly Color Aqua = new("83e0d5"), Ink = new("131c26"), Edge = new("405867");
    private const Control.SizeFlags Grow = Control.SizeFlags.ExpandFill;
    private readonly ColorRect _shade = new() { Color = new Color("060912ae"), MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly Window _window = new() { Name = "NeowsCompanyOptions", Visible = false, Transient = true,
        Exclusive = true, Borderless = true, Unresizable = true, ProcessMode = Node.ProcessModeEnum.Always };
    private float _scale = 1;
    private int Px(int value) => Mathf.RoundToInt(value * _scale);
    private Vector2 Size(int width, int height) => new(Px(width), Px(height));
    private Label _status = null!;
    private readonly Texture2D _grip = SliderGrip();
    private readonly List<Func<ForgeConfig, ForgeConfig>> _edits = [];
    private readonly Dictionary<Mechanic, Button> _groups = new();
    private string T(string zh, string en) => chinese ? zh : en;

    private static StyleBoxFlat Surface(Color fill, Color stroke, int padding = 10, int radius = 7)
    {
        var style = new StyleBoxFlat { BgColor = fill, BorderColor = stroke, ContentMarginLeft = padding,
            ContentMarginRight = padding, ContentMarginTop = padding * .65f, ContentMarginBottom = padding * .65f };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(radius);
        return style;
    }

    private static Texture2D SliderGrip()
    {
        // The same cut amber shape is used on every slider, at the window's logical scale.
        using var image = Image.CreateEmpty(24, 32, false, Image.Format.Rgba8);
        var rim = new Color("9a552c");
        var light = new Color("ffdb79");
        var shade = new Color("d99037");
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 24; x++)
        {
            int edge = Math.Min(Math.Min(x, 23 - x), Math.Min(y, 31 - y) + 3 - Math.Abs(x - 12));
            if (edge >= 0) image.SetPixel(x, y, edge < 2 ? rim : edge < 4 || x < 7 ? light : x > 16 ? shade : Gold);
        }
        return ImageTexture.CreateFromImage(image);
    }

    private Label Text(string title, int size = 19, Color? color = null)
    {
        var label = new Label { Text = title, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", Px(size));
        label.AddThemeColorOverride("font_color", color ?? Ivory);
        return label;
    }

    private Button ActionButton(string title, bool primary = false) => StyledButton(title, primary, _scale);

    internal static Button StyledButton(string title, bool primary = false, float scale = 1)
    {
        int pad = Mathf.RoundToInt(15 * scale);
        var button = new Button { Text = title, CustomMinimumSize = new(0, 40 * scale) };
        button.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(18 * scale));
        button.AddThemeColorOverride("font_color", primary ? Ink : Ivory);
        button.AddThemeColorOverride("font_hover_color", Gold);
        button.AddThemeColorOverride("font_pressed_color", Gold);
        button.AddThemeStyleboxOverride("focus", Surface(Colors.Transparent, new("ceac69"), 0));
        button.AddThemeStyleboxOverride("normal", primary ? Surface(Gold, new("ffebac"), pad) : Surface(new("243442"), Edge, pad));
        button.AddThemeStyleboxOverride("hover", Surface(new("354858"), Gold, pad));
        button.AddThemeStyleboxOverride("pressed", Surface(new("21504f"), Aqua, pad));
        button.AddThemeStyleboxOverride("hover_pressed", Surface(new("295f5f"), Gold, pad));
        button.AddThemeStyleboxOverride("disabled", Surface(new("1a252f"), new("283a46"), pad));
        return button;
    }

    private static TNode Add<TNode>(Node owner, TNode node) where TNode : Node
    {
        owner.AddChild(node);
        return node;
    }

    private HBoxContainer Row(Node parent, int gap = 12)
    {
        var row = Add(parent, new HBoxContainer());
        row.AddThemeConstantOverride("separation", Px(gap));
        return row;
    }

    private VBoxContainer Column(Node parent, int gap = 10)
    {
        var box = Add(parent, new VBoxContainer { SizeFlagsHorizontal = Grow });
        box.AddThemeConstantOverride("separation", Px(gap));
        return box;
    }

    private PanelContainer Panel(Node parent, Color fill, Color edge, int padding)
    {
        var panel = Add(parent, new PanelContainer());
        panel.AddThemeStyleboxOverride("panel", Surface(fill, edge, Px(padding), Px(7)));
        return panel;
    }

    private void Note(Node parent, string title, Color? color = null)
    {
        var label = Add(parent, Text(title, 17, color ?? Muted));
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = Grow;
    }

    internal static SystemFont CreateFont() => new()
        { FontNames = ["Microsoft YaHei UI", "Noto Sans CJK SC", "PingFang SC", "Arial"] };

    internal void Open(Control menu)
    {
        _window.Title = T("涅奥的陪伴", "Neow’s Company");
        _window.Theme = new Theme { DefaultFontSize = 18, DefaultFont = CreateFont() };
        _window.CloseRequested += Close;
        _window.WindowInput += input =>
        {
            if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
            {
                _window.SetInputAsHandled();
                Close();
            }
        };
        try
        {
            menu.AddChild(_shade);
            _shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            menu.AddChild(_window);
            var screen = _window.IsEmbedded() ? menu.GetViewport().GetVisibleRect().Size : (Vector2)menu.GetWindow().Size;
            float scale = Math.Min(1.6f, Math.Min(screen.X / 1050, screen.Y / 780) * .92f);
            _window.PopupCentered((Vector2I)(new Vector2(1050, 780) * scale));
            // Rasterize text and lay out controls directly in window pixels, without stretching cached glyphs.
            _scale = Math.Min(_window.Size.X / 1050f, _window.Size.Y / 780f);
            _window.Theme.DefaultFontSize = Px(18);
            _status = Text("", 16, Aqua);
            Build();
        }
        catch { Close(); throw; }
    }

    private void Close()
    {
        _shade.QueueFree();
        _window.Hide();
        _window.QueueFree();
    }

    private void Build()
    {
        var config = runtime.Defaults;
        var frame = Panel(_window, Ink, Gold, 30);
        frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var body = Column(frame, 15);
        var header = Row(body);
        Add(header, Text("◆", 23, Aqua));
        Add(header, Text(T("涅奥的陪伴", "Neow’s Company"), 32, Gold));
        Add(header, Text(T("  /  模组设置", "  /  Settings"), 19, Muted)).SizeFlagsHorizontal = Grow;
        var toggle = Add(header, ActionButton(""));
        toggle.ToggleMode = true;
        void SetToggle(bool value) => toggle.Text = value ? T("◆  AI 奖励已开启", "◆  AI rewards on") : T("◇  AI 奖励已暂停", "◇  AI rewards paused");
        toggle.Toggled += SetToggle;
        toggle.ButtonPressed = config.Enabled;
        SetToggle(config.Enabled);
        _edits.Add(c => c with { Enabled = toggle.ButtonPressed });

        var tabs = Row(body, 8);
        var pages = Add(body, new Control { SizeFlagsVertical = Grow });
        var buttons = new List<Button>();
        var views = new List<ScrollContainer>();
        void Select(int index)
        {
            for (int i = 0; i < views.Count; i++)
            {
                buttons[i].SetPressedNoSignal(i == index);
                views[i].Visible = i == index;
            }
        }
        VBoxContainer Page(string name)
        {
            int index = views.Count;
            var tab = Add(tabs, ActionButton(name));
            tab.SizeFlagsHorizontal = Grow;
            tab.ToggleMode = true;
            tab.Pressed += () => Select(index);
            buttons.Add(tab);
            var view = Add(pages, new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true });
            view.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            views.Add(view);
            return Column(view, 12);
        }

        var rules = Page(T("玩法", "Gameplay"));
        var mechanics = Page(T("机制", "Mechanics"));
        var api = Page(T("模型服务", "Provider"));
        var advanced = Page(T("请求与日志", "Requests & logs"));
        if (inRun && runtime.CurrentRun is { } current)
        {
            var info = Column(Panel(rules, new("183336"), new("33716e"), 16), 5);
            Add(info, Text(T("本局规则  ·  续局时保持不变", "Current run  ·  Restored on continue"), 19, Aqua));
            Note(info, $"{ModeNames()[(int)current.Mechanics.Mode]}   ·   {current.ActiveStyle}   ·   {TimingNames()[(int)current.GenerationTiming]}   ·   " +
                T($"每次 {current.GeneratedCardsPerReward} 张", $"{current.GeneratedCardsPerReward} per reward"));
            if (runtime.CurrentMechanics() is { } active)
            {
                var names = Groups().Where(g => active.Enabled.HasFlag(g.Id)).Select(g => g.Title).ToArray();
                Note(info, T("当前机制    ", "Active groups    ") + (names.Length == 0 ? T("仅通用", "General only") : string.Join("  ·  ", names)), Gold);
            }
        }
        Note(rules, T("下局生效    以下规则会随新冒险保存。继续游戏时沿用原有规则。", "Next run    Continuing a saved game keeps its original rules."), Gold);
        Number(rules, T("每次奖励的生成牌数", "Cards per reward"), config.GeneratedCardsPerReward, 0, 3, (c, n) => c with { GeneratedCardsPerReward = n });
        Choice(rules, T("生成时机", "Generation timing"), TimingNames(), (int)config.GenerationTiming,
            (c, n) => c with { GenerationTiming = (GenerationTiming)n });
        string[] styles = config.Styles.Keys.ToArray();
        Choice(rules, T("设计风格", "Design style"), styles, Array.IndexOf(styles, config.ActiveStyle), (c, n) => c with { ActiveStyle = styles[n] });
        Number(rules, T("候选池容量", "Candidate pool capacity"), config.CandidatePoolCapacity, 3, 100, (c, n) => c with { CandidatePoolCapacity = n });
        Note(rules, T("保存后暂停会取消待处理请求，停止追加 AI 奖励。恢复后从下一场战斗开始请求，已有卡牌仍可使用。",
            "Saving with rewards paused cancels pending requests. Resume for new requests next combat. Existing cards remain playable."));
        Mechanics(mechanics, config.Mechanics);
        Provider(api, config.Provider);
        Advanced(advanced, config);
        Select(0);

        Add(body, new ColorRect { Color = Edge, CustomMinimumSize = Size(0, 1) });
        var footer = Row(body);
        var reload = Add(footer, ActionButton(T("重新读取配置", "Reload file")));
        reload.TooltipText = T("读取 config.json 并放弃未保存的修改", "Load config.json and discard unsaved edits");
        Add(footer, _status).SizeFlagsHorizontal = Grow;
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Add(footer, ActionButton(T("取消", "Cancel"))).Pressed += Close;
        var save = Add(footer, ActionButton(T("保存并应用", "Save & apply"), true));
        string? confirmedUrl = null;
        save.Pressed += () => Attempt(() =>
        {
            var next = _edits.Aggregate(config, (draft, update) => update(draft));
            next.Validate();
            if (next.Provider.BaseUrl != config.Provider.BaseUrl && confirmedUrl != next.Provider.BaseUrl
                && !string.IsNullOrEmpty(config.Provider.ResolveKey()))
            {
                confirmedUrl = next.Provider.BaseUrl;
                Select(2);
                _status.Text = T("现有密钥将发送到新地址。请核对后再次保存。", "Your key will go to the new URL. Check it and save again.");
                return;
            }
            runtime.SaveConfig(next);
            Close();
        });
        reload.Pressed += () => Attempt(() =>
        {
            runtime.ReloadConfig();
            footer.RemoveChild(_status);
            _window.RemoveChild(frame);
            frame.QueueFree();
            _edits.Clear();
            _groups.Clear();
            Build();
            _status.Text = T("已读取 config.json", "Reloaded config.json");
        });
        buttons[0].GrabFocus();
    }

    private void Attempt(Action action)
    {
        try { action(); }
        catch (FormatException) { _status.Text = T("请检查服务地址、模型、温度（0–2）和配置值。", "Check URL, model, temperature (0–2) and settings."); }
        catch (InvalidOperationException) { _status.Text = T("文件已变更，请先重新读取。", "File changed. Reload first."); }
        catch (Exception) { _status.Text = T("操作失败，请检查设置值、配置文件和写入权限。", "Check values, config.json and permissions."); }
    }

    private string[] TimingNames() => [T("战斗中预生成", "Prefetch"), T("结算时等待", "Wait on reward")];
    private string[] ModeNames() => [T("自动", "Automatic"), T("自定义扩展", "Custom + expansion"), T("完全自定义", "Custom only")];

    private HBoxContainer Field(Node page, string title)
    {
        var row = Row(Panel(page, new("1c2935"), new("2a3d49"), 12));
        Add(row, Text(title)).SizeFlagsHorizontal = Grow;
        return row;
    }

    private void Number(Node page, string title, int value, int min, int max, Func<ForgeConfig, int, ForgeConfig> change)
    {
        var row = Field(page, title);
        var slider = Add(row, new HSlider { MinValue = min, MaxValue = max, Step = 1, Value = value,
            CustomMinimumSize = Size(245, 30), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        foreach (string icon in new[] { "grabber", "grabber_highlight" }) slider.AddThemeIconOverride(icon, _grip);
        var track = Surface(new("0c151e"), Edge, 3, 3);
        track.ContentMarginTop = track.ContentMarginBottom = Px(5);
        slider.AddThemeStyleboxOverride("slider", track);
        slider.AddThemeStyleboxOverride("grabber_area", Surface(new("3f918b"), Aqua, 3, 3));
        var number = Add(row, new SpinBox { MinValue = min, MaxValue = max, Step = 1, Value = value, CustomMinimumSize = Size(128, 36) });
        slider.Share(number);
        _edits.Add(c => change(c, (int)number.Value));
    }

    private OptionButton Choice(Node page, string title, string[] labels, int selected, Func<ForgeConfig, int, ForgeConfig> change)
    {
        var choice = Add(Field(page, title), new OptionButton { CustomMinimumSize = Size(385, 38), FitToLongestItem = false });
        foreach (string label in labels) choice.AddItem(label);
        choice.Selected = selected;
        _edits.Add(c => change(c, choice.Selected));
        return choice;
    }

    private void Flag(Node page, string title, bool value, Func<ForgeConfig, bool, ForgeConfig> change)
    {
        var check = Add(Field(page, title), new CheckButton { ButtonPressed = value, CustomMinimumSize = Size(68, 36) });
        _edits.Add(c => change(c, check.ButtonPressed));
    }

    private (Mechanic Id, string Title, string Tip)[] Groups() =>
    [
        (Mechanic.Poison, T("毒", "Poison"), T("施加中毒、读取层数", "Apply and count Poison")),
        (Mechanic.Shiv, T("小刀", "Shiv"), T("小刀与小刀标签", "Shivs and their tag")),
        (Mechanic.Sly, T("奇巧", "Sly"), T("奇巧与弃牌触发收益，普通弃牌始终可用", "Sly and discard triggers. Ordinary discard is always available.")),
        (Mechanic.Stars, T("星", "Stars"), T("星费用、星 X 费、获得与消耗", "Star costs, gain and spending")),
        (Mechanic.Forge, T("铸造", "Forge"), T("君王之剑与铸造事件，不含星费用", "Sovereign Blade and Forge events, independent of Stars")),
        (Mechanic.Generation, T("生成协同", "Generation"), T("仆从与碎屑，普通生成和变化始终可用", "Minions and Debris. Basic creation and transformation stay available.")),
        (Mechanic.Osty, T("奥斯提", "Osty"), T("召唤与奥斯提攻击", "Summon and Osty attacks")),
        (Mechanic.Soul, T("灵魂", "Soul"), T("灵魂与相关收益", "Souls and their payoffs")),
        (Mechanic.Doom, T("灾厄", "Doom"), T("施加灾厄、读取层数", "Apply and count Doom")),
        (Mechanic.Orbs, T("充能球", "Orbs"), T("球位、集中、生成与激发", "Slots, Focus, channel and evoke")),
        (Mechanic.Status, T("状态牌", "Status"), T("状态牌生成、筛选与燃料", "Create and filter statuses, create Fuel")),
        (Mechanic.Melodies, T("旋律", "Melodies"), T("哇、啾、叽与旋律事件", "Wah, Cho, Ki and Melody events")),
        (Mechanic.Emotions, T("情绪", "Emotions"), T("喜悦与悲伤", "Joy and Sadness")),
        (Mechanic.Stretch, T("拉伸", "Stretch"), T("强化下一张提供格挡的牌", "Boost the next card granting Block")),
        (Mechanic.Archery, T("箭矢", "Archery"), T("射箭、箭位、插箭、拔箭与瞄准", "Shoot, slots, impale, dislodge and Aim")),
        (Mechanic.Tarot, T("塔罗", "Tarot"), T("生成和筛选神话形态的塔罗牌", "Generate and filter Mythic Form Tarot cards"))
    ];

    private void Mechanics(Node page, MechanicsConfig initial)
    {
        var mode = Choice(page, T("下局机制模式", "Mode for new runs"), ModeNames(), (int)initial.Mode,
            (c, n) => c with { Mechanics = new() { Mode = (MechanicsMode)n, Enabled = _groups.Where(g => g.Value.ButtonPressed).Select(g => g.Key).ToArray() } });
        var help = Add(page, Text("", 17, Muted));
        help.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var toolbar = Row(page);
        var count = Add(toolbar, Text("", 19, Gold));
        count.SizeFlagsHorizontal = Grow;
        var all = Add(toolbar, ActionButton(T("全部开启", "Select all")));
        var none = Add(toolbar, ActionButton(T("全部关闭", "Clear all")));
        var groups = Groups();
        foreach (var (mask, title, color) in new[]
        {
            (Mechanic.Silent, T("静默猎手", "Silent"), "9bd399"),
            (Mechanic.Regent, T("储君", "Regent"), "f0bc72"),
            (Mechanic.Necrobinder, T("亡灵契约师", "Necrobinder"), "d7a8ef"),
            (Mechanic.Defect, T("故障机器人", "Defect"), "86c9fa"),
            (Mechanic.Fool, T("愚者", "Fool"), "f1d981")
        })
        {
            var row = Row(Panel(page, new("1c2935"), new("314353"), 12), 9);
            Add(row, Text(title, 19, new Color(color))).CustomMinimumSize = Size(165, 40);
            foreach (var group in groups.Where(g => mask.HasFlag(g.Id)))
            {
                var button = Add(row, ActionButton(group.Title));
                button.CustomMinimumSize = Size(mask == Mechanic.Fool ? 148 : 188, 42);
                button.ToggleMode = true;
                button.TooltipText = group.Tip;
                button.ButtonPressed = initial.Enabled.Contains(group.Id);
                _groups.Add(group.Id, button);
                button.Toggled += _ => Refresh();
            }
        }
        Note(page, T("悬停可查看各组能力。通用攻防、抽牌、普通弃牌、生成和变化始终开放。",
            "Hover for details. Basic attacks, defense, draw, discard, creation and transformation are always available."));
        void Refresh()
        {
            bool auto = mode.Selected == 0;
            help.Text = mode.Selected switch
            {
                0 => T("角色自带全部专属机制。原生牌按效果扩展，棱彩宝石开启全部机制。", "Start with your character’s groups. Native cards expand them. Prismatic Gem unlocks all."),
                1 => T("以勾选项代替角色默认组，再根据原生牌和棱彩宝石扩展。初始牌组也参与判断。", "Replace character defaults with your selection. Native cards (including starters) and Prismatic Gem still expand it."),
                _ => T("严格采用勾选项，忽略角色、牌组和棱彩宝石。全部关闭时仅保留通用能力。", "Ignore character, deck and relics. Clear all for general mechanics only.")
            };
            int n = _groups.Values.Count(b => b.ButtonPressed);
            count.Text = auto ? T("自动判定  ·  手动选择已保留", "Automatic  ·  Manual choices retained") : T($"已选 {n} / {groups.Length} 组", $"{n} / {groups.Length} groups selected");
            all.Disabled = none.Disabled = auto;
            foreach (var g in groups)
            {
                var button = _groups[g.Id];
                button.Disabled = auto;
                button.Text = (button.ButtonPressed ? "◆  " : "◇  ") + g.Title;
            }
        }
        void SetAll(bool pressed)
        {
            foreach (var button in _groups.Values) button.SetPressedNoSignal(pressed);
            Refresh();
        }
        all.Pressed += () => SetAll(true);
        none.Pressed += () => SetAll(false);
        mode.ItemSelected += _ => Refresh();
        Refresh();
    }

    private void Provider(Node page, ProviderConfig provider)
    {
        Note(page, T("下一次请求生效    已发出的请求会沿用原模型。密钥仅从配置文件或环境变量读取。",
            "Next request    In-flight requests keep their provider. Keys come from config.json or the environment."), Gold);
        Add(page, Text(string.IsNullOrEmpty(provider.ResolveKey()) ? T("◇  未配置密钥", "◇  No API key configured")
            : T("◆  已配置密钥", "◆  API key configured"), 17, Aqua));
        LineEdit Input(string title, string value) => Add(Field(page, title), new LineEdit
            { Text = value, CustomMinimumSize = Size(575, 38), ClearButtonEnabled = true });
        var url = Input(T("服务地址", "API base URL"), provider.BaseUrl);
        var model = Input(T("模型名称", "Model"), provider.Model);
        var temperature = Input(T("温度（留空使用服务默认值）", "Temperature (blank for default)"),
            provider.Temperature?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "");
        _edits.Add(c => c with { Provider = c.Provider with
        {
            BaseUrl = url.Text.Trim(), Model = model.Text.Trim(),
            Temperature = string.IsNullOrWhiteSpace(temperature.Text) ? null :
                double.Parse(temperature.Text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)
        } });
        Flag(page, T("发送温度参数", "Include temperature"), provider.IncludeTemperature, (c, b) => c with { Provider = c.Provider with { IncludeTemperature = b } });
        Number(page, T("超时（秒）", "Timeout (seconds)"), provider.TimeoutSeconds, 1, 120, (c, n) => c with { Provider = c.Provider with { TimeoutSeconds = n } });
        Number(page, T("最大输出 Token", "Max output tokens"), provider.MaxTokens, 128, 32768, (c, n) => c with { Provider = c.Provider with { MaxTokens = n } });
        Note(page, T("请只填写可信地址。后续请求会将现有密钥和游戏状态发送到该地址。", "Use a trusted URL. Future requests send your configured key and game state there."), Gold);
    }

    private void Advanced(Node page, ForgeConfig c)
    {
        Note(page, T("下一场战斗生效    记录可能包含牌组、提示词和模型输出。", "Next combat    Logs can contain deck information, prompts and model output."), Gold);
        Number(page, T("每场最多请求次数", "Requests per combat"), c.MaxRequestsPerCombat, 1, 10, (x, n) => x with { MaxRequestsPerCombat = n });
        Number(page, T("最小请求间隔（秒）", "Minimum interval (seconds)"), c.PrefetchMinimumIntervalSeconds, 1, 300, (x, n) => x with { PrefetchMinimumIntervalSeconds = n });
        Number(page, T("提示词历史条数", "History entries"), c.PromptHistoryLimit, 0, 1000, (x, n) => x with { PromptHistoryLimit = n });
        Number(page, T("提示词字符上限", "Prompt character limit"), c.MaxPromptCharacters, 4000, 200000, (x, n) => x with { MaxPromptCharacters = n });
        Flag(page, T("记录生成日志", "Record generation"), c.RecordGeneration, (x, b) => x with { RecordGeneration = b });
        Flag(page, T("日志包含完整提示词", "Include full prompts"), c.RecordGenerationPrompts, (x, b) => x with { RecordGenerationPrompts = b });
        Flag(page, T("日志包含推理内容", "Include reasoning"), c.RecordGenerationReasoning, (x, b) => x with { RecordGenerationReasoning = b });
    }
}
