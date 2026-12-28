using Godot;

namespace XivViewer.Godot.UI;

/// <summary>
/// Aether & Gold UI theme for XivCharViewer:
/// translucent midnight slate-blue glass panels, champagne-gold hairline borders (#C8A86B),
/// luminous gold highlights (#DFBE74), and crystal aether-blue accents (#58B4FF).
/// </summary>
public static class XivTheme
{
    public static readonly Color AccentGold = new(0.875f, 0.745f, 0.455f);         // #DFBE74
    public static readonly Color GoldBorder = new(0.784f, 0.659f, 0.420f, 0.56f);  // #C8A86B
    public static readonly Color GoldBorderSoft = new(0.784f, 0.659f, 0.420f, 0.28f);
    public static readonly Color AccentAether = new(0.345f, 0.706f, 1.0f);         // #58B4FF
    public static readonly Color PanelGlass = new(0.059f, 0.078f, 0.129f, 0.89f);  // #0F1421
    public static readonly Color HudPillGlass = new(0.067f, 0.090f, 0.149f, 0.85f);// #111726
    public static readonly Color SurfaceCard = new(0.086f, 0.118f, 0.192f, 0.92f); // #161E31
    public static readonly Color BorderSubtle = new(0.66f, 0.72f, 0.84f, 0.22f);
    public static readonly Color TextPrimary = new(0.941f, 0.949f, 0.973f);        // #F0F2F8
    public static readonly Color TextGold = new(0.969f, 0.890f, 0.675f);           // #F7E3AC
    public static readonly Color TextMuted = new(0.616f, 0.667f, 0.761f);          // #9DAAC2

    public static Theme CreateGlobalTheme()
    {
        var theme = new Theme();

        // System font chain supporting Latin (PT-BR/EN), Japanese CJK (Yu Gothic UI / Meiryo), and UI glyphs cleanly on Windows
        var sysFont = new SystemFont
        {
            FontNames = ["Segoe UI", "Yu Gothic UI", "Meiryo UI", "Meiryo", "MS Gothic", "Noto Sans CJK JP", "Sans-Serif"],
            SubpixelPositioning = TextServer.SubpixelPositioning.Auto,
            Antialiasing = TextServer.FontAntialiasing.Gray
        };
        theme.DefaultFont = sysFont;

        // Clear focus highlight for Xbox controller / keyboard D-Pad navigation
        var focusBox = MakeBox(new Color(0.145f, 0.220f, 0.360f, 0.94f), AccentGold, 2, 5, 10, 6);

        // Standard Buttons
        theme.SetStylebox("normal", "Button", MakeBox(new Color(0.105f, 0.140f, 0.220f, 0.92f), GoldBorderSoft, 1, 5, 10, 6));
        theme.SetStylebox("hover", "Button", MakeBox(new Color(0.155f, 0.210f, 0.330f, 0.96f), new Color(0.875f, 0.745f, 0.455f, 0.85f), 1, 5, 10, 6));
        theme.SetStylebox("pressed", "Button", MakeBox(new Color(0.090f, 0.155f, 0.265f, 0.98f), AccentAether, 1, 5, 10, 6));
        theme.SetStylebox("focus", "Button", focusBox);
        theme.SetStylebox("disabled", "Button", MakeBox(new Color(0.075f, 0.095f, 0.145f, 0.65f), new Color(0.65f, 0.70f, 0.80f, 0.08f), 1, 5, 10, 6));
        theme.SetColor("font_color", "Button", TextPrimary);
        theme.SetColor("font_hover_color", "Button", TextGold);
        theme.SetColor("font_focus_color", "Button", TextGold);
        theme.SetColor("font_pressed_color", "Button", AccentGold);

        // CheckBox (clean transparent row with crisp focus border for Xbox navigation)
        var cbEmpty = new StyleBoxEmpty { ContentMarginLeft = 2, ContentMarginRight = 4, ContentMarginTop = 3, ContentMarginBottom = 3 };
        var cbHover = MakeBox(new Color(0.345f, 0.706f, 1.0f, 0.08f), GoldBorderSoft, 1, 4, 4, 3);
        var cbFocus = MakeBox(new Color(0.345f, 0.706f, 1.0f, 0.14f), AccentGold, 2, 4, 4, 3);
        theme.SetStylebox("normal", "CheckBox", cbEmpty);
        theme.SetStylebox("pressed", "CheckBox", cbEmpty);
        theme.SetStylebox("hover", "CheckBox", cbHover);
        theme.SetStylebox("hover_pressed", "CheckBox", cbHover);
        theme.SetStylebox("focus", "CheckBox", cbFocus);
        theme.SetStylebox("focus", "CheckButton", cbFocus);
        theme.SetColor("font_color", "CheckBox", TextPrimary);
        theme.SetColor("font_hover_color", "CheckBox", TextGold);
        theme.SetColor("font_pressed_color", "CheckBox", TextPrimary);
        theme.SetColor("font_hover_pressed_color", "CheckBox", TextGold);
        theme.SetFontSize("font_size", "CheckBox", 12);

        // Compact default font sizes inside the inspector
        theme.SetFontSize("font_size", "Button", 12);
        theme.SetFontSize("font_size", "OptionButton", 12);
        theme.SetFontSize("font_size", "LineEdit", 12);

        // OptionButton (dropdowns)
        theme.SetStylebox("normal", "OptionButton", MakeBox(new Color(0.095f, 0.125f, 0.200f, 0.94f), GoldBorderSoft, 1, 5, 10, 6));
        theme.SetStylebox("hover", "OptionButton", MakeBox(new Color(0.145f, 0.195f, 0.305f, 0.96f), new Color(0.875f, 0.745f, 0.455f, 0.80f), 1, 5, 10, 6));
        theme.SetStylebox("pressed", "OptionButton", MakeBox(new Color(0.085f, 0.145f, 0.245f, 0.98f), AccentGold, 1, 5, 10, 6));
        theme.SetStylebox("focus", "OptionButton", focusBox);
        theme.SetColor("font_color", "OptionButton", TextPrimary);
        theme.SetColor("font_hover_color", "OptionButton", TextGold);
        theme.SetColor("font_focus_color", "OptionButton", TextGold);

        // PopupMenu (dropdown item lists)
        theme.SetStylebox("panel", "PopupMenu", MakeBox(new Color(0.065f, 0.088f, 0.145f, 0.97f), GoldBorder, 1, 5, 6, 6));
        theme.SetStylebox("hover", "PopupMenu", MakeBox(new Color(0.165f, 0.275f, 0.445f, 0.92f), new Color(0.345f, 0.706f, 1.0f, 0.55f), 1, 4, 8, 4));
        theme.SetColor("font_color", "PopupMenu", TextPrimary);
        theme.SetColor("font_hover_color", "PopupMenu", TextGold);
        theme.SetFontSize("font_size", "PopupMenu", 12);

        // LineEdit (search boxes)
        theme.SetStylebox("normal", "LineEdit", MakeBox(new Color(0.050f, 0.068f, 0.115f, 0.94f), BorderSubtle, 1, 5, 10, 6));
        theme.SetStylebox("focus", "LineEdit", MakeBox(new Color(0.062f, 0.088f, 0.148f, 0.98f), AccentAether, 1, 5, 10, 6));
        theme.SetColor("font_color", "LineEdit", TextPrimary);
        theme.SetColor("font_placeholder_color", "LineEdit", new Color(0.52f, 0.58f, 0.69f));

        // HSlider (Aether crystal fill + luminous gold highlight)
        var sliderBg = new StyleBoxFlat
        {
            BgColor = new Color(0.15f, 0.19f, 0.28f, 0.90f),
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ContentMarginTop = 2,
            ContentMarginBottom = 2
        };
        var sliderFill = new StyleBoxFlat
        {
            BgColor = AccentAether,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ContentMarginTop = 2,
            ContentMarginBottom = 2
        };
        var sliderHighlight = new StyleBoxFlat
        {
            BgColor = AccentGold,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ContentMarginTop = 2,
            ContentMarginBottom = 2
        };
        theme.SetStylebox("slider", "HSlider", sliderBg);
        theme.SetStylebox("grabber_area", "HSlider", sliderFill);
        theme.SetStylebox("grabber_area_highlight", "HSlider", sliderHighlight);

        // HSeparator (delicate champagne-gold divider)
        theme.SetStylebox("separator", "HSeparator", new StyleBoxFlat
        {
            BgColor = new Color(0.784f, 0.659f, 0.420f, 0.26f),
            ContentMarginTop = 1,
            ContentMarginBottom = 0
        });

        return theme;
    }

    public static StyleBoxFlat CreateInspectorDrawerBox() => new()
    {
        BgColor = PanelGlass,
        BorderColor = GoldBorder,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 2,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 8,
        CornerRadiusTopRight = 3,
        CornerRadiusBottomLeft = 8,
        CornerRadiusBottomRight = 3,
        ShadowColor = new Color(0.01f, 0.02f, 0.05f, 0.42f),
        ShadowSize = 16,
        ContentMarginLeft = 14,
        ContentMarginRight = 14,
        ContentMarginTop = 12,
        ContentMarginBottom = 12
    };

    public static StyleBoxFlat CreateHudPillBox() => new()
    {
        BgColor = HudPillGlass,
        BorderColor = new Color(0.784f, 0.659f, 0.420f, 0.45f),
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomLeft = 6,
        CornerRadiusBottomRight = 6,
        ShadowColor = new Color(0.01f, 0.02f, 0.05f, 0.28f),
        ShadowSize = 10,
        ContentMarginLeft = 12,
        ContentMarginRight = 12,
        ContentMarginTop = 6,
        ContentMarginBottom = 6
    };

    public static void StyleRailButton(Button btn, bool active)
    {
        if (active)
        {
            var sb = new StyleBoxFlat
            {
                BgColor = new Color(0.115f, 0.175f, 0.295f, 0.96f),
                BorderColor = AccentGold,
                BorderWidthLeft = 4,
                BorderWidthRight = 0,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 6,
                CornerRadiusTopRight = 0,
                CornerRadiusBottomLeft = 6,
                CornerRadiusBottomRight = 0,
                ShadowColor = new Color(0.01f, 0.03f, 0.08f, 0.36f),
                ShadowSize = 10,
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                ContentMarginTop = 10,
                ContentMarginBottom = 10
            };
            btn.AddThemeStyleboxOverride("normal", sb);
            btn.AddThemeStyleboxOverride("hover", sb);
            btn.AddThemeStyleboxOverride("pressed", sb);
            btn.AddThemeColorOverride("font_color", TextGold);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeColorOverride("font_pressed_color", TextGold);
        }
        else
        {
            var normal = new StyleBoxFlat
            {
                BgColor = new Color(0.062f, 0.084f, 0.140f, 0.84f),
                BorderColor = GoldBorderSoft,
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 6,
                CornerRadiusTopRight = 0,
                CornerRadiusBottomLeft = 6,
                CornerRadiusBottomRight = 0,
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                ContentMarginTop = 10,
                ContentMarginBottom = 10
            };
            var hover = new StyleBoxFlat
            {
                BgColor = new Color(0.105f, 0.155f, 0.260f, 0.92f),
                BorderColor = AccentAether,
                BorderWidthLeft = 2,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 6,
                CornerRadiusTopRight = 0,
                CornerRadiusBottomLeft = 6,
                CornerRadiusBottomRight = 0,
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                ContentMarginTop = 10,
                ContentMarginBottom = 10
            };
            btn.AddThemeStyleboxOverride("normal", normal);
            btn.AddThemeStyleboxOverride("hover", hover);
            btn.AddThemeStyleboxOverride("pressed", hover);
            btn.AddThemeColorOverride("font_color", TextPrimary);
            btn.AddThemeColorOverride("font_hover_color", TextGold);
            btn.AddThemeColorOverride("font_pressed_color", AccentGold);
        }
    }

    public static void StylePillActionButton(Button btn, bool highlighted = false)
    {
        var normal = highlighted
            ? MakeBox(new Color(0.115f, 0.215f, 0.365f, 0.96f), AccentGold, 1, 14, 14, 5)
            : MakeBox(new Color(0.098f, 0.130f, 0.210f, 0.90f), GoldBorderSoft, 1, 14, 12, 5);
        var hover = highlighted
            ? MakeBox(new Color(0.155f, 0.285f, 0.475f, 0.98f), AccentGold, 1, 14, 14, 5)
            : MakeBox(new Color(0.145f, 0.200f, 0.320f, 0.96f), AccentGold, 1, 14, 12, 5);

        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", hover);
        btn.AddThemeColorOverride("font_color", highlighted ? TextGold : TextPrimary);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_pressed_color", AccentGold);
    }

    private static StyleBoxFlat MakeBox(Color bg, Color border, int borderW, int radius, int padX, int padY) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = borderW,
        BorderWidthRight = borderW,
        BorderWidthTop = borderW,
        BorderWidthBottom = borderW,
        CornerRadiusTopLeft = radius,
        CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius,
        CornerRadiusBottomRight = radius,
        ContentMarginLeft = padX,
        ContentMarginRight = padX,
        ContentMarginTop = padY,
        ContentMarginBottom = padY
    };
}
