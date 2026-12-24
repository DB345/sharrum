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
    public static readonly Color Text = new("edf1f3");
    public static readonly Color Muted = new("a3b5c2");
    public static readonly Color Faint = new("8797a9");
    public static readonly Color Gold = new("f2c778");
    public static readonly Color Blue = new("5ea8e0");
    public static readonly Color Green = new("6cc58a");
    public static readonly Color Red = new("e0675c");
    public static readonly Color Amber = new("e3a14a");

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
            t.SetColor("font_selected_color", type, Colors.White);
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
