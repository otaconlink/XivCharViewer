using Godot;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

/// <summary>
/// Fullscreen-overlay modal to inspect a rendered Glamour Card or Artist Turnaround Sheet
/// before exporting to PNG (with Quick Save, Save As, and optional Discord Markdown copy).
/// </summary>
public sealed partial class CommunityPreviewDialog : PanelContainer
{
    public event Action<Image, string>? SaveAsRequested;
    public event Action<Image, string>? QuickSaveRequested;
    public event Action<string>? StatusMessage;

    private Label _titleLbl = null!;
    private Label _resLbl = null!;
    private TextureRect _previewRect = null!;
    private Button _copyMarkdownBtn = null!;
    private Image? _currentImage;
    private string _defaultFilePrefix = "XivExport";
    private string? _markdownText;

    public CommunityPreviewDialog()
    {
        Visible = false;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.04f, 0.07f, 0.88f)
        });

        BuildUI();
    }

    public void OpenPreview(string title, Image image, string defaultFilePrefix, string? markdownToCopy = null)
    {
        _currentImage = image;
        _defaultFilePrefix = defaultFilePrefix;
        _markdownText = markdownToCopy;

        _titleLbl.Text = title;
        _resLbl.Text = $"{image.GetWidth()} × {image.GetHeight()} px (PNG)";
        _previewRect.Texture = ImageTexture.CreateFromImage(image);
        _copyMarkdownBtn.Visible = !string.IsNullOrWhiteSpace(markdownToCopy);
        Visible = true;
    }

    private void BuildUI()
    {
        var center = new MarginContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        center.AddThemeConstantOverride("margin_left", 42);
        center.AddThemeConstantOverride("margin_right", 42);
        center.AddThemeConstantOverride("margin_top", 28);
        center.AddThemeConstantOverride("margin_bottom", 28);
        AddChild(center);

        var dialogCard = new PanelContainer();
        dialogCard.AddThemeStyleboxOverride("panel", XivTheme.CreateInspectorDrawerBox());
        center.AddChild(dialogCard);

        var vbox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 10);
        dialogCard.AddChild(vbox);

        // Header
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 10);
        hdr.AddChild(new ColorRect { Color = XivTheme.AccentGold, CustomMinimumSize = new Vector2(3, 22) });
        _titleLbl = new Label { Text = "PREVIEW", SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = XivTheme.TextGold };
        _titleLbl.AddThemeFontSizeOverride("font_size", 15);
        _resLbl = new Label { Text = "", Modulate = XivTheme.TextMuted };
        _resLbl.AddThemeFontSizeOverride("font_size", 12);
        var closeBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(30, 26) };
        closeBtn.Pressed += () => Visible = false;
        hdr.AddChild(_titleLbl);
        hdr.AddChild(_resLbl);
        hdr.AddChild(closeBtn);
        vbox.AddChild(hdr);
        vbox.AddChild(new HSeparator());

        // Image preview area (checkerboard-neutral backing for transparent turnaround sheets)
        var previewFrame = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        previewFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.12f, 0.14f, 0.18f, 1f),
            BorderColor = XivTheme.GoldBorderSoft,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        });
        _previewRect = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        previewFrame.AddChild(_previewRect);
        vbox.AddChild(previewFrame);

        // Action bar
        var actions = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        actions.AddThemeConstantOverride("separation", 8);

        _copyMarkdownBtn = new Button
        {
            Text = L.T("exp.card.copy_md"),
            CustomMinimumSize = new Vector2(0, 32),
            Visible = false
        };
        _copyMarkdownBtn.AddThemeFontSizeOverride("font_size", 12);
        XivTheme.StylePillActionButton(_copyMarkdownBtn);
        _copyMarkdownBtn.Pressed += () =>
        {
            if (!string.IsNullOrWhiteSpace(_markdownText))
            {
                DisplayServer.ClipboardSet(_markdownText);
                StatusMessage?.Invoke(L.T("exp.card.md_copied"));
            }
        };

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };

        var cancelBtn = new Button
        {
            Text = L.T("crop.cancel"),
            CustomMinimumSize = new Vector2(100, 32)
        };
        cancelBtn.AddThemeFontSizeOverride("font_size", 12);
        XivTheme.StylePillActionButton(cancelBtn);
        cancelBtn.Pressed += () => Visible = false;

        var quickBtn = new Button
        {
            Text = L.T("photo.quick_save"),
            CustomMinimumSize = new Vector2(130, 32)
        };
        quickBtn.AddThemeFontSizeOverride("font_size", 12);
        XivTheme.StylePillActionButton(quickBtn);
        quickBtn.Pressed += () =>
        {
            if (_currentImage is not null)
            {
                QuickSaveRequested?.Invoke(_currentImage, _defaultFilePrefix);
                Visible = false;
            }
        };

        var saveAsBtn = new Button
        {
            Text = L.T("photo.export_png"),
            CustomMinimumSize = new Vector2(150, 32)
        };
        saveAsBtn.AddThemeFontSizeOverride("font_size", 12);
        XivTheme.StylePillActionButton(saveAsBtn, highlighted: true);
        saveAsBtn.Pressed += () =>
        {
            if (_currentImage is not null)
            {
                SaveAsRequested?.Invoke(_currentImage, _defaultFilePrefix);
                Visible = false;
            }
        };

        actions.AddChild(_copyMarkdownBtn);
        actions.AddChild(spacer);
        actions.AddChild(cancelBtn);
        actions.AddChild(quickBtn);
        actions.AddChild(saveAsBtn);
        vbox.AddChild(actions);
    }
}
