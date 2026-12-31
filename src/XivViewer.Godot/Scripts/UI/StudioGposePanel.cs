using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

/// <summary>
/// Tab 5 ("Estúdio / GPose Pro") — Complete Suite:
/// - Studio Presets (.json in %AppData%\XivCharViewer\StudioPresets)
/// - GPose Camera Look-At (Off / Eyes Only / Eyes + Head + Freeze current gaze)
/// - Cinematic Camera Optics (FOV + Lens Presets, Camera Roll, Depth of Field / Bokeh with Auto-Focus)
/// - 3 Positionable GPose Lights (Omni/Directional, RGB + temperature swatches, Place at Camera, 3D markers, 6 moods)
/// - Color Filters, Bloom / Glow &amp; Vignette (8 one-click filters + full manual sliders)
/// - Custom Backdrop Image (PNG/JPG/WebP with Cover/Contain fit, Gaussian Blur, Brightness &amp; Floor toggle)
/// </summary>
public sealed partial class StudioGposePanel : VBoxContainer
{
    public event Action<LookAtMode>? LookAtModeChanged;
    public event Action<LookAtTarget>? LookAtTargetChanged;
    public event Action<bool>? LookAtFrozenChanged;
    public event Action<StudioCameraSettings>? CameraSettingsChanged;
    public event Action? ResetCameraOpticsRequested;
    public event Action<StudioLightingSettings>? LightingSettingsChanged;
    public event Action<int>? PlaceLightAtCameraRequested;
    public event Action<StudioPostProcessSettings>? PostProcessSettingsChanged;
    public event Action<string>? BackdropImageSelected;
    public event Action? BackdropImageCleared;
    public event Action<StudioBackdropSettings>? BackdropSettingsChanged;
    public event Action<string>? SavePresetRequested;
    public event Action<string>? LoadPresetRequested;
    public event Action<string>? DeletePresetRequested;

    private StudioCameraSettings _cam = new();
    private StudioLightingSettings _lights = new();
    private StudioPostProcessSettings _post = new();
    private StudioBackdropSettings _bg = new();
    private List<StudioPresetFileEntry> _presetFiles = [];
    private int _selectedLightIndex;
    private bool _suppressEvents;

    // Presets widgets
    private OptionButton _presetOption = null!;
    private LineEdit _presetNameEdit = null!;
    private Button _presetLoadBtn = null!;
    private Button _presetDeleteBtn = null!;

    // Look-At widgets
    private OptionButton _lookAtModeOption = null!;
    private OptionButton _lookAtTargetOption = null!;
    private CheckBox _lookAtFreezeCheck = null!;

    // Camera & DoF widgets
    private HSlider _fovSlider = null!;
    private Label _fovValLbl = null!;
    private HSlider _rollSlider = null!;
    private Label _rollValLbl = null!;
    private CheckBox _dofEnableCheck = null!;
    private VBoxContainer _dofBox = null!;
    private CheckBox _dofAutoFocusCheck = null!;
    private HSlider _dofDistSlider = null!;
    private Label _dofDistValLbl = null!;
    private HSlider _dofTransSlider = null!;
    private Label _dofTransValLbl = null!;
    private HSlider _dofAmountSlider = null!;
    private Label _dofAmountValLbl = null!;

    // GPose 3-Light widgets
    private CheckBox _lightsCustomCheck = null!;
    private OptionButton _lightsPresetOption = null!;
    private Label _lightsAutoHintLbl = null!;
    private VBoxContainer _lightsEditorBox = null!;
    private HSlider _ambientSlider = null!;
    private Label _ambientValLbl = null!;
    private CheckBox _lightMarkersCheck = null!;
    private readonly Button[] _lightSlotBtns = new Button[3];
    private CheckBox _slotEnableCheck = null!;
    private CheckBox _slotShadowsCheck = null!;
    private OptionButton _slotTypeOption = null!;
    private ColorPickerButton _slotColorBtn = null!;
    private HSlider _slotIntensitySlider = null!;
    private Label _slotIntensityValLbl = null!;
    private Control _slotRangeRow = null!;
    private HSlider _slotRangeSlider = null!;
    private Label _slotRangeValLbl = null!;
    private HSlider _slotAzimuthSlider = null!;
    private Label _slotAzimuthValLbl = null!;
    private HSlider _slotHeightSlider = null!;
    private Label _slotHeightValLbl = null!;
    private HSlider _slotDistanceSlider = null!;
    private Label _slotDistanceValLbl = null!;

    // Post-Processing / Filters / Bloom / Vignette widgets
    private OptionButton _filterPresetOption = null!;
    private HSlider _exposureSlider = null!;
    private Label _exposureValLbl = null!;
    private HSlider _brightnessSlider = null!;
    private Label _brightnessValLbl = null!;
    private HSlider _contrastSlider = null!;
    private Label _contrastValLbl = null!;
    private HSlider _saturationSlider = null!;
    private Label _saturationValLbl = null!;
    private HSlider _vignetteSlider = null!;
    private Label _vignetteValLbl = null!;
    private CheckBox _bloomEnableCheck = null!;
    private VBoxContainer _bloomBox = null!;
    private HSlider _bloomIntensitySlider = null!;
    private Label _bloomIntensityValLbl = null!;
    private HSlider _bloomThresholdSlider = null!;
    private Label _bloomThresholdValLbl = null!;

    // Custom Backdrop widgets
    private Label _bgStatusLbl = null!;
    private Button _bgClearBtn = null!;
    private VBoxContainer _bgControlsBox = null!;
    private OptionButton _bgFitOption = null!;
    private HSlider _bgBlurSlider = null!;
    private Label _bgBlurValLbl = null!;
    private HSlider _bgBrightSlider = null!;
    private Label _bgBrightValLbl = null!;
    private CheckBox _bgShowFloorCheck = null!;
    private FileDialog _bgFileDialog = null!;

    public StudioGposePanel()
    {
        AddThemeConstantOverride("separation", 10);
        BuildUI();
        RefreshPresetList();
    }

    public void SyncState(
        LookAtMode lookAtMode,
        LookAtTarget lookAtTarget,
        bool lookAtFrozen,
        StudioCameraSettings cam,
        StudioLightingSettings lights,
        StudioPostProcessSettings post,
        StudioBackdropSettings bg,
        string? loadedBgInfo)
    {
        _cam = cam;
        _lights = lights;
        _lights.EnsureValid();
        _post = post;
        _post.Normalize();
        _bg = bg;

        _suppressEvents = true;
        try
        {
            // Look-At
            _lookAtModeOption.Select((int)lookAtMode);
            _lookAtTargetOption.Select((int)lookAtTarget);
            _lookAtTargetOption.Disabled = lookAtMode == LookAtMode.Off;
            _lookAtFreezeCheck.Disabled = lookAtMode == LookAtMode.Off;
            _lookAtFreezeCheck.ButtonPressed = lookAtMode != LookAtMode.Off && lookAtFrozen;

            // Camera & DoF
            _fovSlider.Value = cam.Fov;
            _fovValLbl.Text = $"{cam.Fov:F0}°";
            _rollSlider.Value = cam.RollDegrees;
            _rollValLbl.Text = $"{cam.RollDegrees:F0}°";

            _dofEnableCheck.ButtonPressed = cam.DofEnabled;
            _dofBox.Visible = cam.DofEnabled;
            _dofAutoFocusCheck.ButtonPressed = cam.DofAutoFocus;
            _dofDistSlider.Editable = !cam.DofAutoFocus;
            _dofDistSlider.Value = cam.DofFocusDistance;
            _dofDistValLbl.Text = $"{cam.DofFocusDistance:F2}m";
            _dofTransSlider.Value = cam.DofTransition;
            _dofTransValLbl.Text = $"{cam.DofTransition:F1}m";
            _dofAmountSlider.Value = cam.DofBlurAmount;
            _dofAmountValLbl.Text = $"{cam.DofBlurAmount * 100f / 0.35f:F0}%";

            // Lighting
            SyncLightingWidgetsNoSignal();

            // Post-Processing
            SyncPostProcessWidgetsNoSignal();

            // Backdrop
            bool hasBg = !string.IsNullOrEmpty(loadedBgInfo);
            _bgStatusLbl.Text = hasBg ? loadedBgInfo! : L.T("studio.bg.none");
            _bgClearBtn.Disabled = !hasBg;
            _bgControlsBox.Visible = hasBg;
            _bgFitOption.Select((int)bg.FitMode);
            _bgBlurSlider.Value = bg.BlurAmount * 100f;
            _bgBlurValLbl.Text = $"{bg.BlurAmount * 100f:F0}%";
            _bgBrightSlider.Value = bg.Brightness * 100f;
            _bgBrightValLbl.Text = $"{bg.Brightness * 100f:F0}%";
            _bgShowFloorCheck.ButtonPressed = bg.ShowFloorWithImage;
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    public void SyncLookAtUi(LookAtMode mode, LookAtTarget target, bool frozen)
    {
        _suppressEvents = true;
        _lookAtModeOption.Select((int)mode);
        _lookAtTargetOption.Select((int)target);
        _lookAtTargetOption.Disabled = mode == LookAtMode.Off;
        _lookAtFreezeCheck.Disabled = mode == LookAtMode.Off;
        _lookAtFreezeCheck.ButtonPressed = mode != LookAtMode.Off && frozen;
        _suppressEvents = false;
    }

    public void SyncExposureFromToolbar(float exposure)
    {
        _post.Exposure = Math.Clamp(exposure, 0.45f, 1.65f);
        _suppressEvents = true;
        _exposureSlider.Value = _post.Exposure;
        _exposureValLbl.Text = $"{_post.Exposure:F2}";
        _suppressEvents = false;
    }

    public void SyncLightingFromModel()
    {
        _suppressEvents = true;
        SyncLightingWidgetsNoSignal();
        _suppressEvents = false;
    }

    public void SetBackdropStatus(string? infoText, bool hasImage)
    {
        _bgStatusLbl.Text = hasImage && !string.IsNullOrEmpty(infoText) ? infoText : L.T("studio.bg.none");
        _bgClearBtn.Disabled = !hasImage;
        _bgControlsBox.Visible = hasImage;
    }

    public void RefreshPresetList(string? selectFilePath = null)
    {
        _presetFiles = StudioPresetService.ListPresets();
        _presetOption.Clear();

        if (_presetFiles.Count == 0)
        {
            _presetOption.AddItem(L.T("studio.preset.none"), 0);
            _presetOption.Select(0);
            _presetLoadBtn.Disabled = true;
            _presetDeleteBtn.Disabled = true;
            return;
        }

        int selectIdx = 0;
        for (int i = 0; i < _presetFiles.Count; i++)
        {
            _presetOption.AddItem(_presetFiles[i].Name, i);
            if (!string.IsNullOrEmpty(selectFilePath) &&
                string.Equals(_presetFiles[i].FilePath, selectFilePath, StringComparison.OrdinalIgnoreCase))
            {
                selectIdx = i;
            }
        }
        _presetOption.Select(selectIdx);
        _presetLoadBtn.Disabled = false;
        _presetDeleteBtn.Disabled = false;
    }

    private void SyncLightingWidgetsNoSignal()
    {
        _lights.EnsureValid();
        _lightsCustomCheck.ButtonPressed = _lights.UseCustomLights;
        _lightsAutoHintLbl.Visible = !_lights.UseCustomLights;
        _lightsEditorBox.Visible = _lights.UseCustomLights;

        int presetIdx = Array.IndexOf(StudioLightingPresets.PresetIds, _lights.PresetId);
        if (presetIdx < 0) presetIdx = _lights.UseCustomLights ? 1 : 0;
        _lightsPresetOption.Select(presetIdx);

        _ambientSlider.Value = _lights.AmbientMultiplier * 100f;
        _ambientValLbl.Text = $"{_lights.AmbientMultiplier * 100f:F0}%";
        _lightMarkersCheck.ButtonPressed = _lights.ShowLightMarkers;

        SyncSelectedLightSlotWidgetsNoSignal();
    }

    private void SyncSelectedLightSlotWidgetsNoSignal()
    {
        _lights.EnsureValid();
        _selectedLightIndex = Math.Clamp(_selectedLightIndex, 0, 2);

        for (int i = 0; i < 3; i++)
        {
            var slot = _lights.Lights[i];
            string dot = slot.Enabled ? "● " : "○ ";
            _lightSlotBtns[i].Text = dot + L.F("studio.lights.slot", i + 1);
            XivTheme.StylePillActionButton(_lightSlotBtns[i], highlighted: i == _selectedLightIndex);
        }

        var active = _lights.Lights[_selectedLightIndex];
        _slotEnableCheck.Text = L.F("studio.lights.slot_enable", _selectedLightIndex + 1);
        _slotEnableCheck.ButtonPressed = active.Enabled;
        _slotShadowsCheck.ButtonPressed = active.CastShadows;
        _slotTypeOption.Select((int)active.Type);

        var (r, g, b) = StudioLightMath.ParseHexRgb(active.ColorHex);
        _slotColorBtn.Color = new Color(r, g, b, 1f);

        _slotIntensitySlider.Value = active.Intensity;
        _slotIntensityValLbl.Text = $"{active.Intensity:F2}";
        _slotRangeRow.Visible = active.Type == StudioLightType.Omni;
        _slotRangeSlider.Value = active.Range;
        _slotRangeValLbl.Text = $"{active.Range:F1}m";
        _slotAzimuthSlider.Value = active.AzimuthDegrees;
        _slotAzimuthValLbl.Text = $"{active.AzimuthDegrees:F0}°";
        _slotHeightSlider.Value = active.Height;
        _slotHeightValLbl.Text = $"{active.Height:F2}m";
        _slotDistanceSlider.Value = active.Distance;
        _slotDistanceValLbl.Text = $"{active.Distance:F2}m";
    }

    private void SyncPostProcessWidgetsNoSignal()
    {
        int filterIdx = Array.IndexOf(StudioPostPresets.PresetIds, _post.FilterPreset);
        if (filterIdx < 0) filterIdx = 0;
        _filterPresetOption.Select(filterIdx);

        _exposureSlider.Value = _post.Exposure;
        _exposureValLbl.Text = $"{_post.Exposure:F2}";
        _brightnessSlider.Value = _post.Brightness;
        _brightnessValLbl.Text = $"{_post.Brightness * 100f:F0}%";
        _contrastSlider.Value = _post.Contrast;
        _contrastValLbl.Text = $"{_post.Contrast * 100f:F0}%";
        _saturationSlider.Value = _post.Saturation;
        _saturationValLbl.Text = $"{_post.Saturation * 100f:F0}%";
        _vignetteSlider.Value = _post.Vignette * 100f;
        _vignetteValLbl.Text = $"{_post.Vignette * 100f:F0}%";

        _bloomEnableCheck.ButtonPressed = _post.BloomEnabled;
        _bloomBox.Visible = _post.BloomEnabled;
        _bloomIntensitySlider.Value = _post.BloomIntensity;
        _bloomIntensityValLbl.Text = $"{_post.BloomIntensity * 100f:F0}%";
        _bloomThresholdSlider.Value = _post.BloomThreshold;
        _bloomThresholdValLbl.Text = $"{_post.BloomThreshold:F2}";
    }

    private void BuildUI()
    {
        // === CARD 0: STUDIO PRESETS (.json) ===
        var presetBody = CreateCollapsibleCard(L.T("studio.sec.presets"), initiallyOpen: true);

        _presetOption = new OptionButton
        {
            ClipText = true,
            FitToLongestItem = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _presetOption.AddThemeFontSizeOverride("font_size", 11);
        presetBody.AddChild(_presetOption);

        var presetActionRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        presetActionRow.AddThemeConstantOverride("separation", 5);

        _presetLoadBtn = new Button
        {
            Text = L.T("studio.preset.load"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 26)
        };
        _presetLoadBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_presetLoadBtn, highlighted: true);
        _presetLoadBtn.Pressed += () =>
        {
            int idx = _presetOption.Selected;
            if (idx >= 0 && idx < _presetFiles.Count)
                LoadPresetRequested?.Invoke(_presetFiles[idx].FilePath);
        };

        _presetDeleteBtn = new Button
        {
            Text = L.T("studio.preset.delete"),
            CustomMinimumSize = new Vector2(64, 26)
        };
        _presetDeleteBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_presetDeleteBtn);
        _presetDeleteBtn.Pressed += () =>
        {
            int idx = _presetOption.Selected;
            if (idx >= 0 && idx < _presetFiles.Count)
                DeletePresetRequested?.Invoke(_presetFiles[idx].FilePath);
        };

        var openPresetDirBtn = new Button
        {
            Text = L.T("studio.preset.folder"),
            CustomMinimumSize = new Vector2(60, 26)
        };
        openPresetDirBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(openPresetDirBtn);
        openPresetDirBtn.Pressed += () =>
        {
            string dir = StudioPresetService.GetDefaultPresetsDirectory();
            Directory.CreateDirectory(dir);
            OS.ShellOpen(dir);
        };

        presetActionRow.AddChild(_presetLoadBtn);
        presetActionRow.AddChild(_presetDeleteBtn);
        presetActionRow.AddChild(openPresetDirBtn);
        presetBody.AddChild(presetActionRow);

        var saveRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        saveRow.AddThemeConstantOverride("separation", 5);
        _presetNameEdit = new LineEdit
        {
            PlaceholderText = L.T("studio.preset.name_ph"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _presetNameEdit.AddThemeFontSizeOverride("font_size", 11);
        var savePresetBtn = new Button
        {
            Text = L.T("studio.preset.save"),
            CustomMinimumSize = new Vector2(72, 26)
        };
        savePresetBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(savePresetBtn);
        savePresetBtn.Pressed += TriggerSavePreset;
        _presetNameEdit.TextSubmitted += _ => TriggerSavePreset();
        saveRow.AddChild(_presetNameEdit);
        saveRow.AddChild(savePresetBtn);
        presetBody.AddChild(saveRow);

        // === CARD 1: CAMERA LOOK-AT (GPOSE) ===
        var lookBody = CreateCollapsibleCard(L.T("studio.sec.lookat"), initiallyOpen: true);

        var modeRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        modeRow.AddThemeConstantOverride("separation", 6);
        var modeLbl = new Label { Text = L.T("studio.lookat.mode"), Modulate = XivTheme.TextGold };
        modeLbl.AddThemeFontSizeOverride("font_size", 11);
        _lookAtModeOption = new OptionButton
        {
            ClipText = true,
            FitToLongestItem = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _lookAtModeOption.AddThemeFontSizeOverride("font_size", 11);
        _lookAtModeOption.AddItem(L.T("studio.lookat.off"), (int)LookAtMode.Off);
        _lookAtModeOption.AddItem(L.T("studio.lookat.eyes"), (int)LookAtMode.EyesOnly);
        _lookAtModeOption.AddItem(L.T("studio.lookat.head"), (int)LookAtMode.EyesAndHead);
        _lookAtModeOption.Select(0);
        _lookAtModeOption.ItemSelected += idx =>
        {
            if (_suppressEvents) return;
            var mode = (LookAtMode)(int)idx;
            _lookAtTargetOption.Disabled = mode == LookAtMode.Off;
            _lookAtFreezeCheck.Disabled = mode == LookAtMode.Off;
            if (mode == LookAtMode.Off)
                _lookAtFreezeCheck.ButtonPressed = false;
            LookAtModeChanged?.Invoke(mode);
        };
        modeRow.AddChild(modeLbl);
        modeRow.AddChild(_lookAtModeOption);
        lookBody.AddChild(modeRow);

        var targetRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        targetRow.AddThemeConstantOverride("separation", 6);
        var targetLbl = new Label { Text = L.T("studio.lookat.target"), Modulate = XivTheme.TextGold };
        targetLbl.AddThemeFontSizeOverride("font_size", 11);
        _lookAtTargetOption = new OptionButton
        {
            ClipText = true,
            FitToLongestItem = false,
            Disabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _lookAtTargetOption.AddThemeFontSizeOverride("font_size", 11);
        _lookAtTargetOption.AddItem(L.T("studio.lookat.target_cam"), (int)LookAtTarget.Camera);
        _lookAtTargetOption.AddItem(L.T("studio.lookat.target_mouse"), (int)LookAtTarget.MouseCursor);
        _lookAtTargetOption.Select(0);
        _lookAtTargetOption.ItemSelected += idx =>
        {
            if (_suppressEvents) return;
            LookAtTargetChanged?.Invoke((LookAtTarget)(int)idx);
        };
        targetRow.AddChild(targetLbl);
        targetRow.AddChild(_lookAtTargetOption);
        lookBody.AddChild(targetRow);

        _lookAtFreezeCheck = new CheckBox
        {
            Text = L.T("studio.lookat.freeze"),
            TooltipText = L.T("studio.lookat.freeze.tip"),
            Disabled = true,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _lookAtFreezeCheck.AddThemeFontSizeOverride("font_size", 11);
        _lookAtFreezeCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            LookAtFrozenChanged?.Invoke(on);
        };
        lookBody.AddChild(_lookAtFreezeCheck);

        var lookHint = new Label
        {
            Text = L.T("studio.lookat.hint"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        lookHint.AddThemeFontSizeOverride("font_size", 10);
        lookBody.AddChild(lookHint);

        // === CARD 2: GPOSE LIGHTING (3 POSITIONABLE LIGHTS) ===
        var lightBody = CreateCollapsibleCard(L.T("studio.sec.lights"), initiallyOpen: true);

        var lightPresetRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        lightPresetRow.AddThemeConstantOverride("separation", 6);
        var lpLbl = new Label { Text = L.T("studio.lights.preset"), Modulate = XivTheme.TextGold };
        lpLbl.AddThemeFontSizeOverride("font_size", 11);
        _lightsPresetOption = new OptionButton
        {
            ClipText = true,
            FitToLongestItem = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _lightsPresetOption.AddThemeFontSizeOverride("font_size", 11);
        for (int i = 0; i < StudioLightingPresets.PresetIds.Length; i++)
            _lightsPresetOption.AddItem(L.T($"studio.lights.preset.{StudioLightingPresets.PresetIds[i]}"), i);
        _lightsPresetOption.Select(0);
        _lightsPresetOption.ItemSelected += idx =>
        {
            if (_suppressEvents) return;
            int i = (int)idx;
            if (i >= 0 && i < StudioLightingPresets.PresetIds.Length)
            {
                StudioLightingPresets.ApplyPreset(_lights, StudioLightingPresets.PresetIds[i]);
                _suppressEvents = true;
                SyncLightingWidgetsNoSignal();
                _suppressEvents = false;
                LightingSettingsChanged?.Invoke(_lights);
            }
        };
        lightPresetRow.AddChild(lpLbl);
        lightPresetRow.AddChild(_lightsPresetOption);
        lightBody.AddChild(lightPresetRow);

        _lightsCustomCheck = new CheckBox
        {
            Text = L.T("studio.lights.enable"),
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _lightsCustomCheck.AddThemeFontSizeOverride("font_size", 11);
        _lightsCustomCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            _lights.UseCustomLights = on;
            if (!on) _lights.PresetId = "auto";
            else if (_lights.PresetId == "auto") _lights.PresetId = "soft_portrait";
            _suppressEvents = true;
            SyncLightingWidgetsNoSignal();
            _suppressEvents = false;
            LightingSettingsChanged?.Invoke(_lights);
        };
        lightBody.AddChild(_lightsCustomCheck);

        _lightsAutoHintLbl = new Label
        {
            Text = L.T("studio.lights.auto_hint"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        _lightsAutoHintLbl.AddThemeFontSizeOverride("font_size", 10);
        lightBody.AddChild(_lightsAutoHintLbl);

        _lightsEditorBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _lightsEditorBox.AddThemeConstantOverride("separation", 6);
        lightBody.AddChild(_lightsEditorBox);

        (_ambientSlider, _ambientValLbl) = AddSliderRow(_lightsEditorBox, L.T("studio.lights.ambient"), 0, 200, 5, 85, "85%", v =>
        {
            _lights.AmbientMultiplier = (float)(v / 100.0);
            _ambientValLbl.Text = $"{v:F0}%";
            LightingSettingsChanged?.Invoke(_lights);
        });

        _lightMarkersCheck = new CheckBox
        {
            Text = L.T("studio.lights.markers"),
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _lightMarkersCheck.AddThemeFontSizeOverride("font_size", 11);
        _lightMarkersCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            _lights.ShowLightMarkers = on;
            LightingSettingsChanged?.Invoke(_lights);
        };
        _lightsEditorBox.AddChild(_lightMarkersCheck);

        _lightsEditorBox.AddChild(new HSeparator());

        // 3 Light Slot selector pills
        var slotRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        slotRow.AddThemeConstantOverride("separation", 5);
        for (int i = 0; i < 3; i++)
        {
            int slotIdx = i;
            var btn = new Button
            {
                Text = "● " + L.F("studio.lights.slot", i + 1),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 26)
            };
            btn.AddThemeFontSizeOverride("font_size", 11);
            XivTheme.StylePillActionButton(btn, highlighted: i == 0);
            btn.Pressed += () =>
            {
                _selectedLightIndex = slotIdx;
                _suppressEvents = true;
                SyncSelectedLightSlotWidgetsNoSignal();
                _suppressEvents = false;
            };
            _lightSlotBtns[i] = btn;
            slotRow.AddChild(btn);
        }
        _lightsEditorBox.AddChild(slotRow);

        var slotToggleRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        slotToggleRow.AddThemeConstantOverride("separation", 6);
        _slotEnableCheck = new CheckBox
        {
            Text = L.F("studio.lights.slot_enable", 1),
            ButtonPressed = true,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _slotEnableCheck.AddThemeFontSizeOverride("font_size", 11);
        _slotEnableCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            ActiveLight().Enabled = on;
            _suppressEvents = true;
            SyncSelectedLightSlotWidgetsNoSignal();
            _suppressEvents = false;
            LightingSettingsChanged?.Invoke(_lights);
        };

        _slotShadowsCheck = new CheckBox
        {
            Text = L.T("studio.lights.shadows"),
            ButtonPressed = true,
            ClipText = true
        };
        _slotShadowsCheck.AddThemeFontSizeOverride("font_size", 11);
        _slotShadowsCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            ActiveLight().CastShadows = on;
            LightingSettingsChanged?.Invoke(_lights);
        };
        slotToggleRow.AddChild(_slotEnableCheck);
        slotToggleRow.AddChild(_slotShadowsCheck);
        _lightsEditorBox.AddChild(slotToggleRow);

        var typeRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        typeRow.AddThemeConstantOverride("separation", 6);
        var typeLbl = new Label { Text = L.T("studio.lights.type"), Modulate = XivTheme.TextMuted, CustomMinimumSize = new Vector2(54, 0) };
        typeLbl.AddThemeFontSizeOverride("font_size", 11);
        _slotTypeOption = new OptionButton
        {
            ClipText = true,
            FitToLongestItem = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _slotTypeOption.AddThemeFontSizeOverride("font_size", 11);
        _slotTypeOption.AddItem(L.T("studio.lights.type_omni"), (int)StudioLightType.Omni);
        _slotTypeOption.AddItem(L.T("studio.lights.type_dir"), (int)StudioLightType.Directional);
        _slotTypeOption.ItemSelected += idx =>
        {
            if (_suppressEvents) return;
            ActiveLight().Type = (StudioLightType)(int)idx;
            _slotRangeRow.Visible = ActiveLight().Type == StudioLightType.Omni;
            LightingSettingsChanged?.Invoke(_lights);
        };
        typeRow.AddChild(typeLbl);
        typeRow.AddChild(_slotTypeOption);
        _lightsEditorBox.AddChild(typeRow);

        // Color picker + temperature quick swatches
        var colorRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        colorRow.AddThemeConstantOverride("separation", 5);
        var colorLbl = new Label { Text = L.T("studio.lights.color"), Modulate = XivTheme.TextMuted, CustomMinimumSize = new Vector2(40, 0) };
        colorLbl.AddThemeFontSizeOverride("font_size", 11);
        _slotColorBtn = new ColorPickerButton
        {
            EditAlpha = false,
            Color = Colors.White,
            CustomMinimumSize = new Vector2(46, 24)
        };
        _slotColorBtn.ColorChanged += col =>
        {
            if (_suppressEvents) return;
            ActiveLight().ColorHex = StudioLightMath.ToHexRgb(col.R, col.G, col.B);
            LightingSettingsChanged?.Invoke(_lights);
        };
        colorRow.AddChild(colorLbl);
        colorRow.AddChild(_slotColorBtn);
        colorRow.AddChild(MakeColorSwatchBtn(L.T("studio.lights.temp.neutral"), "#FFFFFF"));
        colorRow.AddChild(MakeColorSwatchBtn(L.T("studio.lights.temp.warm"), "#FFBF80"));
        colorRow.AddChild(MakeColorSwatchBtn(L.T("studio.lights.temp.cool"), "#A8CCFF"));
        colorRow.AddChild(MakeColorSwatchBtn(L.T("studio.lights.temp.pink"), "#FF48B4"));
        colorRow.AddChild(MakeColorSwatchBtn(L.T("studio.lights.temp.cyan"), "#2EE8FF"));
        _lightsEditorBox.AddChild(colorRow);

        var placeCamBtn = new Button
        {
            Text = L.T("studio.lights.place_cam"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 27)
        };
        placeCamBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(placeCamBtn, highlighted: true);
        placeCamBtn.Pressed += () => PlaceLightAtCameraRequested?.Invoke(_selectedLightIndex);
        _lightsEditorBox.AddChild(placeCamBtn);

        (_slotIntensitySlider, _slotIntensityValLbl) = AddSliderRow(_lightsEditorBox, L.T("studio.lights.intensity"), 0, 4.0, 0.05, 1.3, "1.30", v =>
        {
            ActiveLight().Intensity = (float)v;
            _slotIntensityValLbl.Text = $"{v:F2}";
            LightingSettingsChanged?.Invoke(_lights);
        });

        (_slotRangeRow, _slotRangeSlider, _slotRangeValLbl) = AddSliderRowWithContainer(_lightsEditorBox, L.T("studio.lights.range"), 1.0, 10.0, 0.2, 6.0, "6.0m", v =>
        {
            ActiveLight().Range = (float)v;
            _slotRangeValLbl.Text = $"{v:F1}m";
            LightingSettingsChanged?.Invoke(_lights);
        });

        (_slotAzimuthSlider, _slotAzimuthValLbl) = AddSliderRow(_lightsEditorBox, L.T("studio.lights.azimuth"), -180, 180, 1, 32, "32°", v =>
        {
            ActiveLight().AzimuthDegrees = (float)v;
            _slotAzimuthValLbl.Text = $"{v:F0}°";
            LightingSettingsChanged?.Invoke(_lights);
        });

        (_slotHeightSlider, _slotHeightValLbl) = AddSliderRow(_lightsEditorBox, L.T("studio.lights.height"), 0.1, 2.8, 0.05, 1.9, "1.90m", v =>
        {
            ActiveLight().Height = (float)v;
            _slotHeightValLbl.Text = $"{v:F2}m";
            LightingSettingsChanged?.Invoke(_lights);
        });

        (_slotDistanceSlider, _slotDistanceValLbl) = AddSliderRow(_lightsEditorBox, L.T("studio.lights.distance"), 0.5, 4.5, 0.05, 2.0, "2.00m", v =>
        {
            ActiveLight().Distance = (float)v;
            _slotDistanceValLbl.Text = $"{v:F2}m";
            LightingSettingsChanged?.Invoke(_lights);
        });

        // === CARD 3: COLOR FILTERS, BLOOM & VIGNETTE ===
        var postBody = CreateCollapsibleCard(L.T("studio.sec.post"), initiallyOpen: true);

        var filterRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        filterRow.AddThemeConstantOverride("separation", 6);
        var filterLbl = new Label { Text = L.T("studio.post.filter"), Modulate = XivTheme.TextGold };
        filterLbl.AddThemeFontSizeOverride("font_size", 11);
        _filterPresetOption = new OptionButton
        {
            ClipText = true,
            FitToLongestItem = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _filterPresetOption.AddThemeFontSizeOverride("font_size", 11);
        for (int i = 0; i < StudioPostPresets.PresetIds.Length; i++)
            _filterPresetOption.AddItem(L.T($"studio.post.preset.{StudioPostPresets.PresetIds[i]}"), i);
        _filterPresetOption.Select(0);
        _filterPresetOption.ItemSelected += idx =>
        {
            if (_suppressEvents) return;
            int i = (int)idx;
            if (i >= 0 && i < StudioPostPresets.PresetIds.Length)
            {
                StudioPostPresets.ApplyPreset(_post, StudioPostPresets.PresetIds[i]);
                _suppressEvents = true;
                SyncPostProcessWidgetsNoSignal();
                _suppressEvents = false;
                PostProcessSettingsChanged?.Invoke(_post);
            }
        };

        var resetPostBtn = new Button
        {
            Text = L.T("studio.post.reset"),
            CustomMinimumSize = new Vector2(64, 24)
        };
        resetPostBtn.AddThemeFontSizeOverride("font_size", 10);
        XivTheme.StylePillActionButton(resetPostBtn);
        resetPostBtn.Pressed += () =>
        {
            StudioPostPresets.ApplyPreset(_post, "natural");
            _suppressEvents = true;
            SyncPostProcessWidgetsNoSignal();
            _suppressEvents = false;
            PostProcessSettingsChanged?.Invoke(_post);
        };

        filterRow.AddChild(filterLbl);
        filterRow.AddChild(_filterPresetOption);
        filterRow.AddChild(resetPostBtn);
        postBody.AddChild(filterRow);

        (_exposureSlider, _exposureValLbl) = AddSliderRow(postBody, L.T("studio.post.exposure"), 0.45, 1.65, 0.02, 0.96, "0.96", v =>
        {
            _post.Exposure = (float)v;
            _exposureValLbl.Text = $"{v:F2}";
            PostProcessSettingsChanged?.Invoke(_post);
        });

        (_brightnessSlider, _brightnessValLbl) = AddSliderRow(postBody, L.T("studio.post.brightness"), 0.60, 1.50, 0.02, 1.00, "100%", v =>
        {
            _post.Brightness = (float)v;
            _brightnessValLbl.Text = $"{v * 100.0:F0}%";
            PostProcessSettingsChanged?.Invoke(_post);
        });

        (_contrastSlider, _contrastValLbl) = AddSliderRow(postBody, L.T("studio.post.contrast"), 0.60, 1.60, 0.02, 1.00, "100%", v =>
        {
            _post.Contrast = (float)v;
            _contrastValLbl.Text = $"{v * 100.0:F0}%";
            PostProcessSettingsChanged?.Invoke(_post);
        });

        (_saturationSlider, _saturationValLbl) = AddSliderRow(postBody, L.T("studio.post.saturation"), 0.00, 1.80, 0.02, 1.00, "100%", v =>
        {
            _post.Saturation = (float)v;
            _saturationValLbl.Text = $"{v * 100.0:F0}%";
            PostProcessSettingsChanged?.Invoke(_post);
        });

        (_vignetteSlider, _vignetteValLbl) = AddSliderRow(postBody, L.T("studio.post.vignette"), 0, 100, 1, 0, "0%", v =>
        {
            _post.Vignette = (float)(v / 100.0);
            _vignetteValLbl.Text = $"{v:F0}%";
            PostProcessSettingsChanged?.Invoke(_post);
        });

        postBody.AddChild(new HSeparator());

        _bloomEnableCheck = new CheckBox
        {
            Text = L.T("studio.post.bloom_enable"),
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _bloomEnableCheck.AddThemeFontSizeOverride("font_size", 11);
        _bloomEnableCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            _post.BloomEnabled = on;
            _bloomBox.Visible = on;
            PostProcessSettingsChanged?.Invoke(_post);
        };
        postBody.AddChild(_bloomEnableCheck);

        _bloomBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _bloomBox.AddThemeConstantOverride("separation", 6);
        postBody.AddChild(_bloomBox);

        (_bloomIntensitySlider, _bloomIntensityValLbl) = AddSliderRow(_bloomBox, L.T("studio.post.bloom_intensity"), 0.0, 2.0, 0.05, 0.55, "55%", v =>
        {
            _post.BloomIntensity = (float)v;
            _bloomIntensityValLbl.Text = $"{v * 100.0:F0}%";
            PostProcessSettingsChanged?.Invoke(_post);
        });

        (_bloomThresholdSlider, _bloomThresholdValLbl) = AddSliderRow(_bloomBox, L.T("studio.post.bloom_threshold"), 0.50, 1.80, 0.02, 0.95, "0.95", v =>
        {
            _post.BloomThreshold = (float)v;
            _bloomThresholdValLbl.Text = $"{v:F2}";
            PostProcessSettingsChanged?.Invoke(_post);
        });

        // === CARD 4: CINEMATIC CAMERA & DEPTH OF FIELD (DoF) ===
        var camBody = CreateCollapsibleCard(L.T("studio.sec.camera"), initiallyOpen: true);

        (_fovSlider, _fovValLbl) = AddSliderRow(camBody, L.T("studio.cam.fov"), 15, 70, 1, 36, "36°", v =>
        {
            _cam.Fov = (float)v;
            _fovValLbl.Text = $"{v:F0}°";
            CameraSettingsChanged?.Invoke(_cam);
        });

        var presetRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        presetRow.AddThemeConstantOverride("separation", 5);
        presetRow.AddChild(MakeLensPresetBtn(L.T("studio.cam.preset_portrait"), 24f));
        presetRow.AddChild(MakeLensPresetBtn(L.T("studio.cam.preset_std"), 36f));
        presetRow.AddChild(MakeLensPresetBtn(L.T("studio.cam.preset_wide"), 55f));
        camBody.AddChild(presetRow);

        (_rollSlider, _rollValLbl) = AddSliderRow(camBody, L.T("studio.cam.roll"), -45, 45, 1, 0, "0°", v =>
        {
            _cam.RollDegrees = (float)v;
            _rollValLbl.Text = $"{v:F0}°";
            CameraSettingsChanged?.Invoke(_cam);
        });

        var resetCamBtn = new Button
        {
            Text = L.T("studio.cam.reset_btn"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 26)
        };
        resetCamBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(resetCamBtn);
        resetCamBtn.Pressed += () =>
        {
            _cam.Fov = 36f;
            _cam.RollDegrees = 0f;
            _cam.DofEnabled = false;
            _cam.DofAutoFocus = true;
            _cam.DofTransition = 1.6f;
            _cam.DofBlurAmount = 0.12f;
            ResetCameraOpticsRequested?.Invoke();
        };
        camBody.AddChild(resetCamBtn);

        camBody.AddChild(new HSeparator());

        _dofEnableCheck = new CheckBox
        {
            Text = L.T("studio.dof.enable"),
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _dofEnableCheck.AddThemeFontSizeOverride("font_size", 11);
        _dofEnableCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            _cam.DofEnabled = on;
            _dofBox.Visible = on;
            CameraSettingsChanged?.Invoke(_cam);
        };
        camBody.AddChild(_dofEnableCheck);

        _dofBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _dofBox.AddThemeConstantOverride("separation", 6);
        camBody.AddChild(_dofBox);

        _dofAutoFocusCheck = new CheckBox
        {
            Text = L.T("studio.dof.autofocus"),
            ButtonPressed = true,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _dofAutoFocusCheck.AddThemeFontSizeOverride("font_size", 11);
        _dofAutoFocusCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            _cam.DofAutoFocus = on;
            _dofDistSlider.Editable = !on;
            CameraSettingsChanged?.Invoke(_cam);
        };
        _dofBox.AddChild(_dofAutoFocusCheck);

        (_dofDistSlider, _dofDistValLbl) = AddSliderRow(_dofBox, L.T("studio.dof.dist"), 0.4, 8.0, 0.05, 2.6, "2.60m", v =>
        {
            _cam.DofFocusDistance = (float)v;
            _dofDistValLbl.Text = $"{v:F2}m";
            CameraSettingsChanged?.Invoke(_cam);
        });
        _dofDistSlider.Editable = false;

        (_dofTransSlider, _dofTransValLbl) = AddSliderRow(_dofBox, L.T("studio.dof.trans"), 0.3, 5.0, 0.1, 1.6, "1.6m", v =>
        {
            _cam.DofTransition = (float)v;
            _dofTransValLbl.Text = $"{v:F1}m";
            CameraSettingsChanged?.Invoke(_cam);
        });

        (_dofAmountSlider, _dofAmountValLbl) = AddSliderRow(_dofBox, L.T("studio.dof.amount"), 0.02, 0.35, 0.01, 0.12, "34%", v =>
        {
            _cam.DofBlurAmount = (float)v;
            _dofAmountValLbl.Text = $"{v * 100.0 / 0.35:F0}%";
            CameraSettingsChanged?.Invoke(_cam);
        });

        // === CARD 5: CUSTOM BACKDROP IMAGE ===
        var bgBody = CreateCollapsibleCard(L.T("studio.sec.backdrop"), initiallyOpen: true);

        var bgBtnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bgBtnRow.AddThemeConstantOverride("separation", 6);
        var chooseBgBtn = new Button
        {
            Text = L.T("studio.bg.choose"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 28)
        };
        chooseBgBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(chooseBgBtn, highlighted: true);
        chooseBgBtn.Pressed += () => _bgFileDialog.PopupCentered(new Vector2I(740, 480));

        _bgClearBtn = new Button
        {
            Text = L.T("studio.bg.clear"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Disabled = true,
            CustomMinimumSize = new Vector2(0, 28)
        };
        _bgClearBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_bgClearBtn);
        _bgClearBtn.Pressed += () =>
        {
            _bg.ImagePath = null;
            SetBackdropStatus(null, hasImage: false);
            BackdropImageCleared?.Invoke();
        };

        bgBtnRow.AddChild(chooseBgBtn);
        bgBtnRow.AddChild(_bgClearBtn);
        bgBody.AddChild(bgBtnRow);

        _bgStatusLbl = new Label
        {
            Text = L.T("studio.bg.none"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        _bgStatusLbl.AddThemeFontSizeOverride("font_size", 10);
        bgBody.AddChild(_bgStatusLbl);

        _bgControlsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _bgControlsBox.AddThemeConstantOverride("separation", 6);
        bgBody.AddChild(_bgControlsBox);

        var fitRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        fitRow.AddThemeConstantOverride("separation", 6);
        var fitLbl = new Label { Text = L.T("studio.bg.fit"), Modulate = XivTheme.TextGold };
        fitLbl.AddThemeFontSizeOverride("font_size", 11);
        _bgFitOption = new OptionButton
        {
            ClipText = true,
            FitToLongestItem = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _bgFitOption.AddThemeFontSizeOverride("font_size", 11);
        _bgFitOption.AddItem(L.T("studio.bg.fit_cover"), (int)BackdropFitMode.Cover);
        _bgFitOption.AddItem(L.T("studio.bg.fit_contain"), (int)BackdropFitMode.Contain);
        _bgFitOption.Select(0);
        _bgFitOption.ItemSelected += idx =>
        {
            if (_suppressEvents) return;
            _bg.FitMode = (BackdropFitMode)(int)idx;
            BackdropSettingsChanged?.Invoke(_bg);
        };
        fitRow.AddChild(fitLbl);
        fitRow.AddChild(_bgFitOption);
        _bgControlsBox.AddChild(fitRow);

        (_bgBlurSlider, _bgBlurValLbl) = AddSliderRow(_bgControlsBox, L.T("studio.bg.blur"), 0, 100, 1, 0, "0%", v =>
        {
            _bg.BlurAmount = (float)(v / 100.0);
            _bgBlurValLbl.Text = $"{v:F0}%";
            BackdropSettingsChanged?.Invoke(_bg);
        });

        (_bgBrightSlider, _bgBrightValLbl) = AddSliderRow(_bgControlsBox, L.T("studio.bg.bright"), 20, 150, 2, 100, "100%", v =>
        {
            _bg.Brightness = (float)(v / 100.0);
            _bgBrightValLbl.Text = $"{v:F0}%";
            BackdropSettingsChanged?.Invoke(_bg);
        });

        _bgShowFloorCheck = new CheckBox
        {
            Text = L.T("studio.bg.show_floor"),
            ButtonPressed = false,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _bgShowFloorCheck.AddThemeFontSizeOverride("font_size", 11);
        _bgShowFloorCheck.Toggled += on =>
        {
            if (_suppressEvents) return;
            _bg.ShowFloorWithImage = on;
            BackdropSettingsChanged?.Invoke(_bg);
        };
        _bgControlsBox.AddChild(_bgShowFloorCheck);

        _bgFileDialog = new FileDialog
        {
            Title = L.T("studio.bg.dialog_title"),
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Filters = ["*.png, *.jpg, *.jpeg, *.webp ; Images (*.png, *.jpg, *.webp)"],
            UseNativeDialog = true
        };
        _bgFileDialog.FileSelected += path => BackdropImageSelected?.Invoke(path);
        AddChild(_bgFileDialog);
    }

    private StudioLightSlot ActiveLight()
    {
        _lights.EnsureValid();
        return _lights.Lights[Math.Clamp(_selectedLightIndex, 0, 2)];
    }

    private void TriggerSavePreset()
    {
        string name = _presetNameEdit.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            name = $"GPose_{DateTime.Now:yyyyMMdd_HHmm}";
        SavePresetRequested?.Invoke(name);
        _presetNameEdit.Text = string.Empty;
    }

    private Button MakeColorSwatchBtn(string tooltip, string hex)
    {
        var (r, g, b) = StudioLightMath.ParseHexRgb(hex);
        var btn = new Button
        {
            TooltipText = tooltip,
            CustomMinimumSize = new Vector2(22, 22),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(r, g, b, 1f),
            BorderColor = XivTheme.GoldBorderSoft,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        };
        var hover = (StyleBoxFlat)style.Duplicate();
        hover.BorderColor = XivTheme.AccentGold;
        hover.BorderWidthLeft = 2;
        hover.BorderWidthRight = 2;
        hover.BorderWidthTop = 2;
        hover.BorderWidthBottom = 2;
        btn.AddThemeStyleboxOverride("normal", style);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", hover);
        btn.Pressed += () =>
        {
            ActiveLight().ColorHex = hex;
            _suppressEvents = true;
            _slotColorBtn.Color = new Color(r, g, b, 1f);
            _suppressEvents = false;
            LightingSettingsChanged?.Invoke(_lights);
        };
        return btn;
    }

    private Button MakeLensPresetBtn(string label, float fov)
    {
        var btn = new Button
        {
            Text = label,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            CustomMinimumSize = new Vector2(0, 24)
        };
        btn.AddThemeFontSizeOverride("font_size", 10);
        XivTheme.StylePillActionButton(btn);
        btn.Pressed += () =>
        {
            _fovSlider.Value = fov;
        };
        return btn;
    }

    private (HSlider Slider, Label ValueLabel) AddSliderRow(
        VBoxContainer parent,
        string label,
        double min,
        double max,
        double step,
        double initial,
        string initialText,
        Action<double> onChanged)
    {
        var (_, slider, valLbl) = AddSliderRowWithContainer(parent, label, min, max, step, initial, initialText, onChanged);
        return (slider, valLbl);
    }

    private (Control Row, HSlider Slider, Label ValueLabel) AddSliderRowWithContainer(
        VBoxContainer parent,
        string label,
        double min,
        double max,
        double step,
        double initial,
        string initialText,
        Action<double> onChanged)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        var lbl = new Label
        {
            Text = label,
            CustomMinimumSize = new Vector2(106, 0),
            ClipText = true,
            Modulate = XivTheme.TextMuted
        };
        lbl.AddThemeFontSizeOverride("font_size", 11);

        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = initial,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        var valLbl = new Label
        {
            Text = initialText,
            CustomMinimumSize = new Vector2(44, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = XivTheme.TextPrimary
        };
        valLbl.AddThemeFontSizeOverride("font_size", 11);

        slider.ValueChanged += v =>
        {
            if (_suppressEvents) return;
            onChanged(v);
        };

        row.AddChild(lbl);
        row.AddChild(slider);
        row.AddChild(valLbl);
        parent.AddChild(row);
        return (row, slider, valLbl);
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
