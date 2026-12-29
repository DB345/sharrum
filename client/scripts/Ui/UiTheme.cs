using Godot;

namespace Meridian.Client.Ui;

/// <summary>
/// The one look shared by every screen: a palette, the Inter typeface and styles for panels, buttons, tabs, lists,
/// scroll bars and tooltips. <see cref="Apply"/> makes it the default every control inherits; panels only add
/// their accent colour (<see cref="Window"/>). The map keeps the engine's own font, which its fitted labels are measured
/// against.
/// </summary>
public static class UiTheme
{
    /// <summary>Long text in a table takes more lines instead of pushing the panel off the screen.</summary>
    public static void Fold(Label l)
    {
        if (l.Text.Length > 0 && (char.IsDigit(l.Text[0]) || "$+−-≈".Contains(l.Text[0])))
            l.HorizontalAlignment = HorizontalAlignment.Right;
        if (l.Text.Length <= 30 || l.AutowrapMode != TextServer.AutowrapMode.Off) return;
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(l.Text.Length > 60 ? 235 : 180, 0);
        l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
    }

    public static readonly Color Base = new("071320");
    public static readonly Color Surface = new("102235");
    public static readonly Color Raised = new("193249");
    public static readonly Color RaisedHover = new("294358");
    public static readonly Color Line = new("304961");
    public static readonly Color Text = new("f6efdd");
    public static readonly Color Muted = new("a3b5c2");
    public static readonly Color Faint = new("8797a9");
    public static readonly Color Gold = new("e4be75");
    public static readonly Color Blue = new("5ea8e0");
    public static readonly Color Green = new("6cc58a");
    public static readonly Color Red = new("e0675c");
    public static readonly Color Amber = new("e3a14a");

    internal static readonly Color Action = new("1d364b");
    internal static readonly Color ActionHover = new("31526d");
    internal static readonly Color AgesBlue25 = new("24405a");
    internal static readonly Color AgesBlue29 = new("3a4a5a");
    internal static readonly Color AgesBlue9 = new("0a1826");
    internal static readonly Color AiOverlayBlue68 = new("91b4ca");
    internal static readonly Color AiOverlayGold71 = new("f4cf76");
    internal static readonly Color AiOverlayIce72 = new("93dcd4");
    internal static readonly Color AtlasBlue21 = new("21384aef");
    internal static readonly Color AtlasBlue40 = new("416889");
    internal static readonly Color AtlasBlue7 = new("06111ff5");
    internal static readonly Color AtlasBlue8 = new("07142100");
    internal static readonly Color AtlasBlue9 = new("091524");
    internal static readonly Color TitleVeil = new("091523a8");
    internal static readonly Color TitleButton = new("091623cc");
    internal static readonly Color AtlasBlue9S70 = new("071528ed");
    internal static readonly Color AtlasGold51 = new("ac94586b");
    internal static readonly Color BattlesBlue51 = new("438cc2");
    internal static readonly Color BattlesBlue76 = new("88cafe");
    internal static readonly Color BattlesOrange59 = new("ce805e");
    internal static readonly Color BattlesOrange73 = new("f4a180");
    internal static readonly Color Card = new("122539");
    internal static readonly Color CardAccent = new("1d3446");
    internal static readonly Color CardHighlight = new("d9b473");
    internal static readonly Color CardLine = new("28445b");
    internal static readonly Color Copper = new("ffa279");
    internal static readonly Color CorporationNavy82 = new(0.75f, 0.8f, 0.9f);
    internal static readonly Color CorporationWhite100Alpha70 = new(1, 1, 1, 0.7f);
    internal static readonly Color DeskBlue12 = new("101f2f");
    internal static readonly Color DeskBlue22 = new("263b4c");
    internal static readonly Color DeskBlue25 = new("2a4353");
    internal static readonly Color DeskBlue31 = new("355269");
    internal static readonly Color DeskGold89 = new("fff1c6");
    internal static readonly Color DeskOchre59 = new("d6a459");
    internal static readonly Color DiplomacyBlue78 = new(0.55f, 0.8f, 1f);
    internal static readonly Color DiplomacyGrey90 = new(0.9f, 0.9f, 0.9f);
    internal static readonly Color DiplomacyOchre75 = new(1f, 0.75f, 0.5f);
    internal static readonly Color DiplomacyOchre75S100 = new(1f, 0.7f, 0.5f);
    internal static readonly Color DiplomacyOrange70 = new(1, 0.5f, 0.4f);
    internal static readonly Color DiplomacyOrange75 = new(1f, 0.6f, 0.5f);
    internal static readonly Color DiplomacyRed70 = new(1f, 0.45f, 0.4f);
    internal static readonly Color EnergyAzure80 = new(0.65f, 0.87f, 0.95f);
    internal static readonly Color FlagViewBlack0Alpha40 = new(0, 0, 0, 0.4f);
    internal static readonly Color FlagViewBlack0Alpha60 = new(0, 0, 0, 0.6f);
    internal static readonly Color HarbourBlue12 = new("0c2233");
    internal static readonly Color HarbourBlue36 = new("376581");
    internal static readonly Color HarbourGold83 = new("ffe6aa");
    internal static readonly Color HarbourOchre69 = new("ffaf62");
    internal static readonly Color HarbourOchre74 = new("f1c787");
    internal static readonly Color HarbourOrange41 = new("904e41");
    internal static readonly Color HudAzure77 = new("9fd3ea");
    internal static readonly Color HudRed70 = new(1, 0.4f, 0.4f);
    internal static readonly Color LedgerWhite100Alpha60 = new(1, 1, 1, 0.6f);
    internal static readonly Color MilitaryOrange82 = new(0.9f, 0.8f, 0.75f);
    internal static readonly Color MinistriesBlue22 = new("23374b");
    internal static readonly Color MinistriesBlue77 = new("8ac5fe");
    internal static readonly Color MinistriesBlue8 = new("081421");
    internal static readonly Color Office = new("091727fc");
    internal static readonly Color Parchment = new("f4d89a");
    internal static readonly Color PerfOverlayBlue8Alpha82 = new(0.04f, 0.07f, 0.12f, 0.82f);
    internal static readonly Color PerfOverlayGold62 = new("ffd23f");
    internal static readonly Color PerfOverlayMint75 = new("9be59b");
    internal static readonly Color PerfOverlayRed68 = new("ff6a5a");
    internal static readonly Color PoliticsGold70 = new(1f, 0.85f, 0.4f);
    internal static readonly Color PoliticsGrey70 = new(0.7f, 0.7f, 0.7f);
    internal static readonly Color PoliticsOchre70 = new(1f, 0.75f, 0.4f);
    internal static readonly Color Positive = new("74ddbf");
    internal static readonly Color Primary = new("654822");
    internal static readonly Color PrimaryHover = new("815c2e");
    internal static readonly Color Scrim = new("030b1438");
    internal static readonly Color Secondary = new("b2c6d6");
    internal static readonly Color TechBlue80 = new(0.6f, 0.85f, 1f);
    internal static readonly Color TechGrey52 = new(0.5f, 0.5f, 0.55f);
    internal static readonly Color TechMint70 = new(0.55f, 0.85f, 0.55f);
    internal static readonly Color TechOchre70 = new("edb877");
    internal static readonly Color TooltipsMint70 = new(0.55f, 0.9f, 0.5f);
    internal static readonly Color TopBarBlue48 = new(0.25f, 0.45f, 0.7f);
    internal static readonly Color TopBarGold45 = new(0.8f, 0.55f, 0.1f);
    internal static readonly Color TopBarJade40 = new(0.2f, 0.6f, 0.3f);
    internal static readonly Color TopBarRed44 = new(0.75f, 0.15f, 0.12f);
    internal static readonly Color TopBarWhite100Alpha45 = new(1, 1, 1, 0.45f);
    internal static readonly Color TradeOrange72 = new(1f, 0.65f, 0.45f);
    internal static readonly Color TutorialGold68 = new(1f, 0.84f, 0.35f);

    public const int FontSize = 15;
    public const int SmallFontSize = 13;
    public const int TitleFontSize = 17;

    public static Font Regular { get; private set; } = null!;
    public static Font Bold { get; private set; } = null!;

    /// <summary>
    /// Builds the theme and merges it into the engine's default theme, which every control falls back to wherever it
    /// sits (themes set on a window do not reach controls under a CanvasLayer).
    /// </summary>
    public static void Apply()
    {
        var file = GD.Load<FontFile>("res://fonts/Inter.ttf");
        file.Fallbacks = new Godot.Collections.Array<Font> { ThemeDB.FallbackFont };
        Regular = Weight(file, 440);
        Bold = Weight(file, 620);
        ThemeDB.GetDefaultTheme().MergeWith(Build());
    }

    private static Font Weight(FontFile file, int weight)
    {
        var v = new FontVariation { BaseFont = file };
        v.VariationOpentype = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), weight } };
        return v;
    }

    public static StyleBoxFlat Box(Color bg, Color? border = null, int radius = 6, int border_w = 1, float mx = 10, float my = 6)
    {
        var s = new StyleBoxFlat { BgColor = bg, BorderColor = border ?? bg, AntiAliasing = true };
        s.SetCornerRadiusAll(radius);
        s.SetBorderWidthAll(border is null ? 0 : border_w);
        s.ContentMarginLeft = s.ContentMarginRight = mx;
        s.ContentMarginTop = s.ContentMarginBottom = my;
        return s;
    }

    /// <summary>A floating window: dark surface, soft shadow and a thin accent line along the top.</summary>
    public static StyleBoxFlat Window(Color accent, float margin = 14)
    {
        var s = Box(new Color(Surface, 0.97f), Line, 8, 1, margin, margin - 2);
        s.BorderWidthTop = 2;
        s.ShadowColor = new Color("01071090");
        s.ShadowSize = 16;
        s.ShadowOffset = new Vector2(0, 4);
        // StyleBoxFlat has one border colour: tint it towards the accent, which shows most on the thicker top edge
        s.BorderColor = Line.Lerp(accent, 0.55f);
        return s;
    }

    /// <summary>A docked strip (top bar, bottom bar): no rounding, one edge line.</summary>
    public static StyleBoxFlat Strip(bool top)
    {
        var s = new StyleBoxFlat { BgColor = new Color(Base, 0.93f), BorderColor = Line };
        if (top) s.BorderWidthBottom = 1; else s.BorderWidthTop = 1;
        s.ContentMarginLeft = s.ContentMarginRight = 10;
        s.ContentMarginTop = s.ContentMarginBottom = 4;
        s.ShadowColor = new Color(0, 0, 0, 0.3f);
        s.ShadowSize = 6;
        return s;
    }

    /// <summary>Sets a label to the muted caption style.</summary>
    public static T Caption<T>(T c) where T : Control
    {
        c.AddThemeColorOverride("font_color", Muted);
        c.AddThemeFontSizeOverride("font_size", SmallFontSize);
        return c;
    }

    /// <summary>Panel heading: bold, larger, gold unless told otherwise.</summary>
    public static Label Title(Label l, Color? color = null)
    {
        l.AddThemeFontOverride("font", Bold);
        l.AddThemeFontSizeOverride("font_size", TitleFontSize);
        l.AddThemeColorOverride("font_color", color ?? Gold);
        return l;
    }

    /// <summary>The quiet "Close (key)" button every panel has at its top right.</summary>
    public static Button CloseButton(Button b)
    {
        b.ThemeTypeVariation = "GhostButton";
        return b;
    }

    internal static Label Heading(HBoxContainer row, string text = "")
    {
        var title = Title(new Label { Text = text, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(260,0),
            AutowrapMode = TextServer.AutowrapMode.WordSmart });
        row.AddChild(title);
        return title;
    }

    internal static Button Close(HBoxContainer row, string key, System.Action action)
    {
        var button = CloseButton(new Button { Text = key == "Esc" ? "Close   ×" : $"Close ({key})",
            FocusMode = Control.FocusModeEnum.None });
        button.Pressed += action;
        Tooltips.Attach(button, $"Return to the map ({key})");
        row.AddChild(button);
        return button;
    }

    internal static void Tab(Button button, bool selected)
    {
        button.AddThemeStyleboxOverride("normal", button.GetThemeStylebox(selected ? "tab_selected" : "tab_unselected", "TabBar"));
        button.AddThemeStyleboxOverride("hover", button.GetThemeStylebox(selected ? "tab_selected" : "tab_hovered", "TabBar"));
        button.AddThemeColorOverride("font_color", selected ? Gold : Muted);
    }

    internal static VBoxContainer CardBody(Node parent)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass };
        panel.AddThemeStyleboxOverride("panel", Box(Card, CardLine, 5, 1, 10, 7));
        parent.AddChild(panel);
        var body = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass };
        panel.AddChild(body);
        return body;
    }

    internal static ProgressBar Meter(Node parent)
    {
        var meter = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new(0, 5),
            MouseFilter = Control.MouseFilterEnum.Ignore };
        meter.AddThemeStyleboxOverride("background", Box(Line, null, 2, 0, 0, 0));
        meter.AddThemeStyleboxOverride("fill", Box(Gold, null, 2, 0, 0, 0));
        parent.AddChild(meter);
        return meter;
    }

    internal static Label Metric(Node parent, string label)
    {
        var card = CardBody(parent);
        card.AddChild(Caption(new Label { Text = label }));
        var value = Title(new Label { HorizontalAlignment = HorizontalAlignment.Right });
        card.AddChild(value);
        return value;
    }

    internal static Label Empty(Node parent, string heading, string message)
    {
        var card = CardBody(parent);
        card.AddChild(Title(new Label { Text = heading }));
        var help = new Label { Text = message, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        card.AddChild(help);
        return help;
    }

    public static void SetLivery(Color ink)
    {
        var theme = ThemeDB.GetDefaultTheme();
        var activeMode = Box(ink.Darkened(0.58f), ink.Lerp(Gold, 0.6f), 4, 1, 5, 3);
        theme.SetStylebox("pressed", "ModeButton", activeMode);
        theme.SetStylebox("hover_pressed", "ModeButton", activeMode);
        theme.SetColor("font_pressed_color", "ModeButton", new Color("ffe6ab"));
        foreach (var type in new[] { "Button", "OptionButton", "MenuButton" })
        {
            theme.SetStylebox("normal", type, Box(Raised.Lerp(ink.Darkened(0.65f), 0.4f), Line, 5, 1, 10, 4));
            theme.SetStylebox("hover", type, Box(RaisedHover.Lerp(ink, 0.24f), ink, 5, 1, 10, 4));
            var pressed = Box(ink.Darkened(0.54f), ink.Lerp(Gold, 0.35f), 5, 1, 10, 4);
            theme.SetStylebox("pressed", type, pressed);
            theme.SetStylebox("hover_pressed", type, pressed);
        }
    }

    private static Theme Build()
    {
        var t = new Theme { DefaultFont = Regular, DefaultFontSize = FontSize };

        // text
        foreach (var type in new[] { "Label", "Button", "OptionButton", "MenuButton", "CheckBox", "CheckButton", "LinkButton", "LineEdit", "TextEdit", "TabBar", "TabContainer", "PopupMenu", "ItemList", "Tree", "RichTextLabel", "TooltipLabel" })
            t.SetColor(type == "RichTextLabel" ? "default_color" : "font_color", type, Text);
        t.SetColor("font_shadow_color", "Label", new Color(0, 0, 0, 0));

        // panels
        var panel = Window(Blue);
        t.SetStylebox("panel", "PanelContainer", panel);
        t.SetStylebox("panel", "Panel", panel);
        t.SetStylebox("panel", "TooltipPanel", Box(new Color(Base, 0.97f), Gold.Darkened(0.35f), 6, 1, 10, 8));
        t.SetColor("font_color", "TooltipLabel", Text);
        t.SetFontSize("font_size", "TooltipLabel", 14);

        // buttons
        var normal = Box(Raised, Line, 5, 1, 10, 4);
        var hover = Box(RaisedHover, Blue.Darkened(0.35f), 5, 1, 10, 4);
        var pressed = Box(new Color("23415e"), Blue, 5, 1, 10, 4);
        var disabled = Box(new Color(Raised, 0.5f), new Color(Line, 0.5f), 5, 1, 10, 4);
        var focus = new StyleBoxEmpty();
        foreach (var type in new[] { "Button", "OptionButton", "MenuButton" })
        {
            t.SetStylebox("normal", type, normal);
            t.SetStylebox("hover", type, hover);
            t.SetStylebox("pressed", type, pressed);
            t.SetStylebox("hover_pressed", type, pressed);
            t.SetStylebox("disabled", type, disabled);
            t.SetStylebox("focus", type, focus);
            t.SetColor("font_hover_color", type, Colors.White);
            t.SetColor("font_pressed_color", type, Colors.White);
            t.SetColor("font_hover_pressed_color", type, Colors.White);
            t.SetColor("font_focus_color", type, Text);
            t.SetColor("font_disabled_color", type, Faint);
        }

        // the one main action on a panel
        t.SetTypeVariation("PrimaryButton", "Button");
        t.SetStylebox("normal", "PrimaryButton", Box(new Color("5a4614"), Gold.Darkened(0.15f), 5, 1, 12, 5));
        t.SetStylebox("hover", "PrimaryButton", Box(new Color("6d5519"), Gold, 5, 1, 12, 5));
        t.SetStylebox("pressed", "PrimaryButton", Box(new Color("7d621c"), Gold, 5, 1, 12, 5));
        t.SetColor("font_color", "PrimaryButton", new Color("ffe9b0"));

        // quiet buttons: no box until hovered
        t.SetTypeVariation("GhostButton", "Button");
        var clear = Box(new Color(0, 0, 0, 0), null, 5, 0, 8, 4);
        t.SetStylebox("normal", "GhostButton", clear);
        t.SetStylebox("hover", "GhostButton", Box(RaisedHover, null, 5, 0, 8, 4));
        t.SetStylebox("pressed", "GhostButton", Box(Raised, null, 5, 0, 8, 4));
        t.SetColor("font_color", "GhostButton", Muted);

        // the bottom map-mode switch: compact, the chosen mode lit
        t.SetTypeVariation("ModeButton", "Button");
        t.SetStylebox("normal", "ModeButton", Box(new Color(0, 0, 0, 0), null, 4, 0, 5, 3));
        t.SetStylebox("hover", "ModeButton", Box(RaisedHover, null, 4, 0, 5, 3));
        t.SetStylebox("pressed", "ModeButton", Box(new Color("23415e"), Blue, 4, 1, 7, 3));
        t.SetStylebox("hover_pressed", "ModeButton", Box(new Color("23415e"), Blue, 4, 1, 7, 3));
        t.SetColor("font_color", "ModeButton", Muted);
        t.SetFontSize("font_size", "ModeButton", 13);
        t.SetColor("font_pressed_color","ModeButton",Gold);
        t.SetColor("font_hover_pressed_color","ModeButton",Gold);
        t.SetFont("font","ModeButton",Bold);

        // top bar navigation
        t.SetTypeVariation("NavButton", "Button");
        t.SetStylebox("normal", "NavButton", Box(new Color(Raised,0.38f), null, 4, 0, 5, 4));
        t.SetFontSize("font_size","NavButton",13);
        t.SetFont("font","NavButton",Bold);
        t.SetStylebox("hover", "NavButton", Box(RaisedHover, null, 4, 0, 5, 4));
        t.SetStylebox("pressed", "NavButton", Box(new Color("23415e"), null, 5, 0, 8, 4));
        t.SetColor("font_color", "NavButton", new Color("e1eaf1"));

        // check boxes keep the engine's ticks; only their text and background change
        foreach (var type in new[] { "CheckBox", "CheckButton" })
        {
            var none = Box(new Color(0, 0, 0, 0), null, 4, 0, 4, 2);
            t.SetStylebox("normal", type, none);
            t.SetStylebox("pressed", type, none);
            t.SetStylebox("hover", type, Box(RaisedHover, null, 4, 0, 4, 2));
            t.SetStylebox("hover_pressed", type, Box(RaisedHover, null, 4, 0, 4, 2));
            t.SetStylebox("focus", type, focus);
            t.SetColor("font_hover_color", type, Colors.White);
            t.SetColor("font_pressed_color", type, Text);
            t.SetColor("font_disabled_color", type, Faint);
        }
        t.SetColor("font_color", "LinkButton", Blue);

        // tabs: text only, the chosen one underlined in gold
        var tabOff = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 6, ContentMarginBottom = 6 };
        var tabHover = (StyleBoxFlat)tabOff.Duplicate();
        tabHover.BgColor = new Color(RaisedHover, 0.6f);
        tabHover.SetCornerRadiusAll(4);
        var tabOn = (StyleBoxFlat)tabOff.Duplicate();
        tabOn.BgColor = new Color(Raised, 0.9f);
        tabOn.BorderColor = Gold;
        tabOn.BorderWidthBottom = 2;
        tabOn.CornerRadiusTopLeft = tabOn.CornerRadiusTopRight = 4;
        var tabBg = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = Line, BorderWidthBottom = 1 };
        foreach (var type in new[] { "TabContainer", "TabBar" })
        {
            t.SetStylebox("tab_unselected", type, tabOff);
            t.SetStylebox("tab_hovered", type, tabHover);
            t.SetStylebox("tab_selected", type, tabOn);
            t.SetStylebox("tab_disabled", type, tabOff);
            t.SetStylebox("tab_focus", type, focus);
            t.SetStylebox("tabbar_background", type, tabBg);
            t.SetColor("font_unselected_color", type, Muted);
            t.SetColor("font_hovered_color", type, Text);
            t.SetColor("font_selected_color", type, Gold);
            t.SetColor("font_disabled_color", type, Faint);
        }
        t.SetStylebox("panel", "TabContainer", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), ContentMarginTop = 8 });

        // dialogs (campaign menu, join game, overviews)
        var frame = Box(Surface, Line.Lerp(Gold, 0.4f), 8, 1, 10, 8);
        frame.ExpandMarginLeft = frame.ExpandMarginRight = frame.ExpandMarginBottom = 8;
        frame.ExpandMarginTop = 34;
        frame.ShadowColor = new Color(0, 0, 0, 0.5f);
        frame.ShadowSize = 16;
        t.SetStylebox("embedded_border", "Window", frame);
        t.SetStylebox("embedded_unfocused_border", "Window", frame);
        t.SetColor("title_color", "Window", Gold);
        t.SetFont("title_font", "Window", Bold);
        t.SetFontSize("title_font_size", "Window", 16);
        t.SetConstant("title_height", "Window", 34);
        t.SetStylebox("panel", "AcceptDialog", new StyleBoxFlat { BgColor = Surface, ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 8 });

        // inputs and menus
        var field = Box(Base, Line, 5, 1, 8, 4);
        t.SetStylebox("normal", "LineEdit", field);
        t.SetStylebox("focus", "LineEdit", Box(Base, Blue, 5, 1, 8, 4));
        t.SetStylebox("read_only", "LineEdit", Box(new Color(Base, 0.6f), Line, 5, 1, 8, 4));
        t.SetStylebox("panel", "PopupMenu", Box(Surface, Line, 6, 1, 6, 6));
        t.SetStylebox("hover", "PopupMenu", Box(new Color("23415e"), null, 4, 0, 6, 2));
        t.SetColor("font_hover_color", "PopupMenu", Colors.White);
        t.SetStylebox("panel", "ItemList", Box(Base, Line, 5, 1, 4, 4));
        t.SetStylebox("panel", "Tree", Box(Base, Line, 5, 1, 4, 4));

        // bars, sliders, separators
        t.SetStylebox("background", "ProgressBar", Box(Base, Line, 4, 1, 0, 0));
        t.SetStylebox("fill", "ProgressBar", Box(Blue.Darkened(0.1f), null, 4, 0, 0, 0));
        foreach (var type in new[] { "HSlider", "VSlider" })
        {
            t.SetStylebox("slider", type, Box(Base, Line, 3, 1, 0, 3));
            t.SetStylebox("grabber_area", type, Box(Blue.Darkened(0.25f), null, 3, 0, 0, 3));
            t.SetStylebox("grabber_area_highlight", type, Box(Blue, null, 3, 0, 0, 3));
        }
        t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = Line, Thickness = 1 });
        t.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = Line, Thickness = 1, Vertical = true });
        t.SetConstant("separation", "HSeparator", 10);

        // scroll bars: a thin rounded thumb on an invisible track
        foreach (var (type, h) in new[] { ("VScrollBar", false), ("HScrollBar", true) })
        {
            var track = new StyleBoxFlat { BgColor = new Color(Base, 0.35f) };
            track.SetCornerRadiusAll(4);
            if (h) track.ContentMarginTop = track.ContentMarginBottom = 4; else track.ContentMarginLeft = track.ContentMarginRight = 4;
            t.SetStylebox("scroll", type, track);
            t.SetStylebox("grabber", type, Box(new Color("577189"), null, 4, 0, 0, 0));
            t.SetStylebox("grabber_highlight", type, Box(new Color("91adc4"), null, 4, 0, 0, 0));
            t.SetStylebox("grabber_pressed", type, Box(Blue.Darkened(0.2f), null, 4, 0, 0, 0));
        }
        return t;
    }
}
