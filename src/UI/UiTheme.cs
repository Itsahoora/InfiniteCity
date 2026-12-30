using Godot;

namespace InfiniteCity.UI;

/// <summary>
/// Shared visual identity for the whole application: charcoal glass panels,
/// cyan accent, rounded corners, compact typography. Applied as a Godot Theme
/// so every control is consistent without per-widget styling.
/// </summary>
public static class UiTheme
{
    public static readonly Color Accent = new(0.13f, 0.83f, 0.93f);
    public static readonly Color PanelBg = new(0.055f, 0.065f, 0.085f, 0.94f);
    public static readonly Color PanelBg2 = new(0.08f, 0.09f, 0.12f, 0.9f);
    public static readonly Color TextMain = new(0.88f, 0.92f, 0.96f);
    public static readonly Color TextDim = new(0.55f, 0.60f, 0.67f);

    public static Theme Build()
    {
        var t = new Theme();

        var panel = new StyleBoxFlat
        {
            BgColor = PanelBg,
            CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12,
            CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
            BorderColor = new Color(Accent.R, Accent.G, Accent.B, 0.25f),
            BorderWidthTop = 1, BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            ContentMarginLeft = 18, ContentMarginRight = 18,
            ContentMarginTop = 14, ContentMarginBottom = 14
        };

        var btnNormal = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.12f, 0.16f, 0.95f),
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16, ContentMarginRight = 16,
            ContentMarginTop = 8, ContentMarginBottom = 8
        };
        var btnHover = new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.20f, 0.25f, 0.98f),
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            BorderColor = Accent,
            BorderWidthTop = 1, BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            ContentMarginLeft = 16, ContentMarginRight = 16,
            ContentMarginTop = 8, ContentMarginBottom = 8
        };
        var btnPressed = new StyleBoxFlat
        {
            BgColor = new Color(Accent.R * 0.5f, Accent.G * 0.5f, Accent.B * 0.5f, 0.95f),
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16, ContentMarginRight = 16,
            ContentMarginTop = 8, ContentMarginBottom = 8
        };
        var lineEditStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.04f, 0.06f, 0.95f),
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            ContentMarginLeft = 12, ContentMarginRight = 12,
            ContentMarginTop = 7, ContentMarginBottom = 7
        };

        t.SetStylebox("panel", "PanelContainer", panel);
        t.SetStylebox("panel", "Panel", panel);
        t.SetStylebox("normal", "Button", btnNormal);
        t.SetStylebox("hover", "Button", btnHover);
        t.SetStylebox("pressed", "Button", btnPressed);
        t.SetStylebox("focus", "Button", new StyleBoxEmpty());
        t.SetStylebox("normal", "LineEdit", lineEditStyle);
        t.SetStylebox("read_only", "LineEdit", lineEditStyle);
        t.SetColor("font_color", "Button", TextMain);
        t.SetColor("font_hover_color", "Button", Accent);
        t.SetColor("font_pressed_color", "Button", Colors.White);
        t.SetColor("font_color", "Label", TextMain);
        t.SetColor("font_color", "LineEdit", TextMain);
        t.SetColor("font_color", "OptionButton", TextMain);
        t.SetColor("font_color", "CheckButton", TextMain);
        t.SetColor("font_color", "CheckBox", TextMain);
        t.SetColor("font_color", "Slider", TextMain);
        t.SetFontSize("font_size", "Label", 15);
        t.SetFontSize("font_size", "Button", 16);
        t.SetFontSize("font_size", "LineEdit", 16);
        t.SetFontSize("font_size", "OptionButton", 15);
        t.SetFontSize("font_size", "CheckButton", 15);
        t.SetConstant("separation", "VBoxContainer", 8);
        t.SetConstant("separation", "HBoxContainer", 10);

        return t;
    }

    /// <summary>Label helper with size/dimness presets.</summary>
    public static Label MakeLabel(string text, int fontSize = 15, bool dim = false)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", dim ? TextDim : TextMain);
        return l;
    }

    public static Button MakeButton(string text, int fontSize = 16)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(240, 44) };
        b.AddThemeFontSizeOverride("font_size", fontSize);
        return b;
    }
}
