using Godot;
using XivViewer.Core.Decoders;
using XivViewer.Core.Models;
using XivViewer.Core.Services;
using XivViewer.Godot.Rendering;

namespace XivViewer.Godot.UI;

/// <summary>
/// MVP 3 Tab ("Poses / Emotes"):
/// - Search & play 250+ official FFXIV in-game Emotes (.pap) with Play/Pause, Loop, Scrubber & Speed.
/// - Manual Bone Pose Editor with X/Y/Z rotation sliders, curated friendly bone names, and Save/Load Pose JSON.
/// </summary>
public sealed partial class PoseEmotePanel : VBoxContainer
{
    public event Action? EnsureWeaponDrawnRequested;
    public event Action<bool>? WeaponSheathedToggleRequested;
    public event Action<List<EmotePropSpec>>? EmotePropsRequested;

    private GameDataService? _gameData;
    private TextureDecoder? _textureDecoder;
    private EmoteCatalog? _emotes;
    private CharacterCatalog? _icons;
    private HavokSplineDecoder? _splineDecoder;
    private PoseController? _poseController;
    private XivSkeleton? _currentSkeleton;
    private WeaponItem? _equippedWeapon;
    private bool _weaponsSheathed;
    private int _currentRaceCode = 801;
    private int _currentFaceSkelId = 2;

    // Default Posture (Creator A-Pose vs In-Game Idle + Weapon Drawn/Sheathed + Stand/Sit/Lie + /cpose)
    private bool _useInGameIdlePose;
    private IdleStance _idleStance = IdleStance.Standing;
    private int _cposeIndex;
    private List<ChangePoseOption> _cposeOptions = new();
    private OptionButton _idleModeOption = null!;
    private VBoxContainer _inGameIdleBox = null!;
    private Button _weaponSheathedBtn = null!;
    private Button _weaponDrawnBtn = null!;
    private VBoxContainer _stanceSection = null!;
    private Button _standBtn = null!;
    private Button _sitChairBtn = null!;
    private Button _sitGroundBtn = null!;
    private Button _lieDownBtn = null!;
    private Button _cposePrevBtn = null!;
    private Button _cposeCycleBtn = null!;
    private Button _cposeNextBtn = null!;

    private Label _summaryLabel = null!;
    private const int AllCategoriesId = 999;
    private OptionButton _groupFilter = null!;
    private LineEdit _emoteSearchEdit = null!;
    private VBoxContainer _emoteListBox = null!;
    private readonly HashSet<EmoteGroup> _collapsedGroups = new();
    private Label _playingLabel = null!;
    private Button _playPauseBtn = null!;
    private HSlider _timelineSlider = null!;
    private Label _timeLabel = null!;
    private bool _suppressTimeline;

    // Facial Expression Controls
    private OptionButton _expressionSelector = null!;
    private CheckBox _autoBlinkCheck = null!;
    private IReadOnlyList<FacialExpressionInfo> _expressions = [];

    // Manual Pose Editor widgets
    private OptionButton _boneSelector = null!;
    private CheckBox _showAllBonesCheck = null!;
    private HSlider _rotXSlider = null!;
    private HSlider _rotYSlider = null!;
    private HSlider _rotZSlider = null!;
    private Label _rotXVal = null!;
    private Label _rotYVal = null!;
    private Label _rotZVal = null!;
    private Label _poseStatusLabel = null!;
    private FileDialog _loadPoseDialog = null!;
    private bool _suppressSliders;

    private static readonly Dictionary<uint, ImageTexture?> _emoteIconCache = new();

    private static readonly string[] CuratedBoneNames =
    [
        "j_kao", "j_kubi", "j_f_ago", "j_f_eye_l", "j_f_eye_r",
        "j_sebo_c", "j_sebo_b", "j_sebo_a", "j_kosi", "n_hara",
        "j_sako_l", "j_ude_a_l", "j_ude_b_l", "j_te_l",
        "j_sako_r", "j_ude_a_r", "j_ude_b_r", "j_te_r",
        "j_asi_a_l", "j_asi_b_l", "j_asi_c_l",
        "j_asi_a_r", "j_asi_b_r", "j_asi_c_r",
        "n_sippo_a", "n_sippo_b", "n_sippo_c", "n_sippo_d",
        "j_mimi_l", "j_mimi_r"
    ];

    public PoseEmotePanel()
    {
        AddThemeConstantOverride("separation", 10);
        BuildUI();
    }

    public void Initialize(
        GameDataService gameData,
        TextureDecoder textureDecoder,
        EmoteCatalog emotes,
        CharacterCatalog icons,
        HavokSplineDecoder splineDecoder,
        PoseController poseController)
    {
        _gameData = gameData;
        _textureDecoder = textureDecoder;
        _emotes = emotes;
        _icons = icons;
        _splineDecoder = splineDecoder;
        _poseController = poseController;

        _poseController.PlaybackTimeUpdated += OnPlaybackTimeUpdated;
        _emotes.EnsureLoaded();
        _expressions = _emotes.GetFacialExpressions();
        PopulateGroupDropdown();
        PopulateExpressionDropdown();
        UpdateSummaryLabel();
        RefreshEmoteList();
        RefreshIdlePoseControls(applyPose: _useInGameIdlePose);
    }

    public void UpdateWeaponState(WeaponItem? weapon, bool weaponsSheathed)
    {
        bool weaponChanged = weapon?.ItemId != _equippedWeapon?.ItemId;
        bool sheatheChanged = weaponsSheathed != _weaponsSheathed;
        if (!weaponChanged && !sheatheChanged)
            return;

        _equippedWeapon = weapon;
        _weaponsSheathed = weaponsSheathed;
        if (_emotes is null)
            return;

        if (weaponChanged)
        {
            PopulateGroupDropdown();
            UpdateSummaryLabel();
            RefreshEmoteList();
        }

        if (weaponChanged || sheatheChanged)
            _cposeIndex = 0;

        RefreshIdlePoseControls(applyPose: _useInGameIdlePose);
    }

    public void UpdateEquippedWeapon(WeaponItem? weapon)
        => UpdateWeaponState(weapon, _weaponsSheathed);

    private void UpdateSummaryLabel()
    {
        if (_emotes is null || _summaryLabel is null) return;
        int regularCount = _emotes.SearchEmotes(null, maxResults: 2000, equippedWeapon: _equippedWeapon, filterCombatByWeapon: true, includeCombatSkills: false).Count;
        _summaryLabel.Text = L.F("anim.summary", regularCount, _expressions.Count);
    }

    public override void _ExitTree()
    {
        if (_poseController is not null)
            _poseController.PlaybackTimeUpdated -= OnPlaybackTimeUpdated;
    }

    public void UpdateSkeleton(XivSkeleton? skeleton, int raceCode)
    {
        _currentSkeleton = skeleton;
        _currentRaceCode = raceCode;
        _currentFaceSkelId = skeleton?.FaceSkeletonId > 0 ? skeleton.FaceSkeletonId : 2;
        RefreshBoneDropdown();
        ApplySelectedFacialExpression();
        RefreshIdlePoseControls(applyPose: _useInGameIdlePose);
    }

    private void BuildUI()
    {
        _summaryLabel = new Label
        {
            Text = L.T("anim.loading"),
            Modulate = new Color(0.65f, 0.85f, 0.72f)
        };
        _summaryLabel.AddThemeFontSizeOverride("font_size", 11);
        AddChild(_summaryLabel);

        // === SECTION 0: DEFAULT POSTURE (CREATOR A-POSE VS IN-GAME IDLE / /cpose) ===
        AddChild(MakeHeader(L.T("anim.sec.idle")));

        var idleCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        idleCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.11f, 0.15f, 0.92f),
            BorderColor = new Color(0.28f, 0.34f, 0.45f, 0.55f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5
        });
        AddChild(idleCard);

        var idleVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        idleVBox.AddThemeConstantOverride("separation", 6);
        idleCard.AddChild(idleVBox);

        var modeRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        modeRow.AddThemeConstantOverride("separation", 6);
        var modeLbl = new Label { Text = L.T("anim.idle.mode_label"), Modulate = XivTheme.TextGold };
        modeLbl.AddThemeFontSizeOverride("font_size", 11);
        _idleModeOption = new OptionButton
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _idleModeOption.AddThemeFontSizeOverride("font_size", 11);
        _idleModeOption.AddItem(L.T("anim.idle.mode_creator"), 0);
        _idleModeOption.AddItem(L.T("anim.idle.mode_ingame"), 1);
        _idleModeOption.Select(0);
        _idleModeOption.ItemSelected += idx =>
        {
            _useInGameIdlePose = idx == 1;
            _cposeIndex = 0;
            RefreshIdlePoseControls(applyPose: true);
        };
        modeRow.AddChild(modeLbl);
        modeRow.AddChild(_idleModeOption);
        idleVBox.AddChild(modeRow);

        _inGameIdleBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _inGameIdleBox.AddThemeConstantOverride("separation", 6);
        idleVBox.AddChild(_inGameIdleBox);

        // Weapon Drawn vs Sheathed row
        var wepRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        wepRow.AddThemeConstantOverride("separation", 5);
        var wepLbl = new Label { Text = L.T("anim.idle.weapon_label"), Modulate = new Color(0.80f, 0.84f, 0.92f) };
        wepLbl.AddThemeFontSizeOverride("font_size", 11);
        _weaponSheathedBtn = new Button
        {
            Text = L.T("anim.idle.weapon_sheathed"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 26)
        };
        _weaponSheathedBtn.AddThemeFontSizeOverride("font_size", 11);
        _weaponSheathedBtn.Pressed += () => RequestWeaponSheathedFromIdle(sheathed: true);

        _weaponDrawnBtn = new Button
        {
            Text = L.T("anim.idle.weapon_drawn"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 26)
        };
        _weaponDrawnBtn.AddThemeFontSizeOverride("font_size", 11);
        _weaponDrawnBtn.Pressed += () => RequestWeaponSheathedFromIdle(sheathed: false);

        wepRow.AddChild(wepLbl);
        wepRow.AddChild(_weaponSheathedBtn);
        wepRow.AddChild(_weaponDrawnBtn);
        _inGameIdleBox.AddChild(wepRow);

        // Sheathed / Unarmed Stance selector (Stand, Sit Chair, Sit Ground, Lie Down)
        _stanceSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _stanceSection.AddThemeConstantOverride("separation", 4);
        var stanceLbl = new Label { Text = L.T("anim.idle.stance_label"), Modulate = new Color(0.80f, 0.84f, 0.92f) };
        stanceLbl.AddThemeFontSizeOverride("font_size", 11);
        _stanceSection.AddChild(stanceLbl);

        var stanceGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        stanceGrid.AddThemeConstantOverride("h_separation", 5);
        stanceGrid.AddThemeConstantOverride("v_separation", 4);
        _standBtn = MakeStanceButton(L.T("anim.idle.stand"), IdleStance.Standing);
        _sitChairBtn = MakeStanceButton(L.T("anim.idle.sit_chair"), IdleStance.SitChair);
        _sitGroundBtn = MakeStanceButton(L.T("anim.idle.sit_ground"), IdleStance.SitGround);
        _lieDownBtn = MakeStanceButton(L.T("anim.idle.lie"), IdleStance.LieDown);
        stanceGrid.AddChild(_standBtn);
        stanceGrid.AddChild(_sitChairBtn);
        stanceGrid.AddChild(_sitGroundBtn);
        stanceGrid.AddChild(_lieDownBtn);
        _stanceSection.AddChild(stanceGrid);
        _inGameIdleBox.AddChild(_stanceSection);

        // Change Pose (/cpose) cycle bar
        var cposeRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cposeRow.AddThemeConstantOverride("separation", 4);
        _cposePrevBtn = new Button { Text = "◀", CustomMinimumSize = new Vector2(28, 26) };
        _cposePrevBtn.AddThemeFontSizeOverride("font_size", 11);
        _cposePrevBtn.Pressed += () => StepChangePose(-1);

        _cposeCycleBtn = new Button
        {
            Text = L.F("anim.idle.cpose_btn", 1, 1),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            CustomMinimumSize = new Vector2(0, 26)
        };
        _cposeCycleBtn.AddThemeFontSizeOverride("font_size", 11);
        _cposeCycleBtn.Pressed += () => StepChangePose(+1);

        _cposeNextBtn = new Button { Text = "▶", CustomMinimumSize = new Vector2(28, 26) };
        _cposeNextBtn.AddThemeFontSizeOverride("font_size", 11);
        _cposeNextBtn.Pressed += () => StepChangePose(+1);

        cposeRow.AddChild(_cposePrevBtn);
        cposeRow.AddChild(_cposeCycleBtn);
        cposeRow.AddChild(_cposeNextBtn);
        _inGameIdleBox.AddChild(cposeRow);

        AddChild(new HSeparator());

        // === SECTION 1: EMOTE PLAYER ===
        AddChild(MakeHeader(L.T("anim.sec.emotes")));

        var groupRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        groupRow.AddThemeConstantOverride("separation", 6);
        var grpLbl = new Label { Text = L.T("anim.grp.label"), Modulate = XivTheme.TextGold };
        grpLbl.AddThemeFontSizeOverride("font_size", 11);
        _groupFilter = new OptionButton
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _groupFilter.AddThemeFontSizeOverride("font_size", 11);
        _groupFilter.ItemSelected += _ => RefreshEmoteList();
        groupRow.AddChild(grpLbl);
        groupRow.AddChild(_groupFilter);
        AddChild(groupRow);

        _emoteSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("anim.search.ph"),
            ClearButtonEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _emoteSearchEdit.TextChanged += _ => RefreshEmoteList();
        AddChild(_emoteSearchEdit);

        var emoteBoxPanel = new PanelContainer();
        emoteBoxPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f),
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        });
        AddChild(emoteBoxPanel);

        var emoteScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 220),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        emoteBoxPanel.AddChild(emoteScroll);

        _emoteListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _emoteListBox.AddThemeConstantOverride("separation", 3);
        emoteScroll.AddChild(_emoteListBox);

        // Playback Controls
        _playingLabel = new Label
        {
            Text = L.T("anim.none_active"),
            Modulate = new Color(0.92f, 0.84f, 0.56f)
        };
        _playingLabel.AddThemeFontSizeOverride("font_size", 12);
        AddChild(_playingLabel);

        var playRow = new HBoxContainer();
        playRow.AddThemeConstantOverride("separation", 6);
        _playPauseBtn = new Button { Text = L.T("anim.pause"), SizeFlagsHorizontal = SizeFlags.ExpandFill, Disabled = true };
        _playPauseBtn.Pressed += () =>
        {
            _poseController?.TogglePlayPause();
            UpdatePlayPauseLabel();
        };
        var stopBtn = new Button { Text = L.T("anim.stop"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        stopBtn.Pressed += () =>
        {
            _poseController?.StopAnimation();
            _playingLabel.Text = L.T("anim.none_active");
            _playPauseBtn.Disabled = true;
            UpdatePlayPauseLabel();
        };
        var loopCheck = new CheckBox { Text = L.T("anim.loop"), ButtonPressed = true };
        loopCheck.Toggled += on => { if (_poseController is not null) _poseController.Loop = on; };
        playRow.AddChild(_playPauseBtn);
        playRow.AddChild(stopBtn);
        playRow.AddChild(loopCheck);
        AddChild(playRow);

        var scrubRow = new HBoxContainer();
        scrubRow.AddThemeConstantOverride("separation", 6);
        _timelineSlider = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.01,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _timelineSlider.ValueChanged += val =>
        {
            if (_suppressTimeline) return;
            _poseController?.Seek((float)val);
        };
        _timeLabel = new Label { Text = "0.00s", CustomMinimumSize = new Vector2(78, 0), HorizontalAlignment = HorizontalAlignment.Right };
        _timeLabel.AddThemeFontSizeOverride("font_size", 11);
        scrubRow.AddChild(_timelineSlider);
        scrubRow.AddChild(_timeLabel);
        AddChild(scrubRow);

        var speedRow = new HBoxContainer();
        speedRow.AddThemeConstantOverride("separation", 6);
        var speedTitle = new Label { Text = L.T("anim.speed"), Modulate = new Color(0.8f, 0.84f, 0.92f) };
        speedTitle.AddThemeFontSizeOverride("font_size", 12);
        speedRow.AddChild(speedTitle);
        var speedSlider = new HSlider { MinValue = 0.1, MaxValue = 2.0, Step = 0.1, Value = 1.0, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var speedLbl = new Label { Text = "1.0x", CustomMinimumSize = new Vector2(36, 0), HorizontalAlignment = HorizontalAlignment.Right };
        speedLbl.AddThemeFontSizeOverride("font_size", 12);
        speedSlider.ValueChanged += v =>
        {
            speedLbl.Text = $"{v:F1}x";
            if (_poseController is not null) _poseController.PlaybackSpeed = (float)v;
        };
        speedRow.AddChild(speedSlider);
        speedRow.AddChild(speedLbl);
        AddChild(speedRow);

        AddChild(new HSeparator());

        // === SECTION 1.5: FACIAL EXPRESSIONS ===
        AddChild(MakeHeader(L.T("anim.sec.facial")));

        _expressionSelector = new OptionButton
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _expressionSelector.ItemSelected += _ => ApplySelectedFacialExpression();
        AddChild(_expressionSelector);

        _autoBlinkCheck = new CheckBox
        {
            Text = L.T("anim.autoblink"),
            ButtonPressed = true,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _autoBlinkCheck.Toggled += on =>
        {
            if (_poseController is not null) _poseController.AutoBlink = on;
        };
        AddChild(_autoBlinkCheck);

        AddChild(new HSeparator());

        // === SECTION 2: MANUAL POSE EDITOR ===
        AddChild(MakeHeader(L.T("anim.sec.pose")));

        _boneSelector = new OptionButton
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _boneSelector.ItemSelected += _ => SyncSlidersToSelectedBone();
        AddChild(_boneSelector);

        _showAllBonesCheck = new CheckBox
        {
            Text = L.T("anim.show_all_bones"),
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _showAllBonesCheck.Toggled += _ => RefreshBoneDropdown();
        AddChild(_showAllBonesCheck);

        (_rotXSlider, _rotXVal) = AddAxisRow("Rot. X", new Color(0.95f, 0.50f, 0.50f));
        (_rotYSlider, _rotYVal) = AddAxisRow("Rot. Y", new Color(0.55f, 0.92f, 0.58f));
        (_rotZSlider, _rotZVal) = AddAxisRow("Rot. Z", new Color(0.55f, 0.76f, 0.98f));

        var boneBtnRow = new HBoxContainer();
        boneBtnRow.AddThemeConstantOverride("separation", 6);
        var resetBoneBtn = new Button { Text = L.T("anim.reset_bone"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        resetBoneBtn.Pressed += () =>
        {
            var bone = GetSelectedBoneName();
            if (bone is null) return;
            _poseController?.SetManualBoneEuler(bone, Vector3.Zero);
            SyncSlidersToSelectedBone();
        };
        var resetAllPoseBtn = new Button { Text = L.T("anim.reset_all"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        resetAllPoseBtn.Pressed += () =>
        {
            _poseController?.ResetManualPose();
            SyncSlidersToSelectedBone();
        };
        boneBtnRow.AddChild(resetBoneBtn);
        boneBtnRow.AddChild(resetAllPoseBtn);
        AddChild(boneBtnRow);

        // Save / Load Pose JSON (%AppData%\XivCharViewer\Poses)
        var ioRow = new HBoxContainer();
        ioRow.AddThemeConstantOverride("separation", 6);
        var savePoseBtn = new Button { Text = L.T("anim.save_pose"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        savePoseBtn.Pressed += () =>
        {
            if (_poseController is null) return;
            var saved = _poseController.SavePoseJson($"Pose_{DateTime.Now:HHmmss}");
            _poseStatusLabel.Text = L.F("anim.pose_saved", Path.GetFileName(saved));
        };
        var loadPoseBtn = new Button { Text = L.T("anim.load_pose"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        loadPoseBtn.Pressed += () =>
        {
            string dir = Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
                "XivCharViewer",
                "Poses");
            Directory.CreateDirectory(dir);
            _loadPoseDialog.CurrentDir = dir;
            _loadPoseDialog.PopupCentered(new Vector2I(640, 420));
        };
        ioRow.AddChild(savePoseBtn);
        ioRow.AddChild(loadPoseBtn);
        AddChild(ioRow);

        _poseStatusLabel = new Label
        {
            Text = L.T("anim.pose_tip"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.72f, 0.78f, 0.88f)
        };
        _poseStatusLabel.AddThemeFontSizeOverride("font_size", 11);
        AddChild(_poseStatusLabel);

        _loadPoseDialog = new FileDialog
        {
            Title = L.T("anim.load_dialog"),
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Filters = ["*.json ; Poses JSON"],
            UseNativeDialog = true
        };
        _loadPoseDialog.FileSelected += path =>
        {
            _poseController?.LoadPoseJson(path);
            SyncSlidersToSelectedBone();
            _poseStatusLabel.Text = L.F("anim.pose_loaded", Path.GetFileName(path));
        };
        AddChild(_loadPoseDialog);
    }

    private (HSlider Slider, Label ValueLabel) AddAxisRow(string label, Color tint)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var lbl = new Label { Text = label, CustomMinimumSize = new Vector2(46, 0), Modulate = tint };
        lbl.AddThemeFontSizeOverride("font_size", 11);
        var slider = new HSlider
        {
            MinValue = -180,
            MaxValue = 180,
            Step = 1,
            Value = 0,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        var valLbl = new Label { Text = "0°", CustomMinimumSize = new Vector2(40, 0), HorizontalAlignment = HorizontalAlignment.Right };
        valLbl.AddThemeFontSizeOverride("font_size", 11);

        slider.ValueChanged += _ => OnRotationSliderChanged();
        row.AddChild(lbl);
        row.AddChild(slider);
        row.AddChild(valLbl);
        AddChild(row);
        return (slider, valLbl);
    }

    private void PopulateGroupDropdown()
    {
        if (_emotes is null || _groupFilter is null) return;
        int prevSelectedId = _groupFilter.ItemCount > 0 ? _groupFilter.GetSelectedId() : AllCategoriesId;
        _groupFilter.Clear();

        // "All Categories" strictly includes ALL 6 regular emote categories (Social, Reactions, Dances, Poses, Combat, Special)
        // and keeps Combat Skills cleanly separated in its own dedicated dropdown section!
        // NOTE: Never pass -1 to Godot OptionButton.AddItem (Godot auto-assigns id=0 == EmoteGroup.Social!).
        int regularTotal = _emotes.SearchEmotes(null, maxResults: 2000, includeCombatSkills: false).Count;
        _groupFilter.AddItem(L.F("anim.grp.all", regularTotal), AllCategoriesId);

        int restoreIdx = 0;
        EmoteGroup[] regularGroups =
        [
            EmoteGroup.Social,
            EmoteGroup.Reactions,
            EmoteGroup.Dances,
            EmoteGroup.Poses,
            EmoteGroup.Combat,
            EmoteGroup.Special
        ];
        foreach (EmoteGroup grp in regularGroups)
        {
            int count = _emotes.GetCountByGroup(grp, _equippedWeapon, filterCombatByWeapon: true);
            if (count <= 0) continue;
            int idx = _groupFilter.ItemCount;
            _groupFilter.AddItem($"{grp.ToLocalizedName()} ({count})", (int)grp);
            if ((int)grp == prevSelectedId)
                restoreIdx = idx;
        }

        // Dedicated separated section for weapon-filtered Combat Skills
        _groupFilter.AddSeparator();
        int skillCount = _emotes.GetCountByGroup(EmoteGroup.CombatSkills, _equippedWeapon, filterCombatByWeapon: true);
        string skillLabel = $"{EmoteGroup.CombatSkills.ToLocalizedName()} ({skillCount})";
        if (_equippedWeapon is not null)
        {
            var jobs = AtchService.GetWeaponProfile(_equippedWeapon).CompatibleJobs;
            if (jobs.Length > 0)
                skillLabel = $"{EmoteGroup.CombatSkills.ToLocalizedName()} — {string.Join("/", jobs)} ({skillCount})";
        }
        int skillIdx = _groupFilter.ItemCount;
        _groupFilter.AddItem(skillLabel, (int)EmoteGroup.CombatSkills);
        if ((int)EmoteGroup.CombatSkills == prevSelectedId)
            restoreIdx = skillIdx;

        _groupFilter.Select(restoreIdx);
    }

    private void RefreshEmoteList()
    {
        if (_emotes is null) return;

        foreach (Node child in _emoteListBox.GetChildren())
            child.QueueFree();

        int selectedGroupId = _groupFilter is { ItemCount: > 0 } ? _groupFilter.GetSelectedId() : AllCategoriesId;
        EmoteGroup? filter = (selectedGroupId >= 0 && selectedGroupId != AllCategoriesId)
            ? (EmoteGroup)selectedGroupId
            : null;
        string query = _emoteSearchEdit.Text?.Trim() ?? string.Empty;

        if (filter.HasValue)
        {
            var results = _emotes.SearchEmotes(query, maxResults: 2000, groupFilter: filter, equippedWeapon: _equippedWeapon, filterCombatByWeapon: true);
            if (filter.Value == EmoteGroup.CombatSkills && _equippedWeapon is null)
            {
                AddNeedWeaponHint();
                return;
            }
            if (filter.Value == EmoteGroup.Combat && _equippedWeapon is null)
                AddNeedWeaponHint();

            foreach (var emote in results)
                _emoteListBox.AddChild(CreateEmoteButton(emote));
            return;
        }

        // "All Categories" view: show ALL 6 regular emote categories (never mixing in CombatSkills!)
        var allRegular = _emotes.SearchEmotes(
            query,
            maxResults: 2000,
            groupFilter: null,
            equippedWeapon: _equippedWeapon,
            filterCombatByWeapon: true,
            includeCombatSkills: false);

        bool searching = !string.IsNullOrEmpty(query);
        EmoteGroup[] regularGroups =
        [
            EmoteGroup.Social,
            EmoteGroup.Reactions,
            EmoteGroup.Dances,
            EmoteGroup.Poses,
            EmoteGroup.Combat,
            EmoteGroup.Special
        ];

        foreach (EmoteGroup grp in regularGroups)
        {
            var groupItems = allRegular.Where(e => e.Group == grp).ToList();
            if (groupItems.Count == 0)
                continue;

            bool collapsed = !searching && _collapsedGroups.Contains(grp);
            var capturedGrp = grp;
            string grpTitle = grp.ToLocalizedName();

            var hdrBtn = new Button
            {
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 26),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Text = $"{(collapsed ? "▸" : "▾")}  {grpTitle}  ({groupItems.Count})"
            };
            hdrBtn.AddThemeFontSizeOverride("font_size", 11);
            XivTheme.StylePillActionButton(hdrBtn, highlighted: !collapsed);
            hdrBtn.Pressed += () =>
            {
                if (_collapsedGroups.Contains(capturedGrp))
                    _collapsedGroups.Remove(capturedGrp);
                else
                    _collapsedGroups.Add(capturedGrp);
                RefreshEmoteList();
            };
            _emoteListBox.AddChild(hdrBtn);

            if (!collapsed)
            {
                foreach (var emote in groupItems)
                    _emoteListBox.AddChild(CreateEmoteButton(emote));
            }
        }
    }

    private void AddNeedWeaponHint()
    {
        var hint = new Label
        {
            Text = L.T("anim.need_weapon"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.86f, 0.76f, 0.50f)
        };
        hint.AddThemeFontSizeOverride("font_size", 11);
        _emoteListBox.AddChild(hint);
    }

    private Button CreateEmoteButton(EmoteInfo emote)
    {
        var captured = emote;
        bool missingWeapon = captured.RequiresWeapon && _equippedWeapon is null;
        string displayLabel = !string.IsNullOrEmpty(captured.SlashCommand)
            ? $"{captured.Name}  ({captured.SlashCommand})"
            : captured.Name;
        string cmdTip = !string.IsNullOrEmpty(captured.SearchCommands)
            ? $"\nComando: {captured.SearchCommands}"
            : "";

        var btn = new Button
        {
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, 32),
            ExpandIcon = true,
            ClipText = true,
            Disabled = missingWeapon,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            Text = displayLabel,
            TooltipText = missingWeapon
                ? L.T("anim.need_weapon_tip") + cmdTip
                : $"{captured.Name} [{captured.Group.ToLocalizedName()}]{cmdTip}"
        };
        btn.AddThemeFontSizeOverride("font_size", 12);
        if (missingWeapon)
            btn.Modulate = new Color(0.68f, 0.68f, 0.74f, 0.78f);

        var iconTex = GetOrLoadIcon(captured.IconId);
        if (iconTex is not null)
            btn.Icon = iconTex;

        btn.Pressed += () => PlayEmote(captured);
        return btn;
    }

    private void PlayEmote(EmoteInfo emote)
    {
        if (_emotes is null || _splineDecoder is null || _poseController is null)
            return;

        if (emote.RequiresWeapon && _equippedWeapon is null)
        {
            _playingLabel.Text = L.T("anim.need_weapon");
            return;
        }

        try
        {
            bool isSheatheEmote = emote.TimelineKey.Contains("deactive", StringComparison.OrdinalIgnoreCase);
            if (emote.RequiresWeapon && !isSheatheEmote)
                EnsureWeaponDrawnRequested?.Invoke();

            string? wepBtFolder = emote.UsesWeaponFolder
                ? AtchService.GetBattleAnimFolder(_equippedWeapon)
                : null;
            var mainPapPath = _emotes.ResolvePapForRace(_currentRaceCode, emote.TimelineKey, wepBtFolder) ?? emote.PapPath;
            var mainAnim = _splineDecoder.DecodePap(mainPapPath, emote.Name);
            if (mainAnim is null)
            {
                _playingLabel.Text = $"Não foi possível decodificar: {emote.Name}";
                return;
            }

            // If this emote has a paired *_start intro timeline (e.g. /bouquet sp62_start kneeling -> sp62_loop,
            // /devourtaco sp91_start -> sp91_loop, /gridaniangulp sp72_start -> sp72_loop, dances, sit, sleep),
            // play the intro once first and transition seamlessly into the loop!
            DecodedAnimation? introAnim = null;
            if (!string.IsNullOrEmpty(emote.StartTimelineKey))
            {
                var startPapPath = _emotes.ResolvePapForRace(_currentRaceCode, emote.StartTimelineKey, wepBtFolder)
                    ?? emote.StartPapPath;
                if (!string.IsNullOrEmpty(startPapPath))
                    introAnim = _splineDecoder.DecodePap(startPapPath, emote.Name);
            }

            DecodedAnimation firstAnim = introAnim ?? mainAnim;
            DecodedAnimation? loopAnim = introAnim is not null ? mainAnim : null;

            var (firstTimedFace, firstFallbackFace) = DecodeFacialSchedule(firstAnim, emote.TimelineKey);
            var (loopTimedFace, loopFallbackFace) = loopAnim is not null
                ? DecodeFacialSchedule(loopAnim, emote.TimelineKey)
                : (null, null);

            // Resolve weapon animation clip from WeaponTimeline (e.g. Grimoire opening, Bow flexing, Sage Nouliths)
            string? weaponClip = emote.WeaponTimelineId > 0
                ? _splineDecoder.ResolveWeaponTimelineClipName(emote.WeaponTimelineId)
                : null;
            if (weaponClip is null && emote.UsesWeaponFolder)
                weaponClip = isSheatheEmote ? "cbbw_deact" : "cbbw_open";

            // Spawn any C198 emote props (prefer intro props, falling back to loop props if intro has none)
            var initialProps = firstAnim.EmoteProps.Count > 0
                ? firstAnim.EmoteProps
                : (loopAnim?.EmoteProps ?? []);
            EmotePropsRequested?.Invoke(initialProps);

            Action? onTransitionToLoop = null;
            if (loopAnim is not null)
            {
                var loopProps = loopAnim.EmoteProps;
                bool propsChanged = loopProps.Count > 0 && !PropsEqual(initialProps, loopProps);
                if (propsChanged)
                    onTransitionToLoop = () => EmotePropsRequested?.Invoke(loopProps);
            }

            // Decode real VFX (both for Combat Skills AND for Emotes with embedded .avfx like Divine Tiara, Diamond Dust, Megaflare!)
            SkillVfxInfo? firstVfx = DecodeVfxForStage(emote, firstAnim);
            SkillVfxInfo? loopVfx = loopAnim is not null ? DecodeVfxForStage(emote, loopAnim) : null;

            _poseController.PlayAnimation(
                firstAnim,
                firstFallbackFace,
                keepWeaponsVisible: emote.KeepWeaponsVisible,
                weaponClipName: weaponClip,
                skillVfx: firstVfx,
                timedFacialClips: firstTimedFace,
                nextLoopAnim: loopAnim,
                nextLoopFallbackFacial: loopFallbackFace,
                nextLoopTimedFacial: loopTimedFace,
                nextLoopSkillVfx: loopVfx,
                onTransitionToLoop: onTransitionToLoop);

            int totalFaceCues = Math.Max(firstTimedFace?.Count ?? 0, loopTimedFace?.Count ?? 0);
            string faceTag = totalFaceCues > 0
                ? $" + rosto ({totalFaceCues})"
                : (firstFallbackFace is not null ? $" + rosto ({firstFallbackFace.Name})" : "");
            string stageTag = loopAnim is not null ? " (intro→loop)" : "";
            string propTag = initialProps.Count > 0 || (loopAnim?.EmoteProps.Count ?? 0) > 0 ? " + prop" : "";
            string vfxTag = (firstVfx is not null || loopVfx is not null) ? " + VFX" : "";
            _playingLabel.Text = $"▶ {emote.Name}{stageTag} ({firstAnim.Duration:F2}s{faceTag}{propTag}{vfxTag})";
            _playPauseBtn.Disabled = false;
            UpdatePlayPauseLabel();
        }
        catch (Exception ex)
        {
            _playingLabel.Text = $"Erro ao carregar emote: {ex.Message}";
            GD.PrintErr(ex);
        }
    }

    private (Dictionary<string, DecodedAnimation>? TimedClips, DecodedAnimation? FallbackClip) DecodeFacialSchedule(
        DecodedAnimation anim,
        string timelineKey)
    {
        if (_splineDecoder is null)
            return (null, null);

        Dictionary<string, DecodedAnimation>? timed = null;
        if (anim.FacialCues.Count > 0)
        {
            timed = new Dictionary<string, DecodedAnimation>(StringComparer.OrdinalIgnoreCase);
            foreach (var cue in anim.FacialCues)
            {
                if (timed.ContainsKey(cue.ClipName))
                    continue;
                var dec = _splineDecoder.DecodeFacialClip(_currentRaceCode, _currentFaceSkelId, cue.ClipName);
                if (dec is not null)
                    timed[cue.ClipName] = dec;
            }
            if (timed.Count == 0)
                timed = null;
        }

        // Single-clip fallback for emotes without timed C010 cues
        DecodedAnimation? fallback = null;
        if (timed is null)
        {
            foreach (var clipName in anim.LinkedFacialClips)
            {
                fallback = _splineDecoder.DecodeFacialClip(_currentRaceCode, _currentFaceSkelId, clipName);
                if (fallback is not null)
                    break;
            }
            if (fallback is null && !string.IsNullOrEmpty(timelineKey))
            {
                string shortKey = timelineKey.Contains('/')
                    ? timelineKey[(timelineKey.LastIndexOf('/') + 1)..]
                    : timelineKey;
                fallback = _splineDecoder.DecodeFacialClip(_currentRaceCode, _currentFaceSkelId, shortKey);
            }
        }

        return (timed, fallback);
    }

    private SkillVfxInfo? DecodeVfxForStage(EmoteInfo emote, DecodedAnimation anim)
    {
        if (_gameData is null)
            return null;
        if (emote.Group == EmoteGroup.CombatSkills)
            return AvfxGlowDecoder.DecodeSkillVfx(_gameData, emote, _textureDecoder);
        if (anim.EmbeddedAvfxPaths.Count > 0)
            return AvfxGlowDecoder.DecodeEmoteVfx(_gameData, anim.EmbeddedAvfxPaths, emote.Name, _textureDecoder);
        return null;
    }

    private static bool PropsEqual(List<EmotePropSpec> a, List<EmotePropSpec> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    private void OnPlaybackTimeUpdated(float current, float duration)
    {
        _suppressTimeline = true;
        _timelineSlider.MaxValue = MathF.Max(0.01f, duration);
        _timelineSlider.Value = current;
        _timeLabel.Text = $"{current:F2}s / {duration:F2}s";
        _suppressTimeline = false;
        UpdatePlayPauseLabel();
    }

    private void UpdatePlayPauseLabel()
    {
        if (_poseController is null) return;
        _playPauseBtn.Text = _poseController.IsPlaying ? L.T("anim.pause") : L.T("anim.play");
    }

    private void PopulateExpressionDropdown()
    {
        _expressionSelector.Clear();
        _expressionSelector.AddItem(L.T("anim.expr.auto"), 0);
        _expressionSelector.SetItemMetadata(0, "__AUTO__");

        _expressionSelector.AddItem(L.T("anim.expr.neutral"), 1);
        _expressionSelector.SetItemMetadata(1, "__NONE__");

        for (int i = 0; i < _expressions.Count; i++)
        {
            var expr = _expressions[i];
            int idx = _expressionSelector.ItemCount;
            _expressionSelector.AddItem(expr.Name, idx);
            _expressionSelector.SetItemMetadata(idx, expr.ClipKey);
        }

        _expressionSelector.Select(0);
    }

    private void ApplySelectedFacialExpression()
    {
        if (_poseController is null || _splineDecoder is null || _expressionSelector.ItemCount == 0)
            return;

        int sel = _expressionSelector.Selected;
        if (sel < 0 || sel >= _expressionSelector.ItemCount)
            return;

        string key = _expressionSelector.GetItemMetadata(sel).AsString();
        if (key == "__AUTO__")
        {
            _poseController.SetManualFacialExpression(null);
            return;
        }

        if (key == "__NONE__")
        {
            // Empty additive animation suppresses the emote's auto facial clip without changing rest pose
            _poseController.SetManualFacialExpression(new DecodedAnimation
            {
                Name = "Neutral",
                Duration = 0.033f,
                NumFrames = 1,
                SourceRaceCode = _currentRaceCode,
                IsAdditive = true
            });
            return;
        }

        var exprName = _expressionSelector.GetItemText(sel);
        var decoded = _splineDecoder.DecodeFacialClip(_currentRaceCode, _currentFaceSkelId, key, exprName);
        _poseController.SetManualFacialExpression(decoded);
    }

    private void RefreshBoneDropdown()
    {
        _boneSelector.Clear();
        if (_currentSkeleton is null)
            return;

        if (!_showAllBonesCheck.ButtonPressed)
        {
            foreach (var boneName in CuratedBoneNames)
            {
                int idx = _currentSkeleton.FindBone(boneName);
                if (idx >= 0)
                {
                    _boneSelector.AddItem(L.T($"bone.{boneName}"), idx);
                    _boneSelector.SetItemMetadata(_boneSelector.ItemCount - 1, boneName);
                }
            }
        }
        else
        {
            foreach (var b in _currentSkeleton.Bones)
            {
                _boneSelector.AddItem($"{b.Name} (#{b.Index})", b.Index);
                _boneSelector.SetItemMetadata(_boneSelector.ItemCount - 1, b.Name);
            }
        }

        if (_boneSelector.ItemCount > 0)
        {
            _boneSelector.Select(0);
            SyncSlidersToSelectedBone();
        }
    }

    private string? GetSelectedBoneName()
    {
        int sel = _boneSelector.Selected;
        if (sel < 0 || sel >= _boneSelector.ItemCount)
            return null;
        return _boneSelector.GetItemMetadata(sel).AsString();
    }

    private void SyncSlidersToSelectedBone()
    {
        var bone = GetSelectedBoneName();
        var euler = (bone is not null && _poseController is not null)
            ? _poseController.GetManualBoneEuler(bone)
            : Vector3.Zero;

        _suppressSliders = true;
        _rotXSlider.Value = euler.X;
        _rotYSlider.Value = euler.Y;
        _rotZSlider.Value = euler.Z;
        _rotXVal.Text = $"{euler.X:F0}°";
        _rotYVal.Text = $"{euler.Y:F0}°";
        _rotZVal.Text = $"{euler.Z:F0}°";
        _suppressSliders = false;
    }

    private void OnRotationSliderChanged()
    {
        if (_suppressSliders) return;
        var bone = GetSelectedBoneName();
        if (bone is null) return;

        var euler = new Vector3((float)_rotXSlider.Value, (float)_rotYSlider.Value, (float)_rotZSlider.Value);
        _rotXVal.Text = $"{euler.X:F0}°";
        _rotYVal.Text = $"{euler.Y:F0}°";
        _rotZVal.Text = $"{euler.Z:F0}°";
        _poseController?.SetManualBoneEuler(bone, euler);
    }

    private ImageTexture? GetOrLoadIcon(uint iconId)
    {
        if (iconId == 0 || _icons is null)
            return null;

        if (_emoteIconCache.TryGetValue(iconId, out var cached))
            return cached;

        var decoded = _icons.DecodeIcon(iconId);
        var tex = TextureBuilder.CreateTexture(decoded);
        _emoteIconCache[iconId] = tex;
        return tex;
    }

    private static Label MakeHeader(string text)
    {
        var lbl = new Label { Text = text, Modulate = new Color(0.90f, 0.92f, 0.98f) };
        lbl.AddThemeFontSizeOverride("font_size", 13);
        return lbl;
    }

    private Button MakeStanceButton(string label, IdleStance stance)
    {
        var btn = new Button
        {
            Text = label,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            CustomMinimumSize = new Vector2(0, 26)
        };
        btn.AddThemeFontSizeOverride("font_size", 11);
        btn.Pressed += () =>
        {
            if (_idleStance == stance && _useInGameIdlePose)
                return;
            _idleStance = stance;
            _cposeIndex = 0;
            RefreshIdlePoseControls(applyPose: true, playIntro: true, crossfadeSeconds: 0.25f);
        };
        return btn;
    }

    private void RequestWeaponSheathedFromIdle(bool sheathed)
    {
        if (!sheathed && _equippedWeapon is null)
            return;
        if (_weaponsSheathed == sheathed)
        {
            RefreshIdlePoseControls(applyPose: _useInGameIdlePose);
            return;
        }
        _weaponsSheathed = sheathed;
        _cposeIndex = 0;
        WeaponSheathedToggleRequested?.Invoke(sheathed);
        RefreshIdlePoseControls(applyPose: _useInGameIdlePose, playIntro: false, crossfadeSeconds: 0.20f);
    }

    private void StepChangePose(int delta)
    {
        if (_cposeOptions.Count <= 1)
            return;
        int prevIndex = _cposeIndex;
        _cposeIndex = (_cposeIndex + delta + _cposeOptions.Count) % _cposeOptions.Count;

        // Official FFXIV *_start files always begin from Pose 0 (Standard Idle).
        // Therefore:
        // - Going from Pose 0 -> Pose N: play *_start intro smoothly (short 0.20s blend-in).
        // - Going from Pose A -> Pose B (e.g. Pose 2 -> Pose 3, or back to Pose 1):
        //   crossfade directly from the live skeleton pose into the target pose loop over 0.48s
        //   so the character NEVER snaps/rewinds back to Pose 1 first!
        bool useStartIntro = prevIndex == 0 && _cposeIndex > 0;
        float blendSec = useStartIntro ? 0.20f : 0.48f;
        RefreshIdlePoseControls(applyPose: true, playIntro: useStartIntro, crossfadeSeconds: blendSec);
    }

    private void RefreshIdlePoseControls(bool applyPose, bool playIntro = false, float crossfadeSeconds = 0.0f)
    {
        if (_inGameIdleBox is null)
            return;

        _inGameIdleBox.Visible = _useInGameIdlePose;
        if (_idleModeOption is not null)
            _idleModeOption.Select(_useInGameIdlePose ? 1 : 0);

        bool hasWeapon = _equippedWeapon is not null;
        bool isDrawnIdle = hasWeapon && !_weaponsSheathed;

        XivTheme.StylePillActionButton(_weaponSheathedBtn, highlighted: !isDrawnIdle);
        XivTheme.StylePillActionButton(_weaponDrawnBtn, highlighted: isDrawnIdle);
        _weaponDrawnBtn.Disabled = !hasWeapon;
        _weaponDrawnBtn.TooltipText = hasWeapon ? "" : L.T("anim.idle.weapon_none_tip");

        _stanceSection.Visible = !isDrawnIdle;
        XivTheme.StylePillActionButton(_standBtn, highlighted: _idleStance == IdleStance.Standing);
        XivTheme.StylePillActionButton(_sitChairBtn, highlighted: _idleStance == IdleStance.SitChair);
        XivTheme.StylePillActionButton(_sitGroundBtn, highlighted: _idleStance == IdleStance.SitGround);
        XivTheme.StylePillActionButton(_lieDownBtn, highlighted: _idleStance == IdleStance.LieDown);

        if (_splineDecoder is not null && _useInGameIdlePose)
        {
            string? btFolder = isDrawnIdle ? AtchService.GetBattleAnimFolder(_equippedWeapon) : null;
            _cposeOptions = _splineDecoder.GetInGameIdlePoseOptions(_currentRaceCode, _idleStance, isDrawnIdle, btFolder);
            if (_cposeOptions.Count == 0)
                _cposeIndex = 0;
            else
                _cposeIndex = Math.Clamp(_cposeIndex, 0, _cposeOptions.Count - 1);

            int total = Math.Max(1, _cposeOptions.Count);
            _cposeCycleBtn.Text = L.F("anim.idle.cpose_btn", _cposeIndex + 1, total);
            bool multi = _cposeOptions.Count > 1;
            _cposePrevBtn.Disabled = !multi;
            _cposeCycleBtn.Disabled = !multi;
            _cposeNextBtn.Disabled = !multi;
            XivTheme.StylePillActionButton(_cposeCycleBtn, highlighted: _cposeIndex > 0);
        }

        if (!applyPose || _poseController is null || _splineDecoder is null)
            return;

        if (!_useInGameIdlePose)
        {
            _poseController.SetDefaultIdleAnimation(null, null, crossfadeSeconds: 0.25f);
            return;
        }

        if (_cposeOptions.Count == 0)
        {
            _poseController.SetDefaultIdleAnimation(null, null);
            return;
        }

        var chosen = _cposeOptions[_cposeIndex];
        DecodedAnimation? loopAnim;
        if (!string.IsNullOrEmpty(chosen.ClipName))
        {
            string? btFolder = isDrawnIdle ? AtchService.GetBattleAnimFolder(_equippedWeapon) : null;
            loopAnim = _splineDecoder.DecodeInGameIdleClip(_currentRaceCode, btFolder);
        }
        else
        {
            loopAnim = _splineDecoder.DecodePap(chosen.LoopPapPath, chosen.Label);
        }

        DecodedAnimation? introAnim = (playIntro && !string.IsNullOrEmpty(chosen.StartPapPath))
            ? _splineDecoder.DecodePap(chosen.StartPapPath, chosen.Label)
            : null;

        // Decode synchronized facial animations for BOTH the loop and intro idle / /cpose clips!
        var (loopTimedFace, loopFallbackFace) = loopAnim is not null
            ? DecodeFacialSchedule(loopAnim, string.Empty)
            : (null, null);
        var (introTimedFace, introFallbackFace) = introAnim is not null
            ? DecodeFacialSchedule(introAnim, string.Empty)
            : (null, null);

        // Lying down (Doze / Sleep) naturally closes eyes peacefully if the .pap doesn't embed an explicit cfxf_* cue
        if (!isDrawnIdle && _idleStance == IdleStance.LieDown)
        {
            if (loopTimedFace is null && loopFallbackFace is null)
                loopFallbackFace = _splineDecoder.DecodeFacialClip(_currentRaceCode, _currentFaceSkelId, "meditate");
            if (introAnim is not null && introTimedFace is null && introFallbackFace is null)
                introFallbackFace = loopFallbackFace;
        }

        // If an explicit emote is currently playing when the user changes posture/cpose, stop it so they immediately see the chosen posture
        if ((playIntro || crossfadeSeconds > 0.01f) && _poseController.ActiveEmoteName is not null)
        {
            _poseController.StopAnimation();
            _playingLabel.Text = L.T("anim.none_active");
            _playPauseBtn.Disabled = true;
            UpdatePlayPauseLabel();
        }

        _poseController.SetDefaultIdleAnimation(
            loopAnim,
            introAnim,
            fallbackFacial: loopFallbackFace,
            timedFacial: loopTimedFace,
            introFallbackFacial: introFallbackFace,
            introTimedFacial: introTimedFace,
            crossfadeSeconds: crossfadeSeconds);
    }
}
