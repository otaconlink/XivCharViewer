using Godot;

namespace XivViewer.Godot.UI;

public enum XboxButtonGlyph
{
    A,
    B,
    X,
    Y,
    LB,
    RB,
    LT,
    RT,
    LS,
    RS,
    L3,
    R3,
    DPad,
    View,
    Menu
}

/// <summary>
/// High-DPI procedural vector renderer for authentic Xbox Series X|S controller button icons.
/// Supports automatic visibility toggling based on InputModeManager (visible in Gamepad mode, hidden in Desktop/Touch mode).
/// </summary>
public sealed partial class XboxGlyph : Control
{
    private readonly XboxButtonGlyph _button;
    private readonly bool _autoHideInDesktop;

    // Authentic Xbox Series X|S palette
    private static readonly Color FaceDiscFill = new(0.08f, 0.095f, 0.13f, 0.98f);
    private static readonly Color FaceDiscRim = new(0.28f, 0.32f, 0.40f, 0.85f);
    private static readonly Color XboxGreen = new(0.20f, 0.84f, 0.38f);
    private static readonly Color XboxRed = new(0.95f, 0.32f, 0.36f);
    private static readonly Color XboxBlue = new(0.24f, 0.72f, 1.0f);
    private static readonly Color XboxYellow = new(1.0f, 0.80f, 0.18f);
    private static readonly Color ShoulderFill = new(0.13f, 0.16f, 0.23f, 0.98f);
    private static readonly Color ShoulderBorder = new(0.84f, 0.88f, 0.95f, 0.92f);
    private static readonly Color StickOuter = new(0.12f, 0.15f, 0.21f, 0.98f);
    private static readonly Color StickInner = new(0.18f, 0.22f, 0.30f, 0.98f);
    private static readonly Color IconLight = new(0.95f, 0.97f, 1.0f);

    public XboxGlyph(XboxButtonGlyph button, float height = 19f, bool autoHideInDesktop = false)
    {
        _button = button;
        _autoHideInDesktop = autoHideInDesktop;
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;

        float width = button is XboxButtonGlyph.LB or XboxButtonGlyph.RB or XboxButtonGlyph.LT or XboxButtonGlyph.RT
            ? Mathf.Round(height * 1.48f)
            : Mathf.Round(height * 1.08f);
        CustomMinimumSize = new Vector2(width, height);

        if (_autoHideInDesktop)
            Visible = InputModeManager.IsGamepad;
    }

    public override void _EnterTree()
    {
        if (_autoHideInDesktop)
        {
            InputModeManager.ModeChanged += OnInputModeChanged;
            Visible = InputModeManager.IsGamepad;
        }
    }

    public override void _ExitTree()
    {
        if (_autoHideInDesktop)
            InputModeManager.ModeChanged -= OnInputModeChanged;
    }

    private void OnInputModeChanged(UiInputMode mode)
    {
        Visible = mode == UiInputMode.Gamepad;
    }

    public static XboxGlyph CreateAutoVisible(XboxButtonGlyph button, float height = 18f) =>
        new(button, height, autoHideInDesktop: true);

    public static HBoxContainer CreatePrompt(XboxButtonGlyph button, string labelText, float glyphSize = 18f, int fontSize = 11)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 4);
        row.AddChild(new XboxGlyph(button, glyphSize));

        var lbl = new Label
        {
            Text = labelText,
            Modulate = new Color(0.92f, 0.94f, 0.98f, 0.94f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        row.AddChild(lbl);
        return row;
    }

    public static HBoxContainer CreateDualPrompt(
        XboxButtonGlyph first,
        XboxButtonGlyph second,
        string labelText,
        float glyphSize = 18f,
        int fontSize = 11)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 3);
        row.AddChild(new XboxGlyph(first, glyphSize));
        row.AddChild(new XboxGlyph(second, glyphSize));

        var lbl = new Label
        {
            Text = labelText,
            Modulate = new Color(0.92f, 0.94f, 0.98f, 0.94f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        row.AddChild(lbl);
        return row;
    }

    public override void _Draw()
    {
        var sz = Size;
        if (sz.X < 4f || sz.Y < 4f)
            return;

        Vector2 center = sz * 0.5f;
        float r = Mathf.Min(sz.X, sz.Y) * 0.46f;
        var font = ThemeDB.FallbackFont;
        int faceFontSize = Mathf.Max(9, (int)Mathf.Round(sz.Y * 0.62f));
        int smallFontSize = Mathf.Max(8, (int)Mathf.Round(sz.Y * 0.52f));

        switch (_button)
        {
            case XboxButtonGlyph.A:
                DrawFaceButton(center, r, "A", XboxGreen, font, faceFontSize);
                break;
            case XboxButtonGlyph.B:
                DrawFaceButton(center, r, "B", XboxRed, font, faceFontSize);
                break;
            case XboxButtonGlyph.X:
                DrawFaceButton(center, r, "X", XboxBlue, font, faceFontSize);
                break;
            case XboxButtonGlyph.Y:
                DrawFaceButton(center, r, "Y", XboxYellow, font, faceFontSize);
                break;

            case XboxButtonGlyph.LB:
                DrawBumper(sz, "LB", isLeft: true, font, smallFontSize);
                break;
            case XboxButtonGlyph.RB:
                DrawBumper(sz, "RB", isLeft: false, font, smallFontSize);
                break;

            case XboxButtonGlyph.LT:
                DrawTrigger(sz, "LT", isLeft: true, font, smallFontSize);
                break;
            case XboxButtonGlyph.RT:
                DrawTrigger(sz, "RT", isLeft: false, font, smallFontSize);
                break;

            case XboxButtonGlyph.LS:
                DrawStick(center, r, "L", pressedClick: false, font, smallFontSize);
                break;
            case XboxButtonGlyph.RS:
                DrawStick(center, r, "R", pressedClick: false, font, smallFontSize);
                break;
            case XboxButtonGlyph.L3:
                DrawStick(center, r, "L3", pressedClick: true, font, smallFontSize - 1);
                break;
            case XboxButtonGlyph.R3:
                DrawStick(center, r, "R3", pressedClick: true, font, smallFontSize - 1);
                break;

            case XboxButtonGlyph.DPad:
                DrawDPad(center, r);
                break;
            case XboxButtonGlyph.View:
                DrawViewButton(center, r);
                break;
            case XboxButtonGlyph.Menu:
                DrawMenuButton(center, r);
                break;
        }
    }

    private void DrawFaceButton(Vector2 center, float r, string letter, Color accent, Font font, int fontSize)
    {
        // Glossy black Xbox Series disc with luminous colored rim & letter
        DrawCircle(center, r, FaceDiscFill);
        DrawArc(center, r - 0.8f, 0f, Mathf.Tau, 28, accent, 1.8f, antialiased: true);
        DrawCenteredText(center, letter, accent, font, fontSize);
    }

    private void DrawBumper(Vector2 sz, string text, bool isLeft, Font font, int fontSize)
    {
        var rect = new Rect2(1f, 2f, sz.X - 2f, sz.Y - 4f);
        var style = new StyleBoxFlat
        {
            BgColor = ShoulderFill,
            BorderColor = ShoulderBorder,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 2,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = isLeft ? 7 : 3,
            CornerRadiusTopRight = isLeft ? 3 : 7,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3
        };
        DrawStyleBox(style, rect);
        DrawCenteredText(sz * 0.5f + new Vector2(0f, 0.5f), text, IconLight, font, fontSize);
    }

    private void DrawTrigger(Vector2 sz, string text, bool isLeft, Font font, int fontSize)
    {
        var rect = new Rect2(1f, 1f, sz.X - 2f, sz.Y - 2f);
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.16f, 0.20f, 0.28f, 0.98f),
            BorderColor = ShoulderBorder,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 2,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = isLeft ? 8 : 4,
            CornerRadiusTopRight = isLeft ? 4 : 8,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5
        };
        DrawStyleBox(style, rect);
        DrawCenteredText(sz * 0.5f + new Vector2(0f, 0.5f), text, IconLight, font, fontSize);
    }

    private void DrawStick(Vector2 center, float r, string label, bool pressedClick, Font font, int fontSize)
    {
        Color ringColor = pressedClick ? XivTheme.AccentGold : ShoulderBorder;
        DrawCircle(center, r, StickOuter);
        DrawArc(center, r - 0.6f, 0f, Mathf.Tau, 28, ringColor, 1.5f, antialiased: true);
        DrawCircle(center, r * 0.72f, StickInner);
        DrawArc(center, r * 0.72f, 0f, Mathf.Tau, 24, new Color(ringColor.R, ringColor.G, ringColor.B, 0.45f), 1.0f, antialiased: true);
        DrawCenteredText(center, label, pressedClick ? XivTheme.TextGold : IconLight, font, fontSize);
    }

    private void DrawDPad(Vector2 center, float r)
    {
        // Xbox Series hybrid circular faceted dish + crisp 4-way cross
        DrawCircle(center, r, FaceDiscFill);
        DrawArc(center, r - 0.6f, 0f, Mathf.Tau, 24, FaceDiscRim, 1.2f, antialiased: true);

        float armLen = r * 0.72f;
        float armHalfW = Mathf.Max(2.0f, r * 0.25f);
        DrawRect(new Rect2(center.X - armHalfW, center.Y - armLen, armHalfW * 2f, armLen * 2f), IconLight);
        DrawRect(new Rect2(center.X - armLen, center.Y - armHalfW, armLen * 2f, armHalfW * 2f), IconLight);
        DrawCircle(center, armHalfW * 0.55f, FaceDiscFill);
    }

    private void DrawViewButton(Vector2 center, float r)
    {
        // Xbox Series View icon: two overlapping rectangles inside a dark circle
        DrawCircle(center, r, FaceDiscFill);
        DrawArc(center, r - 0.7f, 0f, Mathf.Tau, 24, ShoulderBorder, 1.3f, antialiased: true);

        float w = r * 0.76f;
        float h = r * 0.58f;
        var backRect = new Rect2(center.X - w * 0.68f, center.Y - h * 0.72f, w, h);
        var frontRect = new Rect2(center.X - w * 0.28f, center.Y - h * 0.22f, w, h);
        DrawRect(backRect, IconLight, filled: false, width: 1.2f);
        DrawRect(frontRect, FaceDiscFill, filled: true);
        DrawRect(frontRect, IconLight, filled: false, width: 1.3f);
    }

    private void DrawMenuButton(Vector2 center, float r)
    {
        // Xbox Series Menu icon: three horizontal lines inside a dark circle
        DrawCircle(center, r, FaceDiscFill);
        DrawArc(center, r - 0.7f, 0f, Mathf.Tau, 24, ShoulderBorder, 1.3f, antialiased: true);

        float halfW = r * 0.48f;
        float gap = r * 0.34f;
        DrawLine(new Vector2(center.X - halfW, center.Y - gap), new Vector2(center.X + halfW, center.Y - gap), IconLight, 1.5f, antialiased: true);
        DrawLine(new Vector2(center.X - halfW, center.Y), new Vector2(center.X + halfW, center.Y), IconLight, 1.5f, antialiased: true);
        DrawLine(new Vector2(center.X - halfW, center.Y + gap), new Vector2(center.X + halfW, center.Y + gap), IconLight, 1.5f, antialiased: true);
    }

    private void DrawCenteredText(Vector2 center, string text, Color color, Font font, int fontSize)
    {
        Vector2 textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1f, fontSize);
        float ascent = font.GetAscent(fontSize);
        Vector2 pos = new(
            center.X - textSize.X * 0.5f,
            center.Y + (ascent * 0.38f));
        DrawString(font, pos, text, HorizontalAlignment.Left, -1f, fontSize, color);
    }
}
