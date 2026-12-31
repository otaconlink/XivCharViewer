using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

public sealed record GlamourCardRequest(
    string Title,
    string CharacterName,
    string ServerOrFc,
    GlamourCardLayout Layout,
    GlamourCardTheme Theme,
    bool UseStudioBackground,
    bool IncludeEmptyMainSlots);

public sealed record TurnaroundSheetRequest(
    string Title,
    TurnaroundBgMode BgMode,
    TurnaroundSideView SideView,
    bool ShowGuides,
    bool NeutralColors);

public sealed record TurntableRecordRequest(
    TurntableCaptureMode Mode,
    TurntableOutputFormat Format,
    TurntableResolution Resolution,
    int Fps,
    float DurationSeconds,
    bool CounterClockwise,
    bool TransparentBackground,
    bool FreezeAnimationDuringTurntable);

/// <summary>
/// Dedicated Tab 6 ("Exportar / Comunidade"):
/// 1. Exportable Glamour Card (Eorzea Collection style + Discord Markdown copy)
/// 2. Artist Turnaround Reference Sheet (4 aligned views + official #HEX color palette)
/// 3. 360° Turntable &amp; Emote Clip Recorder (Pure C# GIF89a, PNG Sequence, and optional ffmpeg WebM/MP4)
/// </summary>
public sealed partial class CommunityExportPanel : VBoxContainer
{
    public event Action<GlamourCardRequest>? GenerateGlamourCardRequested;
    public event Action<GlamourCardRequest>? CopyDiscordMarkdownRequested;
    public event Action<TurnaroundSheetRequest>? GenerateTurnaroundRequested;
    public event Action<TurntableRecordRequest>? StartRecordingRequested;
    public event Action? CancelRecordingRequested;
    public event Action? OpenExportsFolderRequested;

    // Glamour Card widgets
    private LineEdit _cardTitleEdit = null!;
    private LineEdit _cardCharNameEdit = null!;
    private LineEdit _cardServerEdit = null!;
    private OptionButton _cardLayoutOption = null!;
    private OptionButton _cardThemeOption = null!;
    private CheckBox _cardUseStudioBgCheck = null!;
    private CheckBox _cardIncludeEmptyCheck = null!;
    private Button _cardGenerateBtn = null!;

    // Turnaround Sheet widgets
    private LineEdit _turnTitleEdit = null!;
    private OptionButton _turnBgOption = null!;
    private OptionButton _turnSideOption = null!;
    private CheckBox _turnGuidesCheck = null!;
    private CheckBox _turnNeutralColorsCheck = null!;
    private Button _turnGenerateBtn = null!;

    // Turntable & Emote Recorder widgets
    private OptionButton _recModeOption = null!;
    private OptionButton _recFormatOption = null!;
    private Label _recFfmpegHintLbl = null!;
    private OptionButton _recResOption = null!;
    private OptionButton _recFpsOption = null!;
    private Control _recDurRow = null!;
    private HSlider _recDurSlider = null!;
    private Label _recDurValLbl = null!;
    private Control _recDirRow = null!;
    private OptionButton _recDirOption = null!;
    private CheckBox _recTransparentCheck = null!;
    private CheckBox _recFreezeAnimCheck = null!;
    private ProgressBar _recProgressBar = null!;
    private Label _recStatusLbl = null!;
    private Button _recStartBtn = null!;
    private Button _recCancelBtn = null!;

    private bool _hasFfmpeg;
    private bool _isBusy;

    public CommunityExportPanel()
    {
        AddThemeConstantOverride("separation", 10);
        _hasFfmpeg = !string.IsNullOrEmpty(GifEncoder.FindFfmpegPath());
        BuildUI();
    }

    public void SetBusy(bool busy, string? statusText = null, float progress = 0f, bool recording = false)
    {
        _isBusy = busy;
        _cardGenerateBtn.Disabled = busy;
        _turnGenerateBtn.Disabled = busy;
        _recStartBtn.Disabled = busy;
        _recCancelBtn.Visible = recording;
        _recCancelBtn.Disabled = !recording;
        _recProgressBar.Visible = busy || progress > 0.001f;
        _recProgressBar.Value = Math.Clamp(progress * 100.0, 0.0, 100.0);
        if (statusText is not null)
            _recStatusLbl.Text = statusText;
    }

    public void UpdateProgress(float progress01, string statusText)
    {
        _recProgressBar.Visible = true;
        _recProgressBar.Value = Math.Clamp(progress01 * 100.0, 0.0, 100.0);
        _recStatusLbl.Text = statusText;
    }

    private void BuildUI()
    {
        // === CARD 1: GLAMOUR CARD (EORZEA COLLECTION STYLE) ===
        var cardBody = CreateCollapsibleCard(L.T("exp.sec.card"), initiallyOpen: true);

        _cardTitleEdit = AddLabeledLineEdit(cardBody, L.T("exp.card.title_lbl"), L.T("exp.card.title_ph"));
        _cardCharNameEdit = AddLabeledLineEdit(cardBody, L.T("exp.card.char_lbl"), L.T("exp.card.char_ph"));
        _cardServerEdit = AddLabeledLineEdit(cardBody, L.T("exp.card.server_lbl"), L.T("exp.card.server_ph"));

        _cardLayoutOption = AddLabeledOption(cardBody, L.T("exp.card.layout"),
        [
            L.T("exp.card.layout_landscape"),
            L.T("exp.card.layout_portrait")
        ]);

        _cardThemeOption = AddLabeledOption(cardBody, L.T("exp.card.theme"),
        [
            L.T("exp.card.theme_aether"),
            L.T("exp.card.theme_parchment"),
            L.T("exp.card.theme_minimal")
        ]);

        _cardUseStudioBgCheck = new CheckBox
        {
            Text = L.T("exp.card.use_studio_bg"),
            ButtonPressed = false,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _cardUseStudioBgCheck.AddThemeFontSizeOverride("font_size", 11);
        cardBody.AddChild(_cardUseStudioBgCheck);

        _cardIncludeEmptyCheck = new CheckBox
        {
            Text = L.T("exp.card.include_empty"),
            ButtonPressed = false,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _cardIncludeEmptyCheck.AddThemeFontSizeOverride("font_size", 11);
        cardBody.AddChild(_cardIncludeEmptyCheck);

        var cardBtnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cardBtnRow.AddThemeConstantOverride("separation", 6);
        _cardGenerateBtn = new Button
        {
            Text = L.T("exp.card.generate_btn"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 30)
        };
        _cardGenerateBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_cardGenerateBtn, highlighted: true);
        _cardGenerateBtn.Pressed += () =>
        {
            if (!_isBusy)
                GenerateGlamourCardRequested?.Invoke(ReadGlamourCardRequest());
        };

        var copyMdBtn = new Button
        {
            Text = L.T("exp.card.copy_md_short"),
            TooltipText = L.T("exp.card.copy_md"),
            CustomMinimumSize = new Vector2(118, 30)
        };
        copyMdBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(copyMdBtn);
        copyMdBtn.Pressed += () => CopyDiscordMarkdownRequested?.Invoke(ReadGlamourCardRequest());

        cardBtnRow.AddChild(_cardGenerateBtn);
        cardBtnRow.AddChild(copyMdBtn);
        cardBody.AddChild(cardBtnRow);

        // === CARD 2: ARTIST TURNAROUND REFERENCE SHEET ===
        var turnBody = CreateCollapsibleCard(L.T("exp.sec.turnaround"), initiallyOpen: true);

        _turnTitleEdit = AddLabeledLineEdit(turnBody, L.T("exp.turn.title_lbl"), L.T("exp.turn.title_ph"));

        _turnBgOption = AddLabeledOption(turnBody, L.T("exp.turn.bg"),
        [
            L.T("exp.turn.bg_grey"),
            L.T("exp.turn.bg_light"),
            L.T("exp.turn.bg_dark"),
            L.T("exp.turn.bg_transparent")
        ]);

        _turnSideOption = AddLabeledOption(turnBody, L.T("exp.turn.side"),
        [
            L.T("exp.turn.side_right"),
            L.T("exp.turn.side_left")
        ]);

        _turnGuidesCheck = new CheckBox
        {
            Text = L.T("exp.turn.guides"),
            ButtonPressed = true,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _turnGuidesCheck.AddThemeFontSizeOverride("font_size", 11);
        turnBody.AddChild(_turnGuidesCheck);

        _turnNeutralColorsCheck = new CheckBox
        {
            Text = L.T("exp.turn.neutral_colors"),
            ButtonPressed = true,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _turnNeutralColorsCheck.AddThemeFontSizeOverride("font_size", 11);
        turnBody.AddChild(_turnNeutralColorsCheck);

        var turnHint = new Label
        {
            Text = L.T("exp.turn.hint"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        turnHint.AddThemeFontSizeOverride("font_size", 10);
        turnBody.AddChild(turnHint);

        _turnGenerateBtn = new Button
        {
            Text = L.T("exp.turn.generate_btn"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 30)
        };
        _turnGenerateBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_turnGenerateBtn, highlighted: true);
        _turnGenerateBtn.Pressed += () =>
        {
            if (!_isBusy)
                GenerateTurnaroundRequested?.Invoke(ReadTurnaroundRequest());
        };
        turnBody.AddChild(_turnGenerateBtn);

        // === CARD 3: 360° TURNTABLE & EMOTE CLIP RECORDER (GIF / PNG / VIDEO) ===
        var recBody = CreateCollapsibleCard(L.T("exp.sec.turntable"), initiallyOpen: true);

        _recModeOption = AddLabeledOption(recBody, L.T("exp.rec.mode"),
        [
            L.T("exp.rec.mode_turntable"),
            L.T("exp.rec.mode_emote")
        ]);
        _recModeOption.ItemSelected += idx =>
        {
            bool isTurntable = (int)idx == (int)TurntableCaptureMode.Turntable360;
            _recDurRow.Visible = isTurntable;
            _recDirRow.Visible = isTurntable;
            _recFreezeAnimCheck.Visible = isTurntable;
        };

        string webmSuffix = _hasFfmpeg ? " (ffmpeg)" : " (ffmpeg N/A)";
        _recFormatOption = AddLabeledOption(recBody, L.T("exp.rec.format"),
        [
            L.T("exp.rec.fmt_gif"),
            L.T("exp.rec.fmt_png"),
            L.T("exp.rec.fmt_webm") + webmSuffix,
            L.T("exp.rec.fmt_mp4") + webmSuffix
        ]);
        if (!_hasFfmpeg)
        {
            _recFormatOption.SetItemDisabled((int)TurntableOutputFormat.WebmVideo, true);
            _recFormatOption.SetItemDisabled((int)TurntableOutputFormat.Mp4Video, true);
        }
        _recFormatOption.ItemSelected += idx =>
        {
            var fmt = (TurntableOutputFormat)(int)idx;
            _recTransparentCheck.Disabled = fmt == TurntableOutputFormat.Mp4Video;
            if (fmt == TurntableOutputFormat.Mp4Video)
                _recTransparentCheck.ButtonPressed = false;
        };

        _recFfmpegHintLbl = new Label
        {
            Text = _hasFfmpeg ? L.T("exp.rec.ffmpeg_ok") : L.T("exp.rec.ffmpeg_missing"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = _hasFfmpeg ? new Color(0.55f, 0.88f, 0.65f, 0.9f) : XivTheme.TextMuted
        };
        _recFfmpegHintLbl.AddThemeFontSizeOverride("font_size", 10);
        recBody.AddChild(_recFfmpegHintLbl);

        _recResOption = AddLabeledOption(recBody, L.T("exp.rec.resolution"),
        [
            "480p (854×480)",
            "720p (1280×720)",
            "1080p (1920×1080)",
            L.T("exp.rec.res_square")
        ]);
        _recResOption.Select((int)TurntableResolution.R720p);

        _recFpsOption = AddLabeledOption(recBody, "FPS:",
        [
            "15 fps",
            "20 fps",
            "24 fps",
            "30 fps"
        ]);
        _recFpsOption.Select(1); // 20 fps default (smooth & compact GIF!)

        // Duration slider (for Turntable 360)
        var durRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        durRow.AddThemeConstantOverride("separation", 6);
        var durLbl = new Label { Text = L.T("exp.rec.duration"), CustomMinimumSize = new Vector2(98, 0), Modulate = XivTheme.TextMuted, ClipText = true };
        durLbl.AddThemeFontSizeOverride("font_size", 11);
        _recDurSlider = new HSlider
        {
            MinValue = 2.0,
            MaxValue = 8.0,
            Step = 0.5,
            Value = 4.0,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        _recDurValLbl = new Label { Text = "4.0s", CustomMinimumSize = new Vector2(40, 0), HorizontalAlignment = HorizontalAlignment.Right, Modulate = XivTheme.TextPrimary };
        _recDurValLbl.AddThemeFontSizeOverride("font_size", 11);
        _recDurSlider.ValueChanged += v => _recDurValLbl.Text = $"{v:F1}s";
        durRow.AddChild(durLbl);
        durRow.AddChild(_recDurSlider);
        durRow.AddChild(_recDurValLbl);
        _recDurRow = durRow;
        recBody.AddChild(durRow);

        var dirRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        dirRow.AddThemeConstantOverride("separation", 6);
        var dirLbl = new Label { Text = L.T("exp.rec.direction"), CustomMinimumSize = new Vector2(98, 0), Modulate = XivTheme.TextMuted, ClipText = true };
        dirLbl.AddThemeFontSizeOverride("font_size", 11);
        _recDirOption = new OptionButton { ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _recDirOption.AddThemeFontSizeOverride("font_size", 11);
        _recDirOption.AddItem(L.T("exp.rec.dir_cw"), 0);
        _recDirOption.AddItem(L.T("exp.rec.dir_ccw"), 1);
        dirRow.AddChild(dirLbl);
        dirRow.AddChild(_recDirOption);
        _recDirRow = dirRow;
        recBody.AddChild(dirRow);

        _recTransparentCheck = new CheckBox
        {
            Text = L.T("exp.rec.transparent"),
            ButtonPressed = false,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _recTransparentCheck.AddThemeFontSizeOverride("font_size", 11);
        recBody.AddChild(_recTransparentCheck);

        _recFreezeAnimCheck = new CheckBox
        {
            Text = L.T("exp.rec.freeze_anim"),
            ButtonPressed = false,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _recFreezeAnimCheck.AddThemeFontSizeOverride("font_size", 11);
        recBody.AddChild(_recFreezeAnimCheck);

        _recProgressBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 0,
            Visible = false,
            CustomMinimumSize = new Vector2(0, 18),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        recBody.AddChild(_recProgressBar);

        _recStatusLbl = new Label
        {
            Text = L.T("exp.rec.ready"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        _recStatusLbl.AddThemeFontSizeOverride("font_size", 10);
        recBody.AddChild(_recStatusLbl);

        var recBtnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        recBtnRow.AddThemeConstantOverride("separation", 6);
        _recStartBtn = new Button
        {
            Text = L.T("exp.rec.start_btn"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 30)
        };
        _recStartBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_recStartBtn, highlighted: true);
        _recStartBtn.Pressed += () =>
        {
            if (!_isBusy)
                StartRecordingRequested?.Invoke(ReadRecordRequest());
        };

        _recCancelBtn = new Button
        {
            Text = L.T("crop.cancel"),
            Visible = false,
            CustomMinimumSize = new Vector2(88, 30)
        };
        _recCancelBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_recCancelBtn);
        _recCancelBtn.Pressed += () => CancelRecordingRequested?.Invoke();

        var openFolderBtn = new Button
        {
            Text = L.T("studio.preset.folder"),
            TooltipText = L.T("photo.open_folder.tip"),
            CustomMinimumSize = new Vector2(64, 30)
        };
        openFolderBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(openFolderBtn);
        openFolderBtn.Pressed += () => OpenExportsFolderRequested?.Invoke();

        recBtnRow.AddChild(_recStartBtn);
        recBtnRow.AddChild(_recCancelBtn);
        recBtnRow.AddChild(openFolderBtn);
        recBody.AddChild(recBtnRow);
    }

    private GlamourCardRequest ReadGlamourCardRequest() => new(
        _cardTitleEdit.Text,
        _cardCharNameEdit.Text,
        _cardServerEdit.Text,
        (GlamourCardLayout)_cardLayoutOption.Selected,
        (GlamourCardTheme)_cardThemeOption.Selected,
        _cardUseStudioBgCheck.ButtonPressed,
        _cardIncludeEmptyCheck.ButtonPressed);

    private TurnaroundSheetRequest ReadTurnaroundRequest() => new(
        _turnTitleEdit.Text,
        (TurnaroundBgMode)_turnBgOption.Selected,
        (TurnaroundSideView)_turnSideOption.Selected,
        _turnGuidesCheck.ButtonPressed,
        _turnNeutralColorsCheck.ButtonPressed);

    private TurntableRecordRequest ReadRecordRequest()
    {
        int fps = _recFpsOption.Selected switch
        {
            0 => 15,
            1 => 20,
            2 => 24,
            _ => 30
        };
        return new TurntableRecordRequest(
            (TurntableCaptureMode)_recModeOption.Selected,
            (TurntableOutputFormat)_recFormatOption.Selected,
            (TurntableResolution)_recResOption.Selected,
            fps,
            (float)_recDurSlider.Value,
            _recDirOption.Selected == 1,
            _recTransparentCheck.ButtonPressed,
            _recFreezeAnimCheck.ButtonPressed);
    }

    private static LineEdit AddLabeledLineEdit(VBoxContainer parent, string label, string placeholder)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        var lbl = new Label { Text = label, CustomMinimumSize = new Vector2(98, 0), Modulate = XivTheme.TextMuted, ClipText = true };
        lbl.AddThemeFontSizeOverride("font_size", 11);
        var edit = new LineEdit { PlaceholderText = placeholder, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        edit.AddThemeFontSizeOverride("font_size", 11);
        row.AddChild(lbl);
        row.AddChild(edit);
        parent.AddChild(row);
        return edit;
    }

    private static OptionButton AddLabeledOption(VBoxContainer parent, string label, IReadOnlyList<string> items)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        var lbl = new Label { Text = label, CustomMinimumSize = new Vector2(98, 0), Modulate = XivTheme.TextGold, ClipText = true };
        lbl.AddThemeFontSizeOverride("font_size", 11);
        var opt = new OptionButton { ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        opt.AddThemeFontSizeOverride("font_size", 11);
        for (int i = 0; i < items.Count; i++)
            opt.AddItem(items[i], i);
        opt.Select(0);
        row.AddChild(lbl);
        row.AddChild(opt);
        parent.AddChild(row);
        return opt;
    }

    private VBoxContainer CreateCollapsibleCard(string title, bool initiallyOpen)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = XivTheme.SurfaceCard,
            BorderColor = XivTheme.GoldBorder,
            BorderWidthLeft = 3,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        });
        AddChild(card);

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 7);
        card.AddChild(root);

        bool isOpen = initiallyOpen;
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = isOpen };
        body.AddThemeConstantOverride("separation", 6);

        var hdrBtn = new Button
        {
            Alignment = HorizontalAlignment.Left,
            Text = $"{(isOpen ? "▾" : "▸")}  {title}",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            CustomMinimumSize = new Vector2(0, 26)
        };
        hdrBtn.AddThemeFontSizeOverride("font_size", 12);
        XivTheme.StylePillActionButton(hdrBtn, highlighted: isOpen);
        hdrBtn.Pressed += () =>
        {
            isOpen = !isOpen;
            body.Visible = isOpen;
            hdrBtn.Text = $"{(isOpen ? "▾" : "▸")}  {title}";
            XivTheme.StylePillActionButton(hdrBtn, highlighted: isOpen);
        };

        root.AddChild(hdrBtn);
        root.AddChild(body);
        return body;
    }
}
