using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;
using XivViewer.Godot.Rendering;

namespace XivViewer.Godot.UI;

/// <summary>
/// Brio Poses (.pose / .cmp) and Customize+ (Profiles, Templates, Base64, Live Bone Customizer)
/// collapsible sections inside the Plugins tab.
/// </summary>
public sealed partial class PluginsPanel
{
    private PoseController? _poseController;
    private XivSkeleton? _activeSkeleton;
    private int _activeRaceCode = 801;

    // Collapsible accordion headers & sections
    private Button _brioAccordionBtn = null!;
    private Button _cpAccordionBtn = null!;
    private VBoxContainer _brioSection = null!;
    private VBoxContainer _cpSection = null!;
    private bool _brioExpanded;
    private bool _cpExpanded;

    // Brio controls
    private CheckButton _brioEnableToggle = null!;
    private VBoxContainer _brioBody = null!;
    private OptionButton _brioScopeOption = null!;
    private CheckBox _brioRotCheck = null!;
    private CheckBox _brioPosCheck = null!;
    private CheckBox _brioScaleCheck = null!;
    private Label _brioActiveLabel = null!;
    private Label _brioDirLabel = null!;
    private LineEdit _brioSearchEdit = null!;
    private VBoxContainer _brioListBox = null!;
    private Button _brioImportBtn = null!;
    private Button _brioExportBtn = null!;
    private Button _brioBrowseBtn = null!;
    private bool _isBrioDialogOpen;
    private List<BrioPoseFileEntry> _brioPoses = new();

    // Customize+ controls
    private CheckButton _cpEnableToggle = null!;
    private VBoxContainer _cpBody = null!;
    private Label _cpSummaryLabel = null!;
    private LineEdit _cpBase64Edit = null!;
    private OptionButton _cpBoneOption = null!;
    private CheckBox _cpShowAllBonesCheck = null!;
    private CheckBox _cpLinkScaleCheck = null!;
    private HSlider _cpScaleX = null!, _cpScaleY = null!, _cpScaleZ = null!;
    private Label _cpScaleXVal = null!, _cpScaleYVal = null!, _cpScaleZVal = null!;
    private HSlider _cpPosX = null!, _cpPosY = null!, _cpPosZ = null!;
    private Label _cpPosXVal = null!, _cpPosYVal = null!, _cpPosZVal = null!;
    private HSlider _cpRotX = null!, _cpRotY = null!, _cpRotZ = null!;
    private Label _cpRotXVal = null!, _cpRotYVal = null!, _cpRotZVal = null!;
    private CheckBox _cpPropScaleCheck = null!;
    private CheckBox _cpPropPosCheck = null!;
    private CheckBox _cpPropRotCheck = null!;
    private bool _cpUpdatingSliders;
    private Label _cpDirLabel = null!;
    private LineEdit _cpSaveNameEdit = null!;
    private LineEdit _cpSearchEdit = null!;
    private VBoxContainer _cpListBox = null!;
    private Button _cpBrowseBtn = null!;
    private CustomizePlusLibrary _cpLibrary = new();
    private readonly List<string> _cpBoneNames = new();

    // Native dialogs for Brio & Customize+
    private FileDialog _brioDirDialog = null!;
    private FileDialog _brioImportDialog = null!;
    private FileDialog _brioExportDialog = null!;
    private FileDialog _cpDirDialog = null!;

    private static readonly (string Bone, string Key)[] CuratedCustomizeBones =
    [
        ("n_root", "bone.n_hara"),
        ("j_kosi", "bone.j_kosi"),
        ("j_sebo_a", "bone.j_sebo_a"),
        ("j_sebo_b", "bone.j_sebo_b"),
        ("j_sebo_c", "bone.j_sebo_c"),
        ("j_mune_l", "Left Bust (j_mune_l)"),
        ("j_mune_r", "Right Bust (j_mune_r)"),
        ("j_kubi", "bone.j_kubi"),
        ("j_kao", "bone.j_kao"),
        ("j_sako_l", "bone.j_sako_l"),
        ("j_sako_r", "bone.j_sako_r"),
        ("j_ude_a_l", "bone.j_ude_a_l"),
        ("j_ude_a_r", "bone.j_ude_a_r"),
        ("j_ude_b_l", "bone.j_ude_b_l"),
        ("j_ude_b_r", "bone.j_ude_b_r"),
        ("j_te_l", "bone.j_te_l"),
        ("j_te_r", "bone.j_te_r"),
        ("j_asi_a_l", "bone.j_asi_a_l"),
        ("j_asi_a_r", "bone.j_asi_a_r"),
        ("j_asi_b_l", "bone.j_asi_b_l"),
        ("j_asi_b_r", "bone.j_asi_b_r"),
        ("j_asi_c_l", "bone.j_asi_c_l"),
        ("j_asi_c_r", "bone.j_asi_c_r"),
        ("j_asi_d_l", "Left Foot (j_asi_d_l)"),
        ("j_asi_d_r", "Right Foot (j_asi_d_r)"),
        ("n_sippo_a", "bone.n_sippo_a"),
        ("n_sippo_b", "bone.n_sippo_b"),
        ("n_sippo_c", "bone.n_sippo_c"),
        ("n_sippo_d", "bone.n_sippo_d"),
        ("j_mimi_l", "bone.j_mimi_l"),
        ("j_mimi_r", "bone.j_mimi_r"),
        ("j_zera_a_l", "Viera Ear L (j_zera_a_l)"),
        ("j_zera_a_r", "Viera Ear R (j_zera_a_r)"),
        ("j_f_eye_l", "bone.j_f_eye_l"),
        ("j_f_eye_r", "bone.j_f_eye_r"),
        ("j_f_hana", "Nose (j_f_hana)"),
        ("j_ago", "bone.j_f_ago")
    ];

    public void BindPoseContext(PoseController poseController, XivSkeleton? skeleton, int raceCode)
    {
        _poseController = poseController;
        _activeSkeleton = skeleton;
        _activeRaceCode = raceCode;

        _poseController.SetCustomizePlusEnabled(_settings.EnableCustomizePlusIntegration);
        PopulateCustomizeBoneDropdown();
        SyncCustomizeSlidersFromSelectedBone();
        UpdateBrioActiveLabel();
        UpdateCustomizeSummaryLabel();
    }

    public void UpdateSkeletonContext(XivSkeleton? skeleton, int raceCode)
    {
        _activeSkeleton = skeleton;
        _activeRaceCode = raceCode;
        PopulateCustomizeBoneDropdown();
        SyncCustomizeSlidersFromSelectedBone();
    }

    private void InitializeBrioAndCustomize()
    {
        if (string.IsNullOrWhiteSpace(_settings.BrioPosesDirectory))
            _settings.BrioPosesDirectory = BrioPoseService.AutoDetectPosesDirectory();

        if (string.IsNullOrWhiteSpace(_settings.CustomizePlusDirectory))
            _settings.CustomizePlusDirectory = CustomizePlusService.AutoDetectConfigDirectory();

        _brioExpanded = _settings.EnableBrioIntegration;
        _cpExpanded = _settings.EnableCustomizePlusIntegration;

        _brioEnableToggle.SetPressedNoSignal(_settings.EnableBrioIntegration);
        _brioBody.Visible = _settings.EnableBrioIntegration;

        _cpEnableToggle.SetPressedNoSignal(_settings.EnableCustomizePlusIntegration);
        _cpBody.Visible = _settings.EnableCustomizePlusIntegration;
        _poseController?.SetCustomizePlusEnabled(_settings.EnableCustomizePlusIntegration);

        RefreshBrioPoses();
        RefreshCustomizeLibrary();
        UpdateBrioActiveLabel();
        UpdateCustomizeSummaryLabel();
    }

    private void UpdateBrioAndCustomizeHeaders()
    {
        _brioSection.Visible = _brioExpanded;
        _cpSection.Visible = _cpExpanded;

        string bArrow = _brioExpanded ? "▾" : "▸";
        string bState = _settings.EnableBrioIntegration ? L.T("plug.active") : L.T("plug.inactive");
        _brioAccordionBtn.Text = $"{bArrow}  Brio Poses   ({bState})";
        XivTheme.StylePillActionButton(_brioAccordionBtn, highlighted: _settings.EnableBrioIntegration);

        string cArrow = _cpExpanded ? "▾" : "▸";
        string cState = _settings.EnableCustomizePlusIntegration ? L.T("plug.active") : L.T("plug.inactive");
        _cpAccordionBtn.Text = $"{cArrow}  Customize+   ({cState})";
        XivTheme.StylePillActionButton(_cpAccordionBtn, highlighted: _settings.EnableCustomizePlusIntegration);
    }

    // =========================================================================
    // BRIO POSES COLLAPSIBLE SECTION
    // =========================================================================
    private void BuildBrioSection()
    {
        var outerCard = CreateCard();
        AddChild(outerCard);

        var outerVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        outerVbox.AddThemeConstantOverride("separation", 8);
        outerCard.AddChild(outerVbox);

        _brioAccordionBtn = new Button
        {
            Text = "▸  Brio Poses",
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _brioAccordionBtn.AddThemeFontSizeOverride("font_size", 12);
        _brioAccordionBtn.Pressed += () =>
        {
            _brioExpanded = !_brioExpanded;
            UpdateAccordionHeaders();
        };
        outerVbox.AddChild(_brioAccordionBtn);

        _brioSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _brioSection.AddThemeConstantOverride("separation", 8);
        outerVbox.AddChild(_brioSection);

        var toggleVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        toggleVbox.AddThemeConstantOverride("separation", 4);
        _brioSection.AddChild(toggleVbox);

        _brioEnableToggle = new CheckButton
        {
            Text = L.T("plug.brio.enable"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _brioEnableToggle.AddThemeFontSizeOverride("font_size", 12);
        _brioEnableToggle.Toggled += pressed =>
        {
            _settings.EnableBrioIntegration = pressed;
            _brioBody.Visible = pressed;
            AppSettingsService.Save(_settings);
            UpdateAccordionHeaders();
            if (pressed)
                RefreshBrioPoses();
            else
            {
                _poseController?.ClearBrioPose();
                UpdateBrioActiveLabel();
            }
        };
        toggleVbox.AddChild(_brioEnableToggle);

        var hint = new Label
        {
            Text = L.T("plug.brio.hint"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        hint.AddThemeFontSizeOverride("font_size", 10);
        toggleVbox.AddChild(hint);

        _brioBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _brioBody.AddThemeConstantOverride("separation", 8);
        _brioSection.AddChild(_brioBody);

        // Import Options (Scope + Components)
        var optCard = CreateCard();
        _brioBody.AddChild(optCard);
        var optVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        optVbox.AddThemeConstantOverride("separation", 6);
        optCard.AddChild(optVbox);

        var scopeRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scopeRow.AddThemeConstantOverride("separation", 6);
        optVbox.AddChild(scopeRow);

        var scopeLbl = new Label { Text = L.T("plug.brio.scope"), Modulate = XivTheme.TextGold };
        scopeLbl.AddThemeFontSizeOverride("font_size", 11);
        scopeRow.AddChild(scopeLbl);

        _brioScopeOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _brioScopeOption.AddThemeFontSizeOverride("font_size", 11);
        _brioScopeOption.AddItem(L.T("plug.brio.scope.full"), (int)BrioPoseScope.Full);
        _brioScopeOption.AddItem(L.T("plug.brio.scope.body"), (int)BrioPoseScope.BodyOnly);
        _brioScopeOption.AddItem(L.T("plug.brio.scope.expr"), (int)BrioPoseScope.ExpressionOnly);
        _brioScopeOption.Select(0);
        scopeRow.AddChild(_brioScopeOption);

        var compRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        compRow.AddThemeConstantOverride("separation", 10);
        optVbox.AddChild(compRow);

        _brioRotCheck = new CheckBox { Text = L.T("plug.brio.comp.rot"), ButtonPressed = true };
        _brioRotCheck.AddThemeFontSizeOverride("font_size", 11);
        _brioPosCheck = new CheckBox { Text = L.T("plug.brio.comp.pos"), ButtonPressed = false };
        _brioPosCheck.AddThemeFontSizeOverride("font_size", 11);
        _brioScaleCheck = new CheckBox { Text = L.T("plug.brio.comp.scale"), ButtonPressed = false };
        _brioScaleCheck.AddThemeFontSizeOverride("font_size", 11);
        compRow.AddChild(_brioRotCheck);
        compRow.AddChild(_brioPosCheck);
        compRow.AddChild(_brioScaleCheck);

        // Action Buttons (Import .pose / Export .pose / Clear)
        var actionRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        actionRow.AddThemeConstantOverride("separation", 6);
        optVbox.AddChild(actionRow);

        _brioImportBtn = new Button
        {
            Text = L.T("plug.brio.import_file"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _brioImportBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_brioImportBtn, highlighted: true);
        _brioImportBtn.Pressed += () =>
        {
            if (_isBrioDialogOpen) return;
            _isBrioDialogOpen = true;
            _brioImportBtn.Disabled = true;
            if (!string.IsNullOrEmpty(_settings.BrioPosesDirectory) && Directory.Exists(_settings.BrioPosesDirectory))
                _brioImportDialog.CurrentDir = _settings.BrioPosesDirectory;
            _brioImportDialog.PopupCentered(new Vector2I(720, 480));
        };
        actionRow.AddChild(_brioImportBtn);

        _brioExportBtn = new Button
        {
            Text = L.T("plug.brio.export_file"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _brioExportBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_brioExportBtn);
        _brioExportBtn.Pressed += () =>
        {
            if (_isBrioDialogOpen) return;
            _isBrioDialogOpen = true;
            _brioExportBtn.Disabled = true;
            Directory.CreateDirectory(BrioPoseService.LocalPosesDirectory);
            _brioExportDialog.CurrentDir = !string.IsNullOrEmpty(_settings.BrioPosesDirectory) && Directory.Exists(_settings.BrioPosesDirectory)
                ? _settings.BrioPosesDirectory
                : BrioPoseService.LocalPosesDirectory;
            _brioExportDialog.CurrentFile = $"XivCharViewer_{DateTime.Now:yyyyMMdd_HHmmss}.pose";
            _brioExportDialog.PopupCentered(new Vector2I(720, 480));
        };
        actionRow.AddChild(_brioExportBtn);

        var clearPoseBtn = new Button { Text = L.T("plug.brio.clear") };
        clearPoseBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(clearPoseBtn);
        clearPoseBtn.Pressed += () =>
        {
            _poseController?.ClearBrioPose();
            UpdateBrioActiveLabel();
            StatusMessage?.Invoke(L.T("plug.brio.cleared"));
        };
        actionRow.AddChild(clearPoseBtn);

        _brioActiveLabel = new Label
        {
            Text = L.T("plug.brio.no_active"),
            Modulate = XivTheme.TextMuted,
            ClipText = true
        };
        _brioActiveLabel.AddThemeFontSizeOverride("font_size", 10);
        optVbox.AddChild(_brioActiveLabel);

        // PC Poses Library Card
        var libCard = CreateCard();
        _brioBody.AddChild(libCard);
        var libVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        libVbox.AddThemeConstantOverride("separation", 6);
        libCard.AddChild(libVbox);

        var hdrRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        hdrRow.AddThemeConstantOverride("separation", 6);
        libVbox.AddChild(hdrRow);

        var libTitle = new Label
        {
            Text = L.T("plug.brio.pc_title"),
            Modulate = XivTheme.TextGold,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        libTitle.AddThemeFontSizeOverride("font_size", 12);
        hdrRow.AddChild(libTitle);

        _brioBrowseBtn = new Button { Text = L.T("plug.glam.folder") };
        _brioBrowseBtn.AddThemeFontSizeOverride("font_size", 10);
        XivTheme.StylePillActionButton(_brioBrowseBtn);
        _brioBrowseBtn.Pressed += () =>
        {
            if (_isBrioDialogOpen) return;
            _isBrioDialogOpen = true;
            _brioBrowseBtn.Disabled = true;
            if (!string.IsNullOrEmpty(_settings.BrioPosesDirectory) && Directory.Exists(_settings.BrioPosesDirectory))
                _brioDirDialog.CurrentDir = _settings.BrioPosesDirectory;
            _brioDirDialog.PopupCentered(new Vector2I(720, 480));
        };
        hdrRow.AddChild(_brioBrowseBtn);

        var refreshBrioBtn = new Button { Text = "↻" };
        refreshBrioBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(refreshBrioBtn);
        refreshBrioBtn.Pressed += RefreshBrioPoses;
        hdrRow.AddChild(refreshBrioBtn);

        _brioDirLabel = new Label
        {
            Text = "-",
            Modulate = XivTheme.TextMuted,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _brioDirLabel.AddThemeFontSizeOverride("font_size", 10);
        libVbox.AddChild(_brioDirLabel);

        _brioSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("plug.brio.filter_ph"),
            ClearButtonEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _brioSearchEdit.TextChanged += _ => RenderBrioPoseList();
        libVbox.AddChild(_brioSearchEdit);

        var brioScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 140),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        libVbox.AddChild(brioScroll);

        _brioListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _brioListBox.AddThemeConstantOverride("separation", 4);
        brioScroll.AddChild(_brioListBox);
    }

    private BrioImportOptions ReadBrioImportOptions() => new()
    {
        Scope = (BrioPoseScope)_brioScopeOption.GetSelectedId(),
        ApplyRotation = _brioRotCheck.ButtonPressed,
        ApplyPosition = _brioPosCheck.ButtonPressed,
        ApplyScale = _brioScaleCheck.ButtonPressed
    };

    private void ApplyBrioPoseFile(string filePath)
    {
        if (_poseController is null) return;
        try
        {
            var pose = BrioPoseService.LoadPoseFile(filePath);
            var opts = ReadBrioImportOptions();
            _poseController.ApplyBrioPose(pose, opts);
            UpdateBrioActiveLabel();
            StatusMessage?.Invoke(L.F("plug.brio.loaded", pose.Name, pose.Bones.Count));
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke(L.F("plug.brio.err", ex.Message));
        }
    }

    private void UpdateBrioActiveLabel()
    {
        if (_brioActiveLabel is null) return;
        if (_poseController?.ActiveBrioPoseName is string name)
        {
            _brioActiveLabel.Text = L.F("plug.brio.active_pose", name, _activeSkeleton?.Bones.Count ?? 0);
            _brioActiveLabel.Modulate = XivTheme.TextGold;
        }
        else
        {
            _brioActiveLabel.Text = L.T("plug.brio.no_active");
            _brioActiveLabel.Modulate = XivTheme.TextMuted;
        }
    }

    private void RefreshBrioPoses()
    {
        string? dir = _settings.BrioPosesDirectory;
        _brioDirLabel.Text = string.IsNullOrWhiteSpace(dir) ? "-" : dir;
        _brioDirLabel.TooltipText = dir ?? string.Empty;

        _brioPoses = BrioPoseService.ScanPoseFiles(dir, BrioPoseService.LocalPosesDirectory);
        RenderBrioPoseList();
    }

    private void RenderBrioPoseList()
    {
        foreach (Node child in _brioListBox.GetChildren())
            child.QueueFree();

        if (_brioPoses.Count == 0)
        {
            var empty = new Label
            {
                Text = L.T("plug.brio.none"),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = XivTheme.TextMuted
            };
            empty.AddThemeFontSizeOverride("font_size", 10);
            _brioListBox.AddChild(empty);
            return;
        }

        string q = _brioSearchEdit.Text.Trim();
        int shown = 0;

        foreach (var entry in _brioPoses)
        {
            if (!string.IsNullOrEmpty(q) &&
                !entry.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !entry.RelativeFolder.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 6);
            _brioListBox.AddChild(row);

            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 1);
            row.AddChild(info);

            var nameLbl = new Label
            {
                Text = entry.Name,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            nameLbl.AddThemeFontSizeOverride("font_size", 11);
            info.AddChild(nameLbl);

            string subText = string.IsNullOrEmpty(entry.RelativeFolder)
                ? entry.Extension.ToUpperInvariant()
                : $"{entry.Extension.ToUpperInvariant()} • {entry.RelativeFolder}";
            var subLbl = new Label
            {
                Text = subText,
                Modulate = XivTheme.TextMuted,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            subLbl.AddThemeFontSizeOverride("font_size", 9);
            info.AddChild(subLbl);

            string path = entry.FilePath;
            var loadBtn = new Button { Text = L.T("plug.glam.load") };
            loadBtn.AddThemeFontSizeOverride("font_size", 10);
            XivTheme.StylePillActionButton(loadBtn);
            loadBtn.Pressed += () => ApplyBrioPoseFile(path);
            row.AddChild(loadBtn);

            if (++shown >= 120) break;
        }

        if (shown == 0)
        {
            var noMatch = new Label { Text = L.T("plug.brio.no_match"), Modulate = XivTheme.TextMuted };
            noMatch.AddThemeFontSizeOverride("font_size", 10);
            _brioListBox.AddChild(noMatch);
        }
    }

    // =========================================================================
    // CUSTOMIZE+ COLLAPSIBLE SECTION
    // =========================================================================
    private void BuildCustomizePlusSection()
    {
        var outerCard = CreateCard();
        AddChild(outerCard);

        var outerVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        outerVbox.AddThemeConstantOverride("separation", 8);
        outerCard.AddChild(outerVbox);

        _cpAccordionBtn = new Button
        {
            Text = "▸  Customize+",
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _cpAccordionBtn.AddThemeFontSizeOverride("font_size", 12);
        _cpAccordionBtn.Pressed += () =>
        {
            _cpExpanded = !_cpExpanded;
            UpdateAccordionHeaders();
        };
        outerVbox.AddChild(_cpAccordionBtn);

        _cpSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _cpSection.AddThemeConstantOverride("separation", 8);
        outerVbox.AddChild(_cpSection);

        var toggleVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        toggleVbox.AddThemeConstantOverride("separation", 4);
        _cpSection.AddChild(toggleVbox);

        _cpEnableToggle = new CheckButton
        {
            Text = L.T("plug.cp.enable"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _cpEnableToggle.AddThemeFontSizeOverride("font_size", 12);
        _cpEnableToggle.Toggled += pressed =>
        {
            _settings.EnableCustomizePlusIntegration = pressed;
            _cpBody.Visible = pressed;
            AppSettingsService.Save(_settings);
            _poseController?.SetCustomizePlusEnabled(pressed);
            UpdateAccordionHeaders();
            if (pressed)
                RefreshCustomizeLibrary();
            UpdateCustomizeSummaryLabel();
        };
        toggleVbox.AddChild(_cpEnableToggle);

        var hint = new Label
        {
            Text = L.T("plug.cp.hint"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        hint.AddThemeFontSizeOverride("font_size", 10);
        toggleVbox.AddChild(hint);

        _cpBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _cpBody.AddThemeConstantOverride("separation", 8);
        _cpSection.AddChild(_cpBody);

        // Summary + Reset All row
        var sumRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        sumRow.AddThemeConstantOverride("separation", 6);
        _cpBody.AddChild(sumRow);

        _cpSummaryLabel = new Label
        {
            Text = L.T("plug.cp.none_edited"),
            Modulate = XivTheme.TextMuted,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true
        };
        _cpSummaryLabel.AddThemeFontSizeOverride("font_size", 10);
        sumRow.AddChild(_cpSummaryLabel);

        var resetAllBtn = new Button { Text = L.T("plug.cp.reset_all") };
        resetAllBtn.AddThemeFontSizeOverride("font_size", 10);
        XivTheme.StylePillActionButton(resetAllBtn);
        resetAllBtn.Pressed += () =>
        {
            _poseController?.ResetCustomizePlus();
            SyncCustomizeSlidersFromSelectedBone();
            UpdateCustomizeSummaryLabel();
            StatusMessage?.Invoke(L.T("plug.cp.none_edited"));
        };
        sumRow.AddChild(resetAllBtn);

        // Base64 Import / Export Card
        var b64Card = CreateCard();
        _cpBody.AddChild(b64Card);
        var b64Vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        b64Vbox.AddThemeConstantOverride("separation", 6);
        b64Card.AddChild(b64Vbox);

        var b64Title = new Label { Text = L.T("plug.cp.b64_title"), Modulate = XivTheme.TextGold };
        b64Title.AddThemeFontSizeOverride("font_size", 12);
        b64Vbox.AddChild(b64Title);

        _cpBase64Edit = new LineEdit
        {
            PlaceholderText = L.T("plug.cp.b64_ph"),
            ClearButtonEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        b64Vbox.AddChild(_cpBase64Edit);

        var b64BtnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        b64BtnRow.AddThemeConstantOverride("separation", 6);
        b64Vbox.AddChild(b64BtnRow);

        var pasteBtn = new Button { Text = L.T("plug.glam.paste") };
        pasteBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(pasteBtn);
        pasteBtn.Pressed += () =>
        {
            string clip = DisplayServer.ClipboardGet();
            if (!string.IsNullOrWhiteSpace(clip))
            {
                _cpBase64Edit.Text = clip.Trim();
                ImportCustomizeBase64();
            }
        };
        b64BtnRow.AddChild(pasteBtn);

        var importB64Btn = new Button
        {
            Text = L.T("plug.glam.import_b64"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        importB64Btn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(importB64Btn, highlighted: true);
        importB64Btn.Pressed += ImportCustomizeBase64;
        b64BtnRow.AddChild(importB64Btn);

        var copyB64Btn = new Button
        {
            Text = L.T("plug.glam.copy_b64"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        copyB64Btn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(copyB64Btn);
        copyB64Btn.Pressed += ExportCustomizeBase64;
        b64BtnRow.AddChild(copyB64Btn);

        // Live Body & Bone Customizer Card
        var edCard = CreateCard();
        _cpBody.AddChild(edCard);
        var edVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        edVbox.AddThemeConstantOverride("separation", 5);
        edCard.AddChild(edVbox);

        var edTitle = new Label { Text = L.T("plug.cp.editor_title"), Modulate = XivTheme.TextGold };
        edTitle.AddThemeFontSizeOverride("font_size", 12);
        edVbox.AddChild(edTitle);

        var boneRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        boneRow.AddThemeConstantOverride("separation", 6);
        edVbox.AddChild(boneRow);

        var boneLbl = new Label { Text = L.T("plug.cp.bone") };
        boneLbl.AddThemeFontSizeOverride("font_size", 11);
        boneRow.AddChild(boneLbl);

        _cpBoneOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _cpBoneOption.AddThemeFontSizeOverride("font_size", 11);
        _cpBoneOption.ItemSelected += _ => SyncCustomizeSlidersFromSelectedBone();
        boneRow.AddChild(_cpBoneOption);

        var boneOptRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        boneOptRow.AddThemeConstantOverride("separation", 10);
        edVbox.AddChild(boneOptRow);

        _cpShowAllBonesCheck = new CheckBox { Text = L.T("plug.cp.show_all"), ButtonPressed = false };
        _cpShowAllBonesCheck.AddThemeFontSizeOverride("font_size", 10);
        _cpShowAllBonesCheck.Toggled += _ => PopulateCustomizeBoneDropdown();
        boneOptRow.AddChild(_cpShowAllBonesCheck);

        _cpLinkScaleCheck = new CheckBox { Text = L.T("plug.cp.link_xyz"), ButtonPressed = true };
        _cpLinkScaleCheck.AddThemeFontSizeOverride("font_size", 10);
        boneOptRow.AddChild(_cpLinkScaleCheck);

        // Scale X/Y/Z
        AddCustomizeSubHeader(edVbox, L.T("plug.cp.scale"));
        (_cpScaleX, _cpScaleXVal) = AddCustomizeSlider(edVbox, "X", 0.1f, 3.0f, 0.01f, 1.0f, "F2", v => OnCustomizeScaleSliderChanged(0, v));
        (_cpScaleY, _cpScaleYVal) = AddCustomizeSlider(edVbox, "Y", 0.1f, 3.0f, 0.01f, 1.0f, "F2", v => OnCustomizeScaleSliderChanged(1, v));
        (_cpScaleZ, _cpScaleZVal) = AddCustomizeSlider(edVbox, "Z", 0.1f, 3.0f, 0.01f, 1.0f, "F2", v => OnCustomizeScaleSliderChanged(2, v));

        // Position X/Y/Z
        AddCustomizeSubHeader(edVbox, L.T("plug.cp.pos"));
        (_cpPosX, _cpPosXVal) = AddCustomizeSlider(edVbox, "X", -0.5f, 0.5f, 0.005f, 0.0f, "F3", _ => PushCustomizeBoneFromUi());
        (_cpPosY, _cpPosYVal) = AddCustomizeSlider(edVbox, "Y", -0.5f, 0.5f, 0.005f, 0.0f, "F3", _ => PushCustomizeBoneFromUi());
        (_cpPosZ, _cpPosZVal) = AddCustomizeSlider(edVbox, "Z", -0.5f, 0.5f, 0.005f, 0.0f, "F3", _ => PushCustomizeBoneFromUi());

        // Rotation X/Y/Z
        AddCustomizeSubHeader(edVbox, L.T("plug.cp.rot"));
        (_cpRotX, _cpRotXVal) = AddCustomizeSlider(edVbox, "X", -180f, 180f, 0.5f, 0.0f, "F1", _ => PushCustomizeBoneFromUi());
        (_cpRotY, _cpRotYVal) = AddCustomizeSlider(edVbox, "Y", -180f, 180f, 0.5f, 0.0f, "F1", _ => PushCustomizeBoneFromUi());
        (_cpRotZ, _cpRotZVal) = AddCustomizeSlider(edVbox, "Z", -180f, 180f, 0.5f, 0.0f, "F1", _ => PushCustomizeBoneFromUi());

        // Propagation toggles
        var propRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        propRow.AddThemeConstantOverride("separation", 8);
        edVbox.AddChild(propRow);

        _cpPropScaleCheck = new CheckBox { Text = L.T("plug.cp.prop_scale") };
        _cpPropScaleCheck.AddThemeFontSizeOverride("font_size", 10);
        _cpPropScaleCheck.Toggled += _ => PushCustomizeBoneFromUi();
        _cpPropPosCheck = new CheckBox { Text = L.T("plug.cp.prop_pos") };
        _cpPropPosCheck.AddThemeFontSizeOverride("font_size", 10);
        _cpPropPosCheck.Toggled += _ => PushCustomizeBoneFromUi();
        _cpPropRotCheck = new CheckBox { Text = L.T("plug.cp.prop_rot") };
        _cpPropRotCheck.AddThemeFontSizeOverride("font_size", 10);
        _cpPropRotCheck.Toggled += _ => PushCustomizeBoneFromUi();
        propRow.AddChild(_cpPropScaleCheck);
        propRow.AddChild(_cpPropPosCheck);
        propRow.AddChild(_cpPropRotCheck);

        // Mirror & Reset Bone row
        var boneActRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        boneActRow.AddThemeConstantOverride("separation", 6);
        edVbox.AddChild(boneActRow);

        var mirrorBtn = new Button { Text = L.T("plug.cp.mirror"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mirrorBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(mirrorBtn);
        mirrorBtn.Pressed += MirrorSelectedCustomizeBone;
        boneActRow.AddChild(mirrorBtn);

        var resetBoneBtn = new Button { Text = L.T("plug.cp.reset_bone"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        resetBoneBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(resetBoneBtn);
        resetBoneBtn.Pressed += () =>
        {
            string? bone = GetSelectedCustomizeBone();
            if (bone is null || _poseController is null) return;
            _poseController.SetCustomizePlusBone(bone, null);
            SyncCustomizeSlidersFromSelectedBone();
            UpdateCustomizeSummaryLabel();
        };
        boneActRow.AddChild(resetBoneBtn);

        // PC Profiles & Templates Card
        var libCard = CreateCard();
        _cpBody.AddChild(libCard);
        var libVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        libVbox.AddThemeConstantOverride("separation", 6);
        libCard.AddChild(libVbox);

        var hdrRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        hdrRow.AddThemeConstantOverride("separation", 6);
        libVbox.AddChild(hdrRow);

        var libTitle = new Label
        {
            Text = L.T("plug.cp.pc_title"),
            Modulate = XivTheme.TextGold,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        libTitle.AddThemeFontSizeOverride("font_size", 12);
        hdrRow.AddChild(libTitle);

        _cpBrowseBtn = new Button { Text = L.T("plug.glam.folder") };
        _cpBrowseBtn.AddThemeFontSizeOverride("font_size", 10);
        XivTheme.StylePillActionButton(_cpBrowseBtn);
        _cpBrowseBtn.Pressed += () =>
        {
            if (!string.IsNullOrEmpty(_settings.CustomizePlusDirectory) && Directory.Exists(_settings.CustomizePlusDirectory))
                _cpDirDialog.CurrentDir = _settings.CustomizePlusDirectory;
            _cpDirDialog.PopupCentered(new Vector2I(720, 480));
        };
        hdrRow.AddChild(_cpBrowseBtn);

        var refreshCpBtn = new Button { Text = "↻" };
        refreshCpBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(refreshCpBtn);
        refreshCpBtn.Pressed += RefreshCustomizeLibrary;
        hdrRow.AddChild(refreshCpBtn);

        _cpDirLabel = new Label
        {
            Text = "-",
            Modulate = XivTheme.TextMuted,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _cpDirLabel.AddThemeFontSizeOverride("font_size", 10);
        libVbox.AddChild(_cpDirLabel);

        // Save Template row
        var saveRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        saveRow.AddThemeConstantOverride("separation", 6);
        libVbox.AddChild(saveRow);

        _cpSaveNameEdit = new LineEdit
        {
            PlaceholderText = L.T("plug.cp.save_ph"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        saveRow.AddChild(_cpSaveNameEdit);

        var saveTplBtn = new Button { Text = L.T("plug.glam.save_json") };
        saveTplBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(saveTplBtn);
        saveTplBtn.Pressed += SaveCurrentCustomizeTemplate;
        saveRow.AddChild(saveTplBtn);

        _cpSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("plug.cp.filter_ph"),
            ClearButtonEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _cpSearchEdit.TextChanged += _ => RenderCustomizeList();
        libVbox.AddChild(_cpSearchEdit);

        var cpScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 145),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        libVbox.AddChild(cpScroll);

        _cpListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _cpListBox.AddThemeConstantOverride("separation", 4);
        cpScroll.AddChild(_cpListBox);
    }

    private static void AddCustomizeSubHeader(VBoxContainer parent, string text)
    {
        var lbl = new Label { Text = text, Modulate = XivTheme.TextGold };
        lbl.AddThemeFontSizeOverride("font_size", 10);
        parent.AddChild(lbl);
    }

    private static (HSlider Slider, Label ValueLabel) AddCustomizeSlider(
        VBoxContainer parent,
        string axis,
        float min,
        float max,
        float step,
        float defVal,
        string fmt,
        Action<float> onChanged)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        parent.AddChild(row);

        var axLbl = new Label { Text = axis, CustomMinimumSize = new Vector2(14, 0), Modulate = XivTheme.TextMuted };
        axLbl.AddThemeFontSizeOverride("font_size", 10);
        row.AddChild(axLbl);

        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = defVal,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        row.AddChild(slider);

        var valLbl = new Label
        {
            Text = defVal.ToString(fmt),
            CustomMinimumSize = new Vector2(44, 0),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        valLbl.AddThemeFontSizeOverride("font_size", 10);
        row.AddChild(valLbl);

        slider.ValueChanged += v =>
        {
            valLbl.Text = ((float)v).ToString(fmt);
            onChanged((float)v);
        };

        return (slider, valLbl);
    }

    private void PopulateCustomizeBoneDropdown()
    {
        if (_cpBoneOption is null) return;

        string? prev = GetSelectedCustomizeBone();
        _cpBoneOption.Clear();
        _cpBoneNames.Clear();

        if (_cpShowAllBonesCheck.ButtonPressed && _activeSkeleton is not null)
        {
            foreach (var bone in _activeSkeleton.Bones)
            {
                if (string.IsNullOrEmpty(bone.Name)) continue;
                _cpBoneNames.Add(bone.Name);
                _cpBoneOption.AddItem(bone.Name);
            }
        }
        else
        {
            foreach (var (bone, keyOrLabel) in CuratedCustomizeBones)
            {
                if (_activeSkeleton is not null && _activeSkeleton.FindBone(bone) < 0)
                    continue;

                string label = keyOrLabel.StartsWith("bone.", StringComparison.Ordinal)
                    ? L.T(keyOrLabel)
                    : keyOrLabel;
                if (bone == "n_root")
                    label = $"Root / Scale (n_root)";
                _cpBoneNames.Add(bone);
                _cpBoneOption.AddItem(label);
            }
        }

        if (_cpBoneNames.Count == 0)
            return;

        int sel = prev is not null ? _cpBoneNames.IndexOf(prev) : 0;
        _cpBoneOption.Select(sel >= 0 ? sel : 0);
    }

    private string? GetSelectedCustomizeBone()
    {
        if (_cpBoneOption is null || _cpBoneOption.Selected < 0 || _cpBoneOption.Selected >= _cpBoneNames.Count)
            return null;
        return _cpBoneNames[_cpBoneOption.Selected];
    }

    private void SyncCustomizeSlidersFromSelectedBone()
    {
        if (_cpScaleX is null) return;
        string? bone = GetSelectedCustomizeBone();
        var tf = (bone is not null && _poseController is not null)
            ? _poseController.GetCustomizePlusBone(bone)
            : new CustomizeBoneTransform();

        _cpUpdatingSliders = true;
        try
        {
            _cpScaleX.Value = tf.Scaling.X;
            _cpScaleY.Value = tf.Scaling.Y;
            _cpScaleZ.Value = tf.Scaling.Z;
            _cpScaleXVal.Text = tf.Scaling.X.ToString("F2");
            _cpScaleYVal.Text = tf.Scaling.Y.ToString("F2");
            _cpScaleZVal.Text = tf.Scaling.Z.ToString("F2");

            _cpPosX.Value = tf.Translation.X;
            _cpPosY.Value = tf.Translation.Y;
            _cpPosZ.Value = tf.Translation.Z;
            _cpPosXVal.Text = tf.Translation.X.ToString("F3");
            _cpPosYVal.Text = tf.Translation.Y.ToString("F3");
            _cpPosZVal.Text = tf.Translation.Z.ToString("F3");

            _cpRotX.Value = tf.Rotation.X;
            _cpRotY.Value = tf.Rotation.Y;
            _cpRotZ.Value = tf.Rotation.Z;
            _cpRotXVal.Text = tf.Rotation.X.ToString("F1");
            _cpRotYVal.Text = tf.Rotation.Y.ToString("F1");
            _cpRotZVal.Text = tf.Rotation.Z.ToString("F1");

            _cpPropScaleCheck.SetPressedNoSignal(tf.PropagateScale);
            _cpPropPosCheck.SetPressedNoSignal(tf.PropagateTranslation);
            _cpPropRotCheck.SetPressedNoSignal(tf.PropagateRotation);
        }
        finally
        {
            _cpUpdatingSliders = false;
        }
    }

    private void OnCustomizeScaleSliderChanged(int axis, float value)
    {
        if (_cpUpdatingSliders) return;
        if (_cpLinkScaleCheck.ButtonPressed)
        {
            _cpUpdatingSliders = true;
            try
            {
                if (axis != 0) { _cpScaleX.Value = value; _cpScaleXVal.Text = value.ToString("F2"); }
                if (axis != 1) { _cpScaleY.Value = value; _cpScaleYVal.Text = value.ToString("F2"); }
                if (axis != 2) { _cpScaleZ.Value = value; _cpScaleZVal.Text = value.ToString("F2"); }
            }
            finally
            {
                _cpUpdatingSliders = false;
            }
        }
        PushCustomizeBoneFromUi();
    }

    private void PushCustomizeBoneFromUi()
    {
        if (_cpUpdatingSliders || _poseController is null) return;
        string? bone = GetSelectedCustomizeBone();
        if (bone is null) return;

        var tf = new CustomizeBoneTransform
        {
            Scaling = new System.Numerics.Vector3((float)_cpScaleX.Value, (float)_cpScaleY.Value, (float)_cpScaleZ.Value),
            Translation = new System.Numerics.Vector3((float)_cpPosX.Value, (float)_cpPosY.Value, (float)_cpPosZ.Value),
            Rotation = new System.Numerics.Vector3((float)_cpRotX.Value, (float)_cpRotY.Value, (float)_cpRotZ.Value),
            PropagateScale = _cpPropScaleCheck.ButtonPressed,
            PropagateTranslation = _cpPropPosCheck.ButtonPressed,
            PropagateRotation = _cpPropRotCheck.ButtonPressed
        };

        _poseController.SetCustomizePlusBone(bone, tf);
        UpdateCustomizeSummaryLabel();
    }

    private void MirrorSelectedCustomizeBone()
    {
        if (_poseController is null) return;
        string? bone = GetSelectedCustomizeBone();
        if (bone is null) return;

        string? twin = CustomizePlusService.GetMirrorBoneName(bone);
        if (twin is null)
        {
            StatusMessage?.Invoke(L.T("plug.cp.no_mirror"));
            return;
        }

        bool isIvcs = bone.StartsWith("iv_", StringComparison.OrdinalIgnoreCase);
        var current = _poseController.GetCustomizePlusBone(bone);
        _poseController.SetCustomizePlusBone(twin, current.IsEdited(true) ? current.GetMirrored(isIvcs) : null);
        UpdateCustomizeSummaryLabel();
        StatusMessage?.Invoke(L.F("plug.cp.mirrored", bone, twin));
    }

    private void ImportCustomizeBase64()
    {
        if (_poseController is null) return;
        string raw = _cpBase64Edit.Text.Trim();
        if (string.IsNullOrEmpty(raw)) return;

        try
        {
            var tpl = CustomizePlusService.ImportFromBase64OrJson(raw);
            _poseController.SetCustomizePlusBones(tpl.Bones, enable: _settings.EnableCustomizePlusIntegration);
            SyncCustomizeSlidersFromSelectedBone();
            UpdateCustomizeSummaryLabel();
            StatusMessage?.Invoke(L.F("plug.cp.loaded", tpl.Name, tpl.EditedBoneCount));
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke(L.F("plug.cp.invalid", ex.Message));
        }
    }

    private void ExportCustomizeBase64()
    {
        if (_poseController is null) return;
        string name = string.IsNullOrWhiteSpace(_cpSaveNameEdit.Text) ? "XivCharViewer Template" : _cpSaveNameEdit.Text.Trim();
        var tpl = new CustomizeTemplate
        {
            Name = name,
            Bones = _poseController.GetActiveCustomizePlusBones()
        };

        string b64 = CustomizePlusService.ExportTemplateToBase64(tpl);
        _cpBase64Edit.Text = b64;
        DisplayServer.ClipboardSet(b64);
        StatusMessage?.Invoke(L.T("plug.cp.copied"));
    }

    private void SaveCurrentCustomizeTemplate()
    {
        if (_poseController is null) return;
        string name = string.IsNullOrWhiteSpace(_cpSaveNameEdit.Text)
            ? $"XivCharViewer_{DateTime.Now:yyyyMMdd_HHmmss}"
            : _cpSaveNameEdit.Text.Trim();

        var tpl = new CustomizeTemplate
        {
            Name = name,
            Bones = _poseController.GetActiveCustomizePlusBones()
        };

        try
        {
            string savedPath = CustomizePlusService.SaveTemplateFile(tpl);
            RefreshCustomizeLibrary();
            StatusMessage?.Invoke(L.F("plug.cp.saved", Path.GetFileName(savedPath), tpl.EditedBoneCount));
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke($"Erro ao salvar template Customize+: {ex.Message}");
        }
    }

    private void UpdateCustomizeSummaryLabel()
    {
        if (_cpSummaryLabel is null) return;
        int count = _poseController?.CustomizePlusEditedCount ?? 0;
        if (count > 0)
        {
            _cpSummaryLabel.Text = L.F("plug.cp.summary", count);
            _cpSummaryLabel.Modulate = XivTheme.TextGold;
        }
        else
        {
            _cpSummaryLabel.Text = L.T("plug.cp.none_edited");
            _cpSummaryLabel.Modulate = XivTheme.TextMuted;
        }
    }

    private void RefreshCustomizeLibrary()
    {
        string? dir = _settings.CustomizePlusDirectory;
        _cpDirLabel.Text = string.IsNullOrWhiteSpace(dir) ? "-" : dir;
        _cpDirLabel.TooltipText = dir ?? string.Empty;

        _cpLibrary = CustomizePlusService.ScanLibrary(dir);
        RenderCustomizeList();
    }

    private void RenderCustomizeList()
    {
        foreach (Node child in _cpListBox.GetChildren())
            child.QueueFree();

        if (_cpLibrary.Profiles.Count == 0 && _cpLibrary.Templates.Count == 0)
        {
            var empty = new Label
            {
                Text = L.T("plug.cp.none"),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = XivTheme.TextMuted
            };
            empty.AddThemeFontSizeOverride("font_size", 10);
            _cpListBox.AddChild(empty);
            return;
        }

        string q = _cpSearchEdit.Text.Trim();
        var templatesById = _cpLibrary.Templates.ToDictionary(t => t.UniqueId);
        int shown = 0;

        // 1. Show Profiles first (each merges all its enabled templates)
        foreach (var profile in _cpLibrary.Profiles)
        {
            if (!string.IsNullOrEmpty(q) && !profile.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;

            var merged = profile.ResolveMergedBones(templatesById);
            AddCustomizeListRow(
                profile.Name,
                $"[{L.T("plug.cp.tag_profile")}] • {merged.Count} bones",
                () =>
                {
                    if (_poseController is null) return;
                    _poseController.SetCustomizePlusBones(merged, enable: _settings.EnableCustomizePlusIntegration);
                    SyncCustomizeSlidersFromSelectedBone();
                    UpdateCustomizeSummaryLabel();
                    StatusMessage?.Invoke(L.F("plug.cp.loaded", profile.Name, merged.Count));
                });

            if (++shown >= 100) break;
        }

        // 2. Show Templates
        foreach (var tpl in _cpLibrary.Templates)
        {
            if (shown >= 120) break;
            if (!string.IsNullOrEmpty(q) && !tpl.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;

            var captured = tpl;
            AddCustomizeListRow(
                tpl.Name,
                $"[{L.T("plug.cp.tag_template")}] • {tpl.EditedBoneCount} bones",
                () =>
                {
                    if (_poseController is null) return;
                    _poseController.SetCustomizePlusBones(captured.Bones, enable: _settings.EnableCustomizePlusIntegration);
                    SyncCustomizeSlidersFromSelectedBone();
                    UpdateCustomizeSummaryLabel();
                    StatusMessage?.Invoke(L.F("plug.cp.loaded", captured.Name, captured.EditedBoneCount));
                });

            shown++;
        }

        if (shown == 0)
        {
            var noMatch = new Label { Text = L.T("plug.cp.no_match"), Modulate = XivTheme.TextMuted };
            noMatch.AddThemeFontSizeOverride("font_size", 10);
            _cpListBox.AddChild(noMatch);
        }
    }

    private void AddCustomizeListRow(string title, string subtitle, Action onLoad)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        _cpListBox.AddChild(row);

        var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        info.AddThemeConstantOverride("separation", 1);
        row.AddChild(info);

        var nameLbl = new Label
        {
            Text = title,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 11);
        info.AddChild(nameLbl);

        var subLbl = new Label
        {
            Text = subtitle,
            Modulate = XivTheme.TextMuted,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        subLbl.AddThemeFontSizeOverride("font_size", 9);
        info.AddChild(subLbl);

        var loadBtn = new Button { Text = L.T("plug.glam.load") };
        loadBtn.AddThemeFontSizeOverride("font_size", 10);
        XivTheme.StylePillActionButton(loadBtn);
        loadBtn.Pressed += onLoad;
        row.AddChild(loadBtn);
    }

    private void BuildBrioAndCustomizeDialogs()
    {
        void UnlockBrioDialogs()
        {
            _isBrioDialogOpen = false;
            _brioImportBtn.Disabled = false;
            _brioExportBtn.Disabled = false;
            _brioBrowseBtn.Disabled = false;
        }

        _brioDirDialog = new FileDialog
        {
            Title = "Selecionar pasta de Poses do Brio",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenDir,
            UseNativeDialog = true
        };
        _brioDirDialog.DirSelected += dir =>
        {
            _settings.BrioPosesDirectory = dir;
            AppSettingsService.Save(_settings);
            RefreshBrioPoses();
            UnlockBrioDialogs();
        };
        _brioDirDialog.Canceled += UnlockBrioDialogs;
        _brioDirDialog.VisibilityChanged += () => { if (!_brioDirDialog.Visible) UnlockBrioDialogs(); };
        AddChild(_brioDirDialog);

        _brioImportDialog = new FileDialog
        {
            Title = "Importar Pose Brio / Anamnesis (.pose / .cmp)",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Filters = ["*.pose ; Brio / Anamnesis Pose (*.pose)", "*.cmp ; CMTool Legacy Pose (*.cmp)"],
            UseNativeDialog = true
        };
        _brioImportDialog.FileSelected += path =>
        {
            ApplyBrioPoseFile(path);
            UnlockBrioDialogs();
        };
        _brioImportDialog.Canceled += UnlockBrioDialogs;
        _brioImportDialog.VisibilityChanged += () => { if (!_brioImportDialog.Visible) UnlockBrioDialogs(); };
        AddChild(_brioImportDialog);

        _brioExportDialog = new FileDialog
        {
            Title = "Exportar Pose Brio (.pose)",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.SaveFile,
            Filters = ["*.pose ; Brio Pose File (*.pose)"],
            UseNativeDialog = true
        };
        _brioExportDialog.FileSelected += path =>
        {
            try
            {
                if (_poseController is not null)
                {
                    var bones = _poseController.CaptureCurrentPoseForBrio();
                    string saved = BrioPoseService.SavePoseFile(path, bones, _activeRaceCode.ToString("D4"), _state.FaceId);
                    RefreshBrioPoses();
                    StatusMessage?.Invoke(L.F("plug.brio.saved", bones.Count, Path.GetFileName(saved)));
                }
            }
            catch (Exception ex)
            {
                StatusMessage?.Invoke(L.F("plug.brio.err", ex.Message));
            }
            finally
            {
                UnlockBrioDialogs();
            }
        };
        _brioExportDialog.Canceled += UnlockBrioDialogs;
        _brioExportDialog.VisibilityChanged += () => { if (!_brioExportDialog.Visible) UnlockBrioDialogs(); };
        AddChild(_brioExportDialog);

        _cpDirDialog = new FileDialog
        {
            Title = "Selecionar pasta do Customize+",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenDir,
            UseNativeDialog = true
        };
        _cpDirDialog.DirSelected += dir =>
        {
            _settings.CustomizePlusDirectory = dir;
            AppSettingsService.Save(_settings);
            RefreshCustomizeLibrary();
        };
        AddChild(_cpDirDialog);
    }
}
