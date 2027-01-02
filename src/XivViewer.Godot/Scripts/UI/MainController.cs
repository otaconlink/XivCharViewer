using Godot;
using XivViewer.Core.Decoders;
using XivViewer.Core.Models;
using XivViewer.Core.Services;
using XivViewer.Godot.Rendering;

namespace XivViewer.Godot.UI;

public partial class MainController : Control
{
	private GameDataService? _gameData;
	private TextureDecoder? _texDecoder;
	private CharacterCatalog? _catalog;
	private CharacterPaletteService? _palettes;
	private EquipmentCatalog? _equipment;
	private GmpService? _gmp;
	private SkeletonDecoder? _skeletonDecoder;
	private EmoteCatalog? _emotes;
	private HavokSplineDecoder? _splineDecoder;
	private ModelDecoder? _modelDecoder;
	private CharacterAssembler? _assembler;
	private AppSettings _appSettings = new();

	private readonly CharacterState _state = new();
	private List<CustomizeOption> _allHairOptions = [];
	private bool _includeUnlockableHairs = true;
	private bool _suppressEvents;

	// Layout / HUD state
	private int _activeTabIndex; // 0 = Personagem, 1 = Roupas, 2 = Animações, 3 = Plugins
	private bool _inspectorVisible = true;
	private int _skyMode; // 0..9
	private bool _showStudioGrid = true;
	private bool _isBorderlessFullscreen;
	private float _studioExposure = 0.92f;
	private string? _loadedGameDir;
	private XivSkeleton? _lastSkeleton;
	private Skeleton3D? _lastSkeleton3D;
	private int _lastRaceCode;

	// UI Controls
	private Control _hudRoot = null!;
	private Label _controlsHintLabel = null!;
	private HBoxContainer _xboxHintBar = null!;
	private HBoxContainer _inspectorXboxBar = null!;
	private OptionButton _languageOption = null!;
	private Label _breadcrumbLabel = null!;

	// D-Pad hold auto-repeat state
	private JoyButton? _heldDpadButton;
	private double _dpadRepeatTimer;
	private Label _drawerTitleLabel = null!;
	private Label _pathLabel = null!;
	private Label _statusLabel = null!;
	private PanelContainer _inspectorDrawer = null!;
	private Button _railCharBtn = null!;
	private Button _railGearBtn = null!;
	private Button _railAnimBtn = null!;
	private Button _railPluginsBtn = null!;
	private Button _railStudioBtn = null!;
	private Button _railExportBtn = null!;
	private Button _railToggleBtn = null!;
	private Button _lookAtQuickBtn = null!;
	private HSlider? _topLightSlider;
	private Button _fullscreenBtn = null!;
	private OptionButton _skyboxOption = null!;
	private Button _gridToggleBtn = null!;
	private Button _captureBtn = null!;
	private PanelContainer _capturePopover = null!;
	private CheckBox _captureTransparentCheck = null!;
	private CheckBox _captureHiResCheck = null!;
	private Label _captureResLabel = null!;
	private Button _capturePrimaryBtn = null!;
	private Button _captureQuickBtn = null!;
	private PhotoCropDialog _photoCropDialog = null!;
	private CommunityPreviewDialog _communityPreviewDialog = null!;
	private WardrobeDrawerDialog _wardrobeDialog = null!;
	private FileDialog _savePhotoDialog = null!;
	private Image? _pendingSaveImage;
	private bool _pendingSaveTransparent;
	private bool _isCapturing;
	private Control[] _tabPages = [];

	private OptionButton _clanOption = null!;
	private OptionButton _genderOption = null!;
	private string? _presetFolder;
	private List<CharacterPresetInfo> _detectedPresets = [];
	private Label _presetInfoLabel = null!;
	private OptionButton _presetOption = null!;
	private Button _importPresetBtn = null!;
	private FileDialog _presetFileDialog = null!;
	private HSlider _heightSlider = null!;
	private Label _heightValLbl = null!;
	private Control _bustRow = null!;
	private HSlider _bustSlider = null!;
	private Label _bustValLbl = null!;
	private Control _tailLenRow = null!;
	private Label _tailLenTitleLbl = null!;
	private HSlider _tailLenSlider = null!;
	private Label _tailLenValLbl = null!;

	private IconGridSelector _faceGrid = null!;
	private OptionButton _jawOption = null!;
	private OptionButton _eyeShapeOption = null!;
	private OptionButton _irisSizeOption = null!;
	private OptionButton _eyebrowsOption = null!;
	private OptionButton _noseOption = null!;
	private OptionButton _mouthOption = null!;
	private HBoxContainer _facialFeatureRow = null!;
	private readonly List<Button> _facialFeatureBtns = new();
	private List<CustomizeOption> _currentFaces = [];

	private CheckBox _unlockableHairCheck = null!;
	private IconGridSelector _hairGrid = null!;
	private IconGridSelector _tailGrid = null!;

	private PalettePickerControl _skinPalette = null!;
	private PalettePickerControl _hairPalette = null!;
	private CheckBox _highlightsCheck = null!;
	private PalettePickerControl _highlightPalette = null!;
	private PalettePickerControl _eyePalette = null!;
	private CheckBox _oddEyesCheck = null!;
	private PalettePickerControl _eyeRightPalette = null!;
	private OptionButton _lipModeOption = null!;
	private PalettePickerControl _lipPalette = null!;
	private PalettePickerControl _tattooPalette = null!;
	private IconGridSelector _facePaintGrid = null!;
	private CheckBox _flipFacePaintCheck = null!;
	private OptionButton _facePaintModeOption = null!;
	private PalettePickerControl _facePaintPalette = null!;

	private GlamourPanel _glamourPanel = null!;
	private PoseEmotePanel _poseEmotePanel = null!;
	private PluginsPanel _pluginsPanel = null!;
	private StudioGposePanel _studioPanel = null!;
	private CommunityExportPanel _exportPanel = null!;
	private FileDialog _folderDialog = null!;
	private FileDialog _savePresetFileDialog = null!;

	// Studio GPose Pro live state (persisted across language HUD rebuilds)
	private sealed record GposeLightRig(OmniLight3D Omni, DirectionalLight3D Dir, MeshInstance3D Marker, StandardMaterial3D MarkerMat);
	private readonly StudioCameraSettings _studioCamSettings = new();
	private readonly StudioLightingSettings _studioLightingSettings = new();
	private readonly StudioPostProcessSettings _studioPostSettings = new();
	private readonly StudioBackdropSettings _studioBackdropSettings = new();
	private ShaderMaterial? _customBackdropMat;
	private MeshInstance3D? _customBackdropMesh;
	private ImageTexture? _customBackdropTex;
	private string? _customBackdropInfo;
	private GposeLightRig[] _gposeLights = [];
	private CanvasLayer? _vignetteLayer;
	private ShaderMaterial? _vignetteMat;
	private ImageTexture? _colorGradeLut;
	private float _skyboxBaseAmbientEnergy = 0.26f;

	// 3D Studio
	private SubViewportContainer _subContainer = null!;
	private SubViewport _subViewport = null!;
	private OrbitalCamera _camera = null!;
	private Node3D _characterRoot = null!;
	private PoseController _poseController = null!;
	private StudioFurnitureRig _furnitureRig = null!;
	private PoseGizmo3D _poseGizmo = null!;
	private float _lastHeightScale = 1.0f;
	private global::Godot.Environment _studioEnv = null!;
	private ShaderMaterial? _backdropMat;
	private MeshInstance3D? _backdropDome;
	private ShaderMaterial? _floorMat;
	private MeshInstance3D? _floorMesh;
	private ProceduralSkyMaterial? _skyMat;
	private DirectionalLight3D? _keyLight;
	private DirectionalLight3D? _fillLight;
	private DirectionalLight3D? _rimLight;

	public override void _Ready()
	{
		SetAnchorsPreset(LayoutPreset.FullRect);
		InputModeManager.ConfigureDpadOnlyUiActions();
		_appSettings = AppSettingsService.Load();
		L.SetLanguage(_appSettings.Language);
		Theme = XivTheme.CreateGlobalTheme();

		BuildStudioViewport();
		BuildHud();

		InputModeManager.ModeChanged += OnInputModeChanged;
		UpdateControlsHint();

		var detected = GameDataService.AutoDetectGamePath();
		if (detected is not null)
		{
			InitializeGameData(detected);
		}
		else
		{
			_pathLabel.Text = L.T("app.not_detected");
			_statusLabel.Text = L.T("app.not_detected.hint");
		}
	}

	public override void _ExitTree()
	{
		InputModeManager.ModeChanged -= OnInputModeChanged;
	}

	public override void _Input(InputEvent @event)
	{
		// Dynamically switch between Keyboard/Mouse/Touch mode and Xbox Controller mode on live input
		InputModeManager.ProcessInputEvent(@event);

		// If the user presses D-Pad in Gamepad mode while the inspector is visible and nothing is focused,
		// focus the first control in the active tab immediately so D-Pad navigation works on the first press!
		if (@event is InputEventJoypadButton jb && jb.Pressed &&
		    jb.ButtonIndex is JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight)
		{
			if (_inspectorVisible && _photoCropDialog is not { Visible: true } && GetViewport().GuiGetFocusOwner() is null)
			{
				FocusFirstControlInActiveTab();
				GetViewport().SetInputAsHandled();
			}
		}
	}

	public override void _Process(double delta)
	{
		if (_camera is not null)
		{
			bool modalOpen = _photoCropDialog is { Visible: true }
			              || _communityPreviewDialog is { Visible: true }
			              || _wardrobeDialog is { Visible: true };
			_camera.EnableGamepadCamera = !modalOpen;
			// Dedicated analog sticks: Left Stick pans/moves framing even while Inspector is open!
			_camera.AllowLeftStickPan = !modalOpen;
		}

		ProcessDpadAutoRepeat(delta);
		UpdateLiveFurnitureAlignment();
	}

	private void ProcessDpadAutoRepeat(double delta)
	{
		if (!InputModeManager.IsGamepad)
		{
			_heldDpadButton = null;
			return;
		}

		JoyButton? activeDir = null;
		var pads = Input.GetConnectedJoypads();
		foreach (int dev in pads)
		{
			if (Input.IsJoyButtonPressed(dev, JoyButton.DpadDown)) { activeDir = JoyButton.DpadDown; break; }
			if (Input.IsJoyButtonPressed(dev, JoyButton.DpadUp)) { activeDir = JoyButton.DpadUp; break; }
			if (Input.IsJoyButtonPressed(dev, JoyButton.DpadRight)) { activeDir = JoyButton.DpadRight; break; }
			if (Input.IsJoyButtonPressed(dev, JoyButton.DpadLeft)) { activeDir = JoyButton.DpadLeft; break; }
		}

		if (activeDir is null)
		{
			_heldDpadButton = null;
			return;
		}

		if (_heldDpadButton != activeDir)
		{
			_heldDpadButton = activeDir;
			_dpadRepeatTimer = 0.36; // Initial hold delay before auto-repeat kicks in
			return;
		}

		_dpadRepeatTimer -= delta;
		if (_dpadRepeatTimer <= 0.0)
		{
			_dpadRepeatTimer = 0.105; // Smooth console-style repeat cadence
			string action = activeDir.Value switch
			{
				JoyButton.DpadUp => "ui_up",
				JoyButton.DpadDown => "ui_down",
				JoyButton.DpadLeft => "ui_left",
				_ => "ui_right"
			};
			Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
			Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
		}
	}

	private void OnInputModeChanged(UiInputMode mode)
	{
		UpdateControlsHint();

		if (mode == UiInputMode.Gamepad)
		{
			if (_inspectorVisible && _photoCropDialog is not { Visible: true } && GetViewport().GuiGetFocusOwner() is null)
				FocusFirstControlInActiveTab();
		}
		else
		{
			// Clear lingering gamepad focus border when user returns to Mouse/Keyboard (unless typing in LineEdit)
			if (GetViewport().GuiGetFocusOwner() is Control focused && focused is not LineEdit)
				focused.ReleaseFocus();
		}
	}

	private void UpdateControlsHint()
	{
		bool isGamepad = InputModeManager.IsGamepad;
		if (_controlsHintLabel is not null && IsInstanceValid(_controlsHintLabel))
			_controlsHintLabel.Visible = !isGamepad;
		if (_xboxHintBar is not null && IsInstanceValid(_xboxHintBar))
			_xboxHintBar.Visible = isGamepad;
		if (_inspectorXboxBar is not null && IsInstanceValid(_inspectorXboxBar))
			_inspectorXboxBar.Visible = isGamepad;
	}

	private bool CloseAnyOpenCharacterDrawer()
	{
		if (_faceGrid is { IsOpen: true } && _faceGrid.CloseAndRefocus()) return true;
		if (_hairGrid is { IsOpen: true } && _hairGrid.CloseAndRefocus()) return true;
		if (_tailGrid is { IsOpen: true } && _tailGrid.CloseAndRefocus()) return true;
		if (_facePaintGrid is { IsOpen: true } && _facePaintGrid.CloseAndRefocus()) return true;

		if (_skinPalette is { IsOpen: true } && _skinPalette.CloseAndRefocus()) return true;
		if (_hairPalette is { IsOpen: true } && _hairPalette.CloseAndRefocus()) return true;
		if (_highlightPalette is { IsOpen: true } && _highlightPalette.CloseAndRefocus()) return true;
		if (_eyePalette is { IsOpen: true } && _eyePalette.CloseAndRefocus()) return true;
		if (_eyeRightPalette is { IsOpen: true } && _eyeRightPalette.CloseAndRefocus()) return true;
		if (_lipPalette is { IsOpen: true } && _lipPalette.CloseAndRefocus()) return true;
		if (_tattooPalette is { IsOpen: true } && _tattooPalette.CloseAndRefocus()) return true;
		if (_facePaintPalette is { IsOpen: true } && _facePaintPalette.CloseAndRefocus()) return true;
		return false;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventJoypadButton joy || !joy.Pressed)
			return;

		// Modal Photo Crop dialog gets priority for Xbox buttons
		if (_photoCropDialog is { Visible: true })
		{
			switch (joy.ButtonIndex)
			{
				case JoyButton.LeftShoulder:
					_photoCropDialog.CyclePreset(-1);
					GetViewport().SetInputAsHandled();
					return;
				case JoyButton.RightShoulder:
					_photoCropDialog.CyclePreset(1);
					GetViewport().SetInputAsHandled();
					return;
				case JoyButton.B:
					_photoCropDialog.Visible = false;
					GetViewport().SetInputAsHandled();
					return;
			}
			return;
		}

		switch (joy.ButtonIndex)
		{
			case JoyButton.LeftShoulder:
			{
				int next = (_activeTabIndex + _tabPages.Length - 1) % _tabPages.Length;
				if (!_inspectorVisible) SetInspectorVisible(true);
				SelectTab(next);
				FocusFirstControlInActiveTab();
				GetViewport().SetInputAsHandled();
				break;
			}
			case JoyButton.RightShoulder:
			{
				int next = (_activeTabIndex + 1) % _tabPages.Length;
				if (!_inspectorVisible) SetInspectorVisible(true);
				SelectTab(next);
				FocusFirstControlInActiveTab();
				GetViewport().SetInputAsHandled();
				break;
			}
			case JoyButton.X:
				_camera?.ToggleBodyFaceFocus();
				GetViewport().SetInputAsHandled();
				break;
			case JoyButton.Y:
				SetInspectorVisible(!_inspectorVisible);
				if (_inspectorVisible)
					FocusFirstControlInActiveTab();
				else
					GetViewport().GuiReleaseFocus();
				GetViewport().SetInputAsHandled();
				break;
			case JoyButton.Back:
				TriggerCapturePrimary(quickSaveIfTransparent: true);
				GetViewport().SetInputAsHandled();
				break;
			case JoyButton.Start:
				if (_poseController?.ActiveEmoteName is not null)
					_poseController.TogglePlayPause();
				else
					ToggleBorderlessFullscreen();
				GetViewport().SetInputAsHandled();
				break;
			case JoyButton.RightStick:
				_camera?.FocusFullBody();
				GetViewport().SetInputAsHandled();
				break;
			case JoyButton.LeftStick:
				_skyMode = (_skyMode + 1) % 10;
				_skyboxOption.Select(_skyMode);
				ApplyStudioSkybox(_skyMode);
				GetViewport().SetInputAsHandled();
				break;
			case JoyButton.B:
				if (_capturePopover is { Visible: true })
				{
					_capturePopover.Visible = false;
					GetViewport().SetInputAsHandled();
				}
				else if (_activeTabIndex == 0 && CloseAnyOpenCharacterDrawer())
				{
					GetViewport().SetInputAsHandled();
				}
				else if (_glamourPanel is not null && _glamourPanel.CloseOpenDrawers())
				{
					GetViewport().SetInputAsHandled();
				}
				else if (_inspectorVisible)
				{
					SetInspectorVisible(false);
					GetViewport().GuiReleaseFocus();
					GetViewport().SetInputAsHandled();
				}
				break;
		}
	}

	private void FocusFirstControlInActiveTab()
	{
		if (_activeTabIndex < 0 || _activeTabIndex >= _tabPages.Length)
			return;

		var first = FindFirstFocusable(_tabPages[_activeTabIndex]);
		first?.GrabFocus();
	}

	private static Control? FindFirstFocusable(Node root)
	{
		foreach (Node child in root.GetChildren())
		{
			if (child is Control ctrl && ctrl.Visible)
			{
				if (ctrl.FocusMode == FocusModeEnum.All &&
				    ctrl is not ScrollContainer &&
				    ctrl is not PanelContainer &&
				    ctrl is not VBoxContainer &&
				    ctrl is not HBoxContainer &&
				    ctrl is not MarginContainer &&
				    ctrl is not GridContainer &&
				    !(ctrl is BaseButton { Disabled: true }))
				{
					return ctrl;
				}

				var nested = FindFirstFocusable(ctrl);
				if (nested is not null)
					return nested;
			}
		}
		return null;
	}

	private void SwitchLanguage(string langCode)
	{
		if (string.Equals(L.CurrentLanguage, langCode, StringComparison.OrdinalIgnoreCase))
			return;

		L.SetLanguage(langCode);
		_appSettings.Language = L.CurrentLanguage;
		AppSettingsService.Save(_appSettings);

		RebuildHudForLanguage();
	}

	private void RebuildHudForLanguage()
	{
		bool captureTransp = _captureTransparentCheck?.ButtonPressed ?? false;
		bool captureHiRes = _captureHiResCheck?.ButtonPressed ?? true;

		if (_hudRoot is not null && IsInstanceValid(_hudRoot))
		{
			RemoveChild(_hudRoot);
			_hudRoot.QueueFree();
		}

		BuildHud();
		_captureTransparentCheck!.ButtonPressed = captureTransp;
		_captureHiResCheck!.ButtonPressed = captureHiRes;

		SelectTab(_activeTabIndex);
		SetInspectorVisible(_inspectorVisible);
		_skyboxOption.Select(_skyMode);
		ApplyStudioSkybox(_skyMode);
		SyncStudioUiFromState();
		UpdateControlsHint();

		if (_loadedGameDir is not null && _gameData is not null && _catalog is not null && _palettes is not null &&
		    _equipment is not null && _emotes is not null && _splineDecoder is not null && _gmp is not null)
		{
			_pathLabel.Text = _loadedGameDir;
			_pathLabel.TooltipText = _loadedGameDir;

			_glamourPanel.Initialize(_equipment, _catalog, _state, _gmp);
			_poseEmotePanel.Initialize(_gameData, _texDecoder!, _emotes, _catalog, _splineDecoder, _poseController);
			_pluginsPanel.Initialize(_appSettings, _state, _catalog, _palettes, _equipment, applyVfsOnInit: false);
			_pluginsPanel.BindPoseContext(_poseController, _lastSkeleton, _lastRaceCode);

			RefreshPresetList();
			RefreshCatalogAndPalettes();
			SyncCharacterUiFromState();
			_glamourPanel.RefreshFromState();
			_poseEmotePanel.UpdateSkeleton(_lastSkeleton, _lastRaceCode);
			_poseEmotePanel.UpdateWeaponState(_state.MainHand.Item, _state.WeaponsSheathed);
			_pluginsPanel.UpdateSkeletonContext(_lastSkeleton, _lastRaceCode);
			_statusLabel.Text = L.T("tab.character.title");
		}
		else
		{
			_pathLabel.Text = L.T("app.not_detected");
			_statusLabel.Text = L.T("app.not_detected.hint");
		}
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is not InputEventKey key || !key.Pressed || key.Echo)
			return;

		// Avoid hijacking shortcuts while typing inside a search box
		bool typing = GetViewport().GuiGetFocusOwner() is LineEdit;

		if (key.Keycode == Key.F11)
		{
			ToggleBorderlessFullscreen();
			GetViewport().SetInputAsHandled();
		}
		else if (key.Keycode == Key.Tab && !typing)
		{
			SetInspectorVisible(!_inspectorVisible);
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.Keycode == Key.Key1)
		{
			SelectTab(0);
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.Keycode == Key.Key2)
		{
			SelectTab(1);
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.Keycode == Key.Key3)
		{
			SelectTab(2);
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.Keycode == Key.Key4)
		{
			SelectTab(3);
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.Keycode == Key.Key5)
		{
			SelectTab(4);
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.Keycode == Key.Key6)
		{
			SelectTab(5);
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.CtrlPressed && key.Keycode == Key.Z)
		{
			if (key.ShiftPressed)
				TriggerPoseRedoShortcut();
			else
				TriggerPoseUndoShortcut();
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.CtrlPressed && key.Keycode == Key.Y)
		{
			TriggerPoseRedoShortcut();
			GetViewport().SetInputAsHandled();
		}
		else if (!typing && key.Keycode == Key.F)
		{
			ToggleLookAtFreezeShortcut();
			GetViewport().SetInputAsHandled();
		}
		else if (key.Keycode == Key.F12)
		{
			TriggerCapturePrimary(quickSaveIfTransparent: true);
			GetViewport().SetInputAsHandled();
		}
		else if (key.Keycode == Key.Escape)
		{
			if (_wardrobeDialog is { Visible: true })
			{
				_wardrobeDialog.Visible = false;
				GetViewport().SetInputAsHandled();
			}
			else if (_communityPreviewDialog is { Visible: true })
			{
				_communityPreviewDialog.Visible = false;
				GetViewport().SetInputAsHandled();
			}
			else if (_photoCropDialog is { Visible: true })
			{
				_photoCropDialog.Visible = false;
				GetViewport().SetInputAsHandled();
			}
			else if (_capturePopover is { Visible: true })
			{
				_capturePopover.Visible = false;
				GetViewport().SetInputAsHandled();
			}
			else if (_glamourPanel is not null && _glamourPanel.CloseOpenDrawers())
			{
				GetViewport().SetInputAsHandled();
			}
		}
	}

	private void BuildStudioViewport()
	{
		// =====================================================================
		// 1. FULL-BLEED 3D STUDIO VIEWPORT (100% OF WINDOW — BUILT ONCE)
		// =====================================================================
		_subContainer = new SubViewportContainer
		{
			Stretch = true,
			MouseFilter = MouseFilterEnum.Stop
		};
		_subContainer.SetAnchorsPreset(LayoutPreset.FullRect);
		_subContainer.GuiInput += ev =>
		{
			if (_poseGizmo is not null && _poseGizmo.HandleViewportInput(ev, _camera, _subContainer, _subViewport))
				return;
			_camera?.HandleViewportInput(ev);
		};
		AddChild(_subContainer);

		_subViewport = new SubViewport
		{
			OwnWorld3D = true,
			Msaa3D = Viewport.Msaa.Msaa4X,
			UseTaa = false,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always
		};
		_subContainer.AddChild(_subViewport);

		BuildStudioScene(_subViewport);
	}

	private void BuildHud()
	{
		_hudRoot = new Control { MouseFilter = MouseFilterEnum.Ignore };
		_hudRoot.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_hudRoot);

		// =====================================================================
		// 2. TOP-LEFT FLOATING HEADER (BREADCRUMB + GAME FOLDER)
		// =====================================================================
		var topLeftPill = new PanelContainer();
		topLeftPill.AddThemeStyleboxOverride("panel", XivTheme.CreateHudPillBox());
		topLeftPill.AnchorLeft = 0f;
		topLeftPill.AnchorTop = 0f;
		topLeftPill.OffsetLeft = 18;
		topLeftPill.OffsetTop = 14;
		_hudRoot.AddChild(topLeftPill);

		var topLeftRow = new HBoxContainer();
		topLeftRow.AddThemeConstantOverride("separation", 10);
		topLeftPill.AddChild(topLeftRow);

		var accentDot = new ColorRect
		{
			Color = XivTheme.AccentGold,
			CustomMinimumSize = new Vector2(3, 22)
		};
		topLeftRow.AddChild(accentDot);

		var titleCol = new VBoxContainer();
		titleCol.AddThemeConstantOverride("separation", 0);
		_breadcrumbLabel = new Label
		{
			Text = $"XIV CHAR VIEWER  /  {L.T("tab.character.title")}",
			Modulate = Colors.White
		};
		_breadcrumbLabel.AddThemeFontSizeOverride("font_size", 13);
		_pathLabel = new Label
		{
			Text = L.T("app.detecting"),
			CustomMinimumSize = new Vector2(180, 0),
			ClipText = true,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			Modulate = XivTheme.TextMuted
		};
		_pathLabel.AddThemeFontSizeOverride("font_size", 10);
		titleCol.AddChild(_breadcrumbLabel);
		titleCol.AddChild(_pathLabel);
		topLeftRow.AddChild(titleCol);

		var folderBtn = new Button
		{
			Text = L.T("app.game_folder"),
			TooltipText = L.T("app.game_folder.tip"),
			FocusMode = FocusModeEnum.Click
		};
		folderBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(folderBtn);
		folderBtn.Pressed += () => _folderDialog.PopupCentered(new Vector2I(720, 480));
		topLeftRow.AddChild(folderBtn);

		// =====================================================================
		// 3. TOP-RIGHT FLOATING STUDIO TOOLBAR (CAMERA, LIGHT, BACKDROP, LANG, FULLSCREEN)
		// =====================================================================
		var topRightPill = new PanelContainer();
		topRightPill.AddThemeStyleboxOverride("panel", XivTheme.CreateHudPillBox());
		topRightPill.AnchorLeft = 1f;
		topRightPill.AnchorRight = 1f;
		topRightPill.AnchorTop = 0f;
		topRightPill.GrowHorizontal = GrowDirection.Begin;
		topRightPill.OffsetRight = -18;
		topRightPill.OffsetTop = 14;
		_hudRoot.AddChild(topRightPill);

		var topBarRow = new HBoxContainer();
		topBarRow.AddThemeConstantOverride("separation", 6);
		topRightPill.AddChild(topBarRow);

		topBarRow.AddChild(XboxGlyph.CreateAutoVisible(XboxButtonGlyph.X, 18f));
		var bodyCamBtn = new Button { Text = L.T("cam.body"), TooltipText = L.T("cam.body.tip"), FocusMode = FocusModeEnum.Click };
		bodyCamBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(bodyCamBtn);
		bodyCamBtn.Pressed += () => _camera.FocusFullBody();
		topBarRow.AddChild(bodyCamBtn);

		var faceCamBtn = new Button { Text = L.T("cam.face"), TooltipText = L.T("cam.face.tip"), FocusMode = FocusModeEnum.Click };
		faceCamBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(faceCamBtn);
		faceCamBtn.Pressed += () => _camera.FocusFace();
		topBarRow.AddChild(faceCamBtn);

		_lookAtQuickBtn = new Button { Text = L.T("cam.lookat"), TooltipText = L.T("cam.lookat.tip"), FocusMode = FocusModeEnum.Click };
		_lookAtQuickBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_lookAtQuickBtn, highlighted: _poseController?.LookAtMode != LookAtMode.Off);
		_lookAtQuickBtn.Pressed += CycleQuickLookAt;
		topBarRow.AddChild(_lookAtQuickBtn);

		var wardrobeBtn = new Button { Text = L.T("cam.wardrobe"), TooltipText = L.T("cam.wardrobe.tip"), FocusMode = FocusModeEnum.Click };
		wardrobeBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(wardrobeBtn);
		wardrobeBtn.Pressed += () => _wardrobeDialog?.OpenAndRefresh();
		topBarRow.AddChild(wardrobeBtn);

		var lightLbl = new Label { Text = L.T("cam.light"), Modulate = XivTheme.TextMuted };
		lightLbl.AddThemeFontSizeOverride("font_size", 11);
		topBarRow.AddChild(lightLbl);

		var lightSlider = new HSlider
		{
			MinValue = 0.45,
			MaxValue = 1.65,
			Step = 0.02,
			Value = _studioExposure,
			CustomMinimumSize = new Vector2(74, 0),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			TooltipText = L.T("cam.light.tip"),
			FocusMode = FocusModeEnum.Click
		};
		_topLightSlider = lightSlider;
		lightSlider.ValueChanged += val =>
		{
			_studioExposure = (float)val;
			_studioPostSettings.Exposure = _studioExposure;
			if (_studioEnv is not null)
				_studioEnv.TonemapExposure = _studioExposure;
			_studioPanel?.SyncExposureFromToolbar(_studioExposure);
		};
		topBarRow.AddChild(lightSlider);

		topBarRow.AddChild(XboxGlyph.CreateAutoVisible(XboxButtonGlyph.L3, 18f));
		_skyboxOption = new OptionButton
		{
			ClipText = true,
			FitToLongestItem = false,
			CustomMinimumSize = new Vector2(146, 0),
			TooltipText = L.T("cam.skybox.tip"),
			FocusMode = FocusModeEnum.Click
		};
		_skyboxOption.AddThemeFontSizeOverride("font_size", 11);
		for (int s = 0; s <= 9; s++)
			_skyboxOption.AddItem(L.T($"sky.{s}"), s);
		_skyboxOption.Select(_skyMode);
		_skyboxOption.ItemSelected += idx => ApplyStudioSkybox((int)idx);
		topBarRow.AddChild(_skyboxOption);

		_gridToggleBtn = new Button
		{
			Text = L.T("cam.grid"),
			TooltipText = L.T("cam.grid.tip"),
			FocusMode = FocusModeEnum.Click
		};
		_gridToggleBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_gridToggleBtn, highlighted: _showStudioGrid);
		_gridToggleBtn.Pressed += ToggleStudioGrid;
		topBarRow.AddChild(_gridToggleBtn);

		topBarRow.AddChild(XboxGlyph.CreateAutoVisible(XboxButtonGlyph.View, 18f));
		_captureBtn = new Button
		{
			Text = L.T("cam.photo"),
			TooltipText = L.T("cam.photo.tip"),
			FocusMode = FocusModeEnum.Click
		};
		_captureBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_captureBtn, highlighted: true);
		_captureBtn.Pressed += ToggleCapturePopover;
		topBarRow.AddChild(_captureBtn);

		_languageOption = new OptionButton
		{
			ClipText = true,
			FitToLongestItem = false,
			CustomMinimumSize = new Vector2(92, 0),
			TooltipText = L.T("app.lang.tip"),
			FocusMode = FocusModeEnum.Click
		};
		_languageOption.AddThemeFontSizeOverride("font_size", 11);
		int selectedLangIdx = 0;
		for (int li = 0; li < L.SupportedLanguages.Length; li++)
		{
			var (code, nativeName) = L.SupportedLanguages[li];
			_languageOption.AddItem(nativeName, li);
			if (string.Equals(code, L.CurrentLanguage, StringComparison.OrdinalIgnoreCase))
				selectedLangIdx = li;
		}
		_languageOption.Select(selectedLangIdx);
		_languageOption.ItemSelected += idx =>
		{
			int i = (int)idx;
			if (i >= 0 && i < L.SupportedLanguages.Length)
				SwitchLanguage(L.SupportedLanguages[i].Code);
		};
		topBarRow.AddChild(_languageOption);

		topBarRow.AddChild(XboxGlyph.CreateAutoVisible(XboxButtonGlyph.Menu, 18f));
		_fullscreenBtn = new Button
		{
			Text = _isBorderlessFullscreen ? L.T("cam.windowed") : L.T("cam.fullscreen"),
			TooltipText = L.T("cam.fullscreen.tip"),
			FocusMode = FocusModeEnum.Click
		};
		_fullscreenBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_fullscreenBtn, highlighted: _isBorderlessFullscreen);
		_fullscreenBtn.Pressed += ToggleBorderlessFullscreen;
		topBarRow.AddChild(_fullscreenBtn);

		// =====================================================================
		// 4. RIGHT-EDGE VERTICAL NAVIGATION RAIL
		// =====================================================================
		var railVBox = new VBoxContainer
		{
			AnchorLeft = 1f,
			AnchorRight = 1f,
			AnchorTop = 0.5f,
			AnchorBottom = 0.5f,
			OffsetLeft = -88,
			OffsetRight = 0,
			OffsetTop = -270,
			OffsetBottom = 270
		};
		railVBox.AddThemeConstantOverride("separation", 4);
		_hudRoot.AddChild(railVBox);

		var lbWrap = new CenterContainer();
		lbWrap.AddChild(XboxGlyph.CreateAutoVisible(XboxButtonGlyph.LB, 19f));
		railVBox.AddChild(lbWrap);

		_railCharBtn = CreateRailButton(L.T("tab.character.rail"), L.T("tab.character.tip"), 0);
		_railGearBtn = CreateRailButton(L.T("tab.glamour.rail"), L.T("tab.glamour.tip"), 1);
		_railAnimBtn = CreateRailButton(L.T("tab.anim.rail"), L.T("tab.anim.tip"), 2);
		_railPluginsBtn = CreateRailButton(L.T("tab.plugins.rail"), L.T("tab.plugins.tip"), 3);
		_railStudioBtn = CreateRailButton(L.T("tab.studio.rail"), L.T("tab.studio.tip"), 4);
		_railExportBtn = CreateRailButton(L.T("tab.export.rail"), L.T("tab.export.tip"), 5);

		_railToggleBtn = new Button
		{
			Text = _inspectorVisible ? L.T("rail.hide") : L.T("rail.show"),
			CustomMinimumSize = new Vector2(88, 42),
			TooltipText = L.T("rail.toggle.tip"),
			FocusMode = FocusModeEnum.Click
		};
		_railToggleBtn.AddThemeFontSizeOverride("font_size", 10);
		XivTheme.StyleRailButton(_railToggleBtn, active: false);
		_railToggleBtn.Pressed += () => SetInspectorVisible(!_inspectorVisible);

		railVBox.AddChild(_railCharBtn);
		railVBox.AddChild(_railGearBtn);
		railVBox.AddChild(_railAnimBtn);
		railVBox.AddChild(_railPluginsBtn);
		railVBox.AddChild(_railStudioBtn);
		railVBox.AddChild(_railExportBtn);

		var rbWrap = new CenterContainer();
		rbWrap.AddChild(XboxGlyph.CreateAutoVisible(XboxButtonGlyph.RB, 19f));
		railVBox.AddChild(rbWrap);

		railVBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
		var yWrap = new CenterContainer();
		yWrap.AddChild(XboxGlyph.CreateAutoVisible(XboxButtonGlyph.Y, 18f));
		railVBox.AddChild(yWrap);
		railVBox.AddChild(_railToggleBtn);

		// =====================================================================
		// 5. FLOATING RIGHT INSPECTOR DRAWER
		// =====================================================================
		_inspectorDrawer = new PanelContainer
		{
			AnchorLeft = 1f,
			AnchorRight = 1f,
			AnchorTop = 0f,
			AnchorBottom = 1f,
			OffsetLeft = -516,
			OffsetRight = -94,
			OffsetTop = 66,
			OffsetBottom = -16,
			ClipContents = true
		};
		_inspectorDrawer.AddThemeStyleboxOverride("panel", XivTheme.CreateInspectorDrawerBox());
		_hudRoot.AddChild(_inspectorDrawer);

		var drawerRoot = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		drawerRoot.AddThemeConstantOverride("separation", 8);
		_inspectorDrawer.AddChild(drawerRoot);

		// Drawer Accent Header
		var drawerHeader = new HBoxContainer();
		drawerHeader.AddThemeConstantOverride("separation", 8);
		drawerHeader.AddChild(new ColorRect
		{
			Color = XivTheme.AccentGold,
			CustomMinimumSize = new Vector2(3, 20)
		});
		_drawerTitleLabel = new Label
		{
			Text = L.T("tab.character.title"),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			Modulate = XivTheme.TextGold
		};
		_drawerTitleLabel.AddThemeFontSizeOverride("font_size", 15);
		drawerHeader.AddChild(_drawerTitleLabel);
		drawerRoot.AddChild(drawerHeader);
		drawerRoot.AddChild(new HSeparator());

		// Content stack (4 pages toggled cleanly by the side rail!)
		var contentStack = new Control
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ClipContents = true
		};
		drawerRoot.AddChild(contentStack);

		var charPage = BuildCharacterTabPage();
		var gearPage = BuildGlamourTabPage();
		var animPage = BuildAnimationTabPage();
		var pluginsPage = BuildPluginsTabPage();
		var studioPage = BuildStudioTabPage();
		var exportPage = BuildExportTabPage();

		_tabPages = [charPage, gearPage, animPage, pluginsPage, studioPage, exportPage];
		foreach (var page in _tabPages)
		{
			page.SetAnchorsPreset(LayoutPreset.FullRect);
			contentStack.AddChild(page);
		}

		drawerRoot.AddChild(new HSeparator());

		// Xbox Series quick navigation strip inside Inspector footer (auto-visible only in Gamepad mode)
		_inspectorXboxBar = new HBoxContainer
		{
			Visible = InputModeManager.IsGamepad
		};
		_inspectorXboxBar.AddThemeConstantOverride("separation", 12);
		_inspectorXboxBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.DPad, L.T("gp.nav"), 17f, 11));
		_inspectorXboxBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.A, L.T("gp.select"), 17f, 11));
		_inspectorXboxBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.B, L.T("gp.back"), 17f, 11));
		drawerRoot.AddChild(_inspectorXboxBar);

		_statusLabel = new Label
		{
			Text = L.T("app.initializing"),
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			Modulate = XivTheme.TextMuted
		};
		_statusLabel.AddThemeFontSizeOverride("font_size", 11);
		drawerRoot.AddChild(_statusLabel);

		// =====================================================================
		// 6. BOTTOM-LEFT ADAPTIVE CONTROLS HINT PILL (DESKTOP/TOUCH vs XBOX SERIES)
		// =====================================================================
		var hintPill = new PanelContainer();
		hintPill.AddThemeStyleboxOverride("panel", XivTheme.CreateHudPillBox());
		hintPill.AnchorLeft = 0f;
		hintPill.AnchorTop = 1f;
		hintPill.AnchorBottom = 1f;
		hintPill.GrowVertical = GrowDirection.Begin;
		hintPill.OffsetLeft = 18;
		hintPill.OffsetBottom = -14;
		_hudRoot.AddChild(hintPill);

		var hintStack = new HBoxContainer();
		hintPill.AddChild(hintStack);

		_controlsHintLabel = new Label
		{
			Text = L.T("hint.desktop"),
			Visible = !InputModeManager.IsGamepad,
			Modulate = new Color(0.90f, 0.92f, 0.95f, 0.90f)
		};
		_controlsHintLabel.AddThemeFontSizeOverride("font_size", 11);
		hintStack.AddChild(_controlsHintLabel);

		_xboxHintBar = new HBoxContainer
		{
			Visible = InputModeManager.IsGamepad
		};
		_xboxHintBar.AddThemeConstantOverride("separation", 11);
		_xboxHintBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.LS, L.T("gp.move"), 18f, 11));
		_xboxHintBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.RS, L.T("gp.orbit"), 18f, 11));
		_xboxHintBar.AddChild(XboxGlyph.CreateDualPrompt(XboxButtonGlyph.LT, XboxButtonGlyph.RT, L.T("gp.zoom"), 17f, 11));
		_xboxHintBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.DPad, L.T("gp.nav"), 18f, 11));
		_xboxHintBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.A, L.T("gp.select"), 18f, 11));
		_xboxHintBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.B, L.T("gp.back"), 18f, 11));
		_xboxHintBar.AddChild(XboxGlyph.CreateDualPrompt(XboxButtonGlyph.LB, XboxButtonGlyph.RB, L.T("gp.tabs"), 17f, 11));
		_xboxHintBar.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.R3, L.T("gp.reset"), 18f, 11));
		hintStack.AddChild(_xboxHintBar);

		// Floating Photo Capture Popover (anchored neatly beneath top-right toolbar)
		_capturePopover = new PanelContainer
		{
			Visible = false,
			AnchorLeft = 1f,
			AnchorRight = 1f,
			AnchorTop = 0f,
			GrowHorizontal = GrowDirection.Begin,
			OffsetRight = -18,
			OffsetTop = 58,
			CustomMinimumSize = new Vector2(288, 0)
		};
		_capturePopover.AddThemeStyleboxOverride("panel", XivTheme.CreateInspectorDrawerBox());
		_hudRoot.AddChild(_capturePopover);

		var capVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		capVbox.AddThemeConstantOverride("separation", 8);
		_capturePopover.AddChild(capVbox);

		var capHeader = new HBoxContainer();
		var capTitle = new Label
		{
			Text = L.T("photo.title"),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			Modulate = XivTheme.TextGold
		};
		capTitle.AddThemeFontSizeOverride("font_size", 12);
		var capCloseBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(26, 24) };
		capCloseBtn.AddThemeFontSizeOverride("font_size", 11);
		capCloseBtn.Pressed += () => _capturePopover.Visible = false;
		capHeader.AddChild(capTitle);
		capHeader.AddChild(capCloseBtn);
		capVbox.AddChild(capHeader);
		capVbox.AddChild(new HSeparator());

		_captureTransparentCheck = new CheckBox
		{
			Text = L.T("photo.transparent"),
			ButtonPressed = false,
			ClipText = true,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_captureTransparentCheck.Toggled += _ => UpdateCaptureResolutionPreview();
		capVbox.AddChild(_captureTransparentCheck);

		_captureHiResCheck = new CheckBox
		{
			Text = L.T("photo.hires"),
			ButtonPressed = true,
			ClipText = true,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_captureHiResCheck.Toggled += _ => UpdateCaptureResolutionPreview();
		capVbox.AddChild(_captureHiResCheck);

		_captureResLabel = new Label
		{
			Text = "—",
			Modulate = XivTheme.TextMuted,
			ClipText = true
		};
		_captureResLabel.AddThemeFontSizeOverride("font_size", 11);
		capVbox.AddChild(_captureResLabel);

		var capBtnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		capBtnRow.AddThemeConstantOverride("separation", 6);
		capVbox.AddChild(capBtnRow);

		_capturePrimaryBtn = new Button
		{
			Text = L.T("photo.preview_crop"),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			TooltipText = L.T("photo.preview_crop.tip")
		};
		_capturePrimaryBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_capturePrimaryBtn, highlighted: true);
		_capturePrimaryBtn.Pressed += () => TriggerCapturePrimary(quickSaveIfTransparent: false);
		capBtnRow.AddChild(_capturePrimaryBtn);

		_captureQuickBtn = new Button
		{
			Text = L.T("photo.quick_save"),
			Visible = false,
			TooltipText = L.T("photo.quick_save.tip")
		};
		_captureQuickBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_captureQuickBtn);
		_captureQuickBtn.Pressed += () => TriggerCapturePrimary(quickSaveIfTransparent: true);
		capBtnRow.AddChild(_captureQuickBtn);

		var openPhotosDirBtn = new Button
		{
			Text = L.T("photo.open_folder"),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			TooltipText = L.T("photo.open_folder.tip")
		};
		openPhotosDirBtn.AddThemeFontSizeOverride("font_size", 11);
		openPhotosDirBtn.Pressed += () =>
		{
			string dir = GetDefaultPhotosDirectory();
			Directory.CreateDirectory(dir);
			OS.ShellOpen(dir);
		};
		capVbox.AddChild(openPhotosDirBtn);

		var openExportTabBtn = new Button
		{
			Text = L.T("exp.quick.open_tab"),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		openExportTabBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(openExportTabBtn);
		openExportTabBtn.Pressed += () =>
		{
			_capturePopover.Visible = false;
			if (!_inspectorVisible) SetInspectorVisible(true);
			SelectTab(5);
		};
		capVbox.AddChild(openExportTabBtn);

		// Interactive Photo Preview & Canvas Crop Modal (for captures with skybox/background)
		_photoCropDialog = new PhotoCropDialog();
		_photoCropDialog.SaveAsRequested += croppedImg => PromptSaveCapturedImage(croppedImg, transparentBg: false);
		_photoCropDialog.QuickSaveRequested += croppedImg =>
		{
			string dir = GetDefaultPhotosDirectory();
			Directory.CreateDirectory(dir);
			string path = Path.Combine(dir, BuildDefaultPhotoFileName(transparent: false));
			SaveImageToPath(croppedImg, path, transparentBg: false);
		};
		_hudRoot.AddChild(_photoCropDialog);

		// Community Export Preview Modal (Glamour Card & Artist Turnaround Sheet)
		_communityPreviewDialog = new CommunityPreviewDialog();
		_communityPreviewDialog.SaveAsRequested += (img, prefix) => PromptSaveCommunityExportImage(img, prefix);
		_communityPreviewDialog.QuickSaveRequested += (img, prefix) => QuickSaveCommunityExportImage(img, prefix);
		_communityPreviewDialog.StatusMessage += msg => _statusLabel.Text = msg;
		_hudRoot.AddChild(_communityPreviewDialog);

		// Looks Wardrobe Modal (saved full looks with captured thumbnails)
		_wardrobeDialog = new WardrobeDrawerDialog();
		_wardrobeDialog.SaveNewLookRequested += name => _ = SaveCurrentLookToWardrobeAsync(name, overwritePath: null);
		_wardrobeDialog.UpdateLookRequested += (path, name) => _ = SaveCurrentLookToWardrobeAsync(name, overwritePath: path);
		_wardrobeDialog.LoadLookRequested += OnLoadLookFromWardrobe;
		_wardrobeDialog.DuplicateLookRequested += OnDuplicateWardrobeLook;
		_wardrobeDialog.DeleteLookRequested += OnDeleteWardrobeLook;
		_hudRoot.AddChild(_wardrobeDialog);

		// Save Photo PNG file dialog
		_savePhotoDialog = new FileDialog
		{
			Title = L.T("photo.save_dialog"),
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.SaveFile,
			Filters = ["*.png ; PNG (*.png)"],
			UseNativeDialog = true
		};
		_savePhotoDialog.FileSelected += path =>
		{
			if (_pendingSaveImage is not null)
			{
				SaveImageToPath(_pendingSaveImage, path, _pendingSaveTransparent);
				_pendingSaveImage = null;
			}
		};
		_hudRoot.AddChild(_savePhotoDialog);

		// Folder picker dialog
		_folderDialog = new FileDialog
		{
			Title = L.T("app.select_ffxiv_title"),
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.OpenDir,
			UseNativeDialog = true
		};
		_folderDialog.DirSelected += InitializeGameData;
		_hudRoot.AddChild(_folderDialog);

		// Character preset (.dat) file picker dialog (read-only)
		_presetFileDialog = new FileDialog
		{
			Title = L.T("char.presets.open_dialog"),
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.OpenFile,
			Filters = ["*.dat ; FFXIV Character Preset (*.dat)"],
			UseNativeDialog = true
		};
		_presetFileDialog.FileSelected += ImportPresetFromFile;
		_hudRoot.AddChild(_presetFileDialog);

		// Export official FFXIV Character Preset (.dat) dialog
		_savePresetFileDialog = new FileDialog
		{
			Title = L.T("char.presets.save_dialog"),
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.SaveFile,
			Filters = ["*.dat ; FFXIV Character Preset (*.dat)"],
			UseNativeDialog = true
		};
		_savePresetFileDialog.FileSelected += ExportPresetToFile;
		_hudRoot.AddChild(_savePresetFileDialog);

		SelectTab(_activeTabIndex);
	}

	private Button CreateRailButton(string text, string tooltip, int tabIndex)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(88, 54),
			TooltipText = tooltip,
			FocusMode = FocusModeEnum.Click
		};
		btn.AddThemeFontSizeOverride("font_size", 11);
		btn.Pressed += () =>
		{
			if (!_inspectorVisible)
				SetInspectorVisible(true);
			SelectTab(tabIndex);
		};
		return btn;
	}

	private void SelectTab(int index)
	{
		_activeTabIndex = Math.Clamp(index, 0, _tabPages.Length - 1);
		for (int i = 0; i < _tabPages.Length; i++)
			_tabPages[i].Visible = (i == _activeTabIndex);

		XivTheme.StyleRailButton(_railCharBtn, _activeTabIndex == 0 && _inspectorVisible);
		XivTheme.StyleRailButton(_railGearBtn, _activeTabIndex == 1 && _inspectorVisible);
		XivTheme.StyleRailButton(_railAnimBtn, _activeTabIndex == 2 && _inspectorVisible);
		XivTheme.StyleRailButton(_railPluginsBtn, _activeTabIndex == 3 && _inspectorVisible);
		XivTheme.StyleRailButton(_railStudioBtn, _activeTabIndex == 4 && _inspectorVisible);
		XivTheme.StyleRailButton(_railExportBtn, _activeTabIndex == 5 && _inspectorVisible);

		string tabTitle = _activeTabIndex switch
		{
			0 => L.T("tab.character.title"),
			1 => L.T("tab.glamour.title"),
			2 => L.T("tab.anim.title"),
			3 => L.T("tab.plugins.title"),
			4 => L.T("tab.studio.title"),
			_ => L.T("tab.export.title")
		};
		_drawerTitleLabel.Text = tabTitle;
		_breadcrumbLabel.Text = $"XIV CHAR VIEWER  /  {tabTitle}";
	}

	private void SetInspectorVisible(bool visible)
	{
		_inspectorVisible = visible;
		_inspectorDrawer.Visible = visible;
		_railToggleBtn.Text = visible ? L.T("rail.hide") : L.T("rail.show");

		XivTheme.StyleRailButton(_railCharBtn, _activeTabIndex == 0 && _inspectorVisible);
		XivTheme.StyleRailButton(_railGearBtn, _activeTabIndex == 1 && _inspectorVisible);
		XivTheme.StyleRailButton(_railAnimBtn, _activeTabIndex == 2 && _inspectorVisible);
		XivTheme.StyleRailButton(_railPluginsBtn, _activeTabIndex == 3 && _inspectorVisible);
		XivTheme.StyleRailButton(_railStudioBtn, _activeTabIndex == 4 && _inspectorVisible);
		XivTheme.StyleRailButton(_railExportBtn, _activeTabIndex == 5 && _inspectorVisible);

		// Center the character cleanly when the panel is hidden, or shift gently left when panel is open
		if (_camera is not null)
			_camera.FramingBiasX = visible ? 0.13f : 0.0f;
	}

	private void ToggleBorderlessFullscreen()
	{
		_isBorderlessFullscreen = !_isBorderlessFullscreen;
		if (_isBorderlessFullscreen)
		{
			// In Godot 4 on Windows, WindowMode.Fullscreen is Borderless Windowed Fullscreen (instant Alt-Tab!)
			DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
			_fullscreenBtn.Text = L.T("cam.windowed");
			XivTheme.StylePillActionButton(_fullscreenBtn, highlighted: true);
		}
		else
		{
			DisplayServer.WindowSetMode(DisplayServer.WindowMode.Maximized);
			_fullscreenBtn.Text = L.T("cam.fullscreen");
			XivTheme.StylePillActionButton(_fullscreenBtn, highlighted: false);
		}
	}

	private void ToggleCapturePopover()
	{
		_capturePopover.Visible = !_capturePopover.Visible;
		if (_capturePopover.Visible)
			UpdateCaptureResolutionPreview();
	}

	private void UpdateCaptureResolutionPreview()
	{
		if (_subViewport is null || _captureResLabel is null) return;
		var baseSize = _subViewport.Size;
		int scale = _captureHiResCheck.ButtonPressed ? 2 : 1;
		int w = Math.Min(baseSize.X * scale, 7680);
		int h = Math.Min(baseSize.Y * scale, 4320);
		bool transp = _captureTransparentCheck.ButtonPressed;

		_capturePrimaryBtn.Text = transp ? L.T("photo.export_png") : L.T("photo.preview_crop");
		_capturePrimaryBtn.TooltipText = transp ? L.T("photo.export_png.tip") : L.T("photo.preview_crop.tip");
		_captureQuickBtn.Visible = transp;

		_captureResLabel.Text = transp
			? L.F("photo.out_transparent", w, h)
			: L.F("photo.out_bg", w, h);
	}

	private static string GetDefaultPhotosDirectory() =>
		Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyPictures), "XivCharViewer");

	private string BuildDefaultPhotoFileName(bool transparent)
	{
		string modeTag = transparent ? "Personagem" : "Cena";
		return $"XivChar_{_state.Clan}_{modeTag}_{DateTime.Now:yyyyMMdd_HHmmss}.png";
	}

	private void TriggerCapturePrimary(bool quickSaveIfTransparent)
	{
		bool transparent = _captureTransparentCheck.ButtonPressed;
		bool doubleRes = _captureHiResCheck.ButtonPressed;
		_ = CaptureFlowAsync(transparent, doubleRes, quickSaveIfTransparent);
	}

	private void PromptSaveCapturedImage(Image img, bool transparentBg)
	{
		_pendingSaveImage = img;
		_pendingSaveTransparent = transparentBg;
		string dir = GetDefaultPhotosDirectory();
		Directory.CreateDirectory(dir);
		_savePhotoDialog.CurrentDir = dir;
		_savePhotoDialog.CurrentFile = BuildDefaultPhotoFileName(transparentBg);
		_savePhotoDialog.PopupCentered(new Vector2I(720, 480));
	}

	private void SaveImageToPath(Image img, string outputPath, bool transparentBg)
	{
		if (!outputPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
			outputPath += ".png";

		string? parentDir = Path.GetDirectoryName(outputPath);
		if (!string.IsNullOrEmpty(parentDir))
			Directory.CreateDirectory(parentDir);

		Error err = img.SavePng(outputPath);
		if (err == Error.Ok)
		{
			string bgLabel = transparentBg ? L.T("photo.bg_transparent") : L.T("photo.bg_skybox");
			_statusLabel.Text = L.F("photo.saved", img.GetWidth(), img.GetHeight(), bgLabel, Path.GetFileName(outputPath));
		}
		else
		{
			_statusLabel.Text = L.F("photo.save_error", err, outputPath);
		}
	}

	private async Task CaptureFlowAsync(bool transparentBg, bool doubleResolution, bool quickSaveIfTransparent)
	{
		var img = await RenderStudioImageAsync(transparentBg, doubleResolution);
		if (img is null)
			return;

		if (transparentBg)
		{
			// Tightly auto-crop transparent margins around the character (leaving clean soft padding for hair tips)
			int padding = doubleResolution ? 32 : 16;
			var cropped = AutoCropTransparentImage(img, padding);
			if (quickSaveIfTransparent)
			{
				string dir = GetDefaultPhotosDirectory();
				Directory.CreateDirectory(dir);
				string path = Path.Combine(dir, BuildDefaultPhotoFileName(transparent: true));
				SaveImageToPath(cropped, path, transparentBg: true);
			}
			else
			{
				PromptSaveCapturedImage(cropped, transparentBg: true);
			}
		}
		else
		{
			// Open interactive Preview & Canvas Crop modal before exporting with skybox!
			_photoCropDialog.OpenWithImage(img);
		}
	}

	private async Task<Image?> RenderStudioImageAsync(bool transparentBg, bool doubleResolution)
	{
		if (_isCapturing || _subViewport is null || _subContainer is null)
			return null;

		_isCapturing = true;
		_capturePopover.Visible = false;
		_captureBtn.Disabled = true;

		var origSize = _subViewport.Size;
		bool origStretch = _subContainer.Stretch;
		bool origTransparent = _subViewport.TransparentBg;
		bool origDomeVis = _backdropDome?.Visible ?? true;
		bool origFloorVis = _floorMesh?.Visible ?? true;
		bool origCustomBgVis = _customBackdropMesh?.Visible ?? false;
		bool origVignetteVis = _vignetteLayer?.Visible ?? false;
		bool origGizmoVis = _poseGizmo?.Visible ?? false;
		bool origFurnVis = _furnitureRig?.Visible ?? false;
		bool[] origMarkerVis = _gposeLights.Select(l => l.Marker.Visible).ToArray();
		var origBgMode = _studioEnv.BackgroundMode;
		var origBgColor = _studioEnv.BackgroundColor;

		try
		{
			// Never include 3D light gizmo markers or 3D bone gizmos in exported photos
			foreach (var rig in _gposeLights)
				rig.Marker.Visible = false;
			if (_poseGizmo is not null) _poseGizmo.Visible = false;

			int targetW = Math.Clamp(origSize.X * (doubleResolution ? 2 : 1), 64, 7680);
			int targetH = Math.Clamp(origSize.Y * (doubleResolution ? 2 : 1), 64, 4320);

			if (doubleResolution)
			{
				_subContainer.Stretch = false;
				_subViewport.Size = new Vector2I(targetW, targetH);
			}

			if (transparentBg)
			{
				_subViewport.TransparentBg = true;
				_studioEnv.BackgroundMode = global::Godot.Environment.BGMode.ClearColor;
				_studioEnv.BackgroundColor = new Color(0f, 0f, 0f, 0f);
				if (_backdropDome is not null) _backdropDome.Visible = false;
				if (_floorMesh is not null) _floorMesh.Visible = false;
				if (_customBackdropMesh is not null) _customBackdropMesh.Visible = false;
				if (_vignetteLayer is not null) _vignetteLayer.Visible = false;
				if (_furnitureRig is not null && !(_poseEmotePanel?.FurnitureSettings.IncludeInTransparentPhotos ?? false))
					_furnitureRig.SetCaptureHidden(true);
			}

			// Wait two full render passes so the resized / transparent viewport finishes drawing cleanly
			await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

			var img = _subViewport.GetTexture().GetImage();
			if (img is null)
				_statusLabel.Text = "Erro ao capturar imagem do viewport 3D.";
			return img;
		}
		catch (Exception ex)
		{
			_statusLabel.Text = $"Erro ao capturar foto: {ex.Message}";
			GD.PrintErr(ex);
			return null;
		}
		finally
		{
			_subViewport.TransparentBg = origTransparent;
			_studioEnv.BackgroundMode = origBgMode;
			_studioEnv.BackgroundColor = origBgColor;
			if (_backdropDome is not null) _backdropDome.Visible = origDomeVis;
			if (_floorMesh is not null) _floorMesh.Visible = origFloorVis;
			if (_customBackdropMesh is not null) _customBackdropMesh.Visible = origCustomBgVis;
			if (_vignetteLayer is not null) _vignetteLayer.Visible = origVignetteVis;
			if (_poseGizmo is not null) _poseGizmo.Visible = origGizmoVis;
			if (_furnitureRig is not null)
			{
				_furnitureRig.SetCaptureHidden(false);
				_furnitureRig.Visible = origFurnVis;
			}
			for (int i = 0; i < Math.Min(origMarkerVis.Length, _gposeLights.Length); i++)
				_gposeLights[i].Marker.Visible = origMarkerVis[i];
			if (doubleResolution)
			{
				_subViewport.Size = origSize;
				_subContainer.Stretch = origStretch;
			}
			_captureBtn.Disabled = false;
			_isCapturing = false;
		}
	}

	private static Image AutoCropTransparentImage(Image img, int paddingPx)
	{
		int w = img.GetWidth();
		int h = img.GetHeight();
		if (w <= 0 || h <= 0) return img;

		if (img.GetFormat() != Image.Format.Rgba8)
			img.Convert(Image.Format.Rgba8);

		byte[] data = img.GetData();
		int minX = w, minY = h, maxX = -1, maxY = -1;
		const byte alphaThreshold = 6;

		for (int y = 0; y < h; y++)
		{
			int rowOff = y * w * 4;
			for (int x = 0; x < w; x++)
			{
				if (data[rowOff + x * 4 + 3] > alphaThreshold)
				{
					if (x < minX) minX = x;
					if (x > maxX) maxX = x;
					if (y < minY) minY = y;
					if (y > maxY) maxY = y;
				}
			}
		}

		if (maxX < minX || maxY < minY)
			return img;

		int x0 = Math.Max(0, minX - paddingPx);
		int y0 = Math.Max(0, minY - paddingPx);
		int x1 = Math.Min(w - 1, maxX + paddingPx);
		int y1 = Math.Min(h - 1, maxY + paddingPx);
		return img.GetRegion(new Rect2I(x0, y0, x1 - x0 + 1, y1 - y0 + 1));
	}

	private void ToggleStudioGrid()
	{
		_showStudioGrid = !_showStudioGrid;
		_backdropMat?.SetShaderParameter("show_grid", _showStudioGrid);
		_floorMat?.SetShaderParameter("show_grid", _showStudioGrid);
		XivTheme.StylePillActionButton(_gridToggleBtn, highlighted: _showStudioGrid);
	}

	private void ApplyStudioSkybox(int mode)
	{
		_skyMode = Math.Clamp(mode, 0, 9);
		bool isChroma = _skyMode is 8 or 9;

		_backdropMat?.SetShaderParameter("sky_mode", _skyMode);
		_backdropMat?.SetShaderParameter("show_grid", _showStudioGrid && !isChroma);
		_floorMat?.SetShaderParameter("sky_mode", _skyMode);
		_floorMat?.SetShaderParameter("show_grid", _showStudioGrid && !isChroma);

		bool hasCustomBg = _customBackdropTex is not null;
		if (_backdropDome is not null)
			_backdropDome.Visible = !hasCustomBg;
		if (_floorMesh is not null)
			_floorMesh.Visible = hasCustomBg ? _studioBackdropSettings.ShowFloorWithImage : !isChroma;

		_gridToggleBtn.Disabled = isChroma;
		XivTheme.StylePillActionButton(_gridToggleBtn, highlighted: _showStudioGrid && !isChroma);

		if (_skyMat is null || _studioEnv is null || _keyLight is null || _fillLight is null || _rimLight is null)
			return;

		// Synchronize IBL reflections, ambient energy, and 3-point lighting to each skybox
		switch (_skyMode)
		{
			case 0: // Estúdio Claro (Cool Grey)
				SetLighting(
					skyTop: new(0.68f, 0.71f, 0.75f), skyHor: new(0.78f, 0.80f, 0.83f), gndHor: new(0.32f, 0.34f, 0.38f),
					skyEnergy: 0.55f, ambEnergy: 0.26f,
					keyCol: new(1.0f, 0.98f, 0.95f), keyE: 0.96f, keyRot: new(-30f, 28f, 0f),
					fillCol: new(0.80f, 0.87f, 1.0f), fillE: 0.24f, fillRot: new(-14f, -44f, 0f),
					rimCol: new(0.92f, 0.96f, 1.0f), rimE: 0.42f, rimRot: new(-22f, 150f, 0f));
				break;

			case 1: // Estúdio Escuro (Charcoal)
				SetLighting(
					skyTop: new(0.26f, 0.30f, 0.38f), skyHor: new(0.40f, 0.44f, 0.50f), gndHor: new(0.16f, 0.18f, 0.22f),
					skyEnergy: 0.48f, ambEnergy: 0.24f,
					keyCol: new(1.0f, 0.98f, 0.96f), keyE: 0.98f, keyRot: new(-28f, 26f, 0f),
					fillCol: new(0.76f, 0.85f, 1.0f), fillE: 0.22f, fillRot: new(-14f, -44f, 0f),
					rimCol: new(0.88f, 0.94f, 1.0f), rimE: 0.52f, rimRot: new(-20f, 152f, 0f));
				break;

			case 2: // Etéreo (Criador de Personagem FFXIV — Nebulosa Azul)
				SetLighting(
					skyTop: new(0.22f, 0.38f, 0.72f), skyHor: new(0.36f, 0.54f, 0.85f), gndHor: new(0.14f, 0.20f, 0.36f),
					skyEnergy: 0.52f, ambEnergy: 0.28f,
					keyCol: new(0.97f, 0.98f, 1.0f), keyE: 0.94f, keyRot: new(-24f, 20f, 0f),
					fillCol: new(0.68f, 0.82f, 1.0f), fillE: 0.30f, fillRot: new(-12f, -42f, 0f),
					rimCol: new(0.55f, 0.82f, 1.0f), rimE: 0.58f, rimRot: new(-18f, 156f, 0f));
				break;

			case 3: // Pôr do Sol (Costa del Sol — Golden Hour)
				SetLighting(
					skyTop: new(0.32f, 0.28f, 0.52f), skyHor: new(0.95f, 0.62f, 0.38f), gndHor: new(0.28f, 0.20f, 0.20f),
					skyEnergy: 0.58f, ambEnergy: 0.26f,
					keyCol: new(1.0f, 0.82f, 0.60f), keyE: 1.08f, keyRot: new(-18f, 42f, 0f),
					fillCol: new(0.72f, 0.66f, 0.92f), fillE: 0.26f, fillRot: new(-16f, -52f, 0f),
					rimCol: new(1.0f, 0.68f, 0.35f), rimE: 0.65f, rimRot: new(-14f, 148f, 0f));
				break;

			case 4: // Luar (Ishgard — Noite Fria)
				SetLighting(
					skyTop: new(0.16f, 0.26f, 0.44f), skyHor: new(0.36f, 0.52f, 0.72f), gndHor: new(0.12f, 0.16f, 0.24f),
					skyEnergy: 0.46f, ambEnergy: 0.24f,
					keyCol: new(0.84f, 0.92f, 1.0f), keyE: 0.90f, keyRot: new(-28f, -24f, 0f),
					fillCol: new(0.52f, 0.68f, 0.92f), fillE: 0.24f, fillRot: new(-14f, 46f, 0f),
					rimCol: new(0.75f, 0.90f, 1.0f), rimE: 0.68f, rimRot: new(-24f, -152f, 0f));
				break;

			case 5: // Céu Pastel (Elpis — Sonho)
				SetLighting(
					skyTop: new(0.62f, 0.76f, 0.95f), skyHor: new(0.94f, 0.84f, 0.88f), gndHor: new(0.66f, 0.60f, 0.68f),
					skyEnergy: 0.62f, ambEnergy: 0.34f,
					keyCol: new(1.0f, 0.96f, 0.94f), keyE: 0.88f, keyRot: new(-26f, 24f, 0f),
					fillCol: new(0.88f, 0.82f, 1.0f), fillE: 0.32f, fillRot: new(-14f, -40f, 0f),
					rimCol: new(1.0f, 0.92f, 0.96f), rimE: 0.46f, rimRot: new(-20f, 152f, 0f));
				break;

			case 6: // Preto Infinito (Spotlight Dramático)
				SetLighting(
					skyTop: new(0.14f, 0.16f, 0.20f), skyHor: new(0.18f, 0.20f, 0.24f), gndHor: new(0.06f, 0.07f, 0.09f),
					skyEnergy: 0.34f, ambEnergy: 0.16f,
					keyCol: new(1.0f, 0.97f, 0.93f), keyE: 1.18f, keyRot: new(-36f, 32f, 0f),
					fillCol: new(0.70f, 0.78f, 0.95f), fillE: 0.14f, fillRot: new(-14f, -48f, 0f),
					rimCol: new(0.95f, 0.97f, 1.0f), rimE: 0.72f, rimRot: new(-18f, 156f, 0f));
				break;

			case 7: // Estúdio Quente (Bege / Creme)
				SetLighting(
					skyTop: new(0.84f, 0.78f, 0.70f), skyHor: new(0.88f, 0.82f, 0.74f), gndHor: new(0.42f, 0.36f, 0.30f),
					skyEnergy: 0.56f, ambEnergy: 0.28f,
					keyCol: new(1.0f, 0.95f, 0.88f), keyE: 0.96f, keyRot: new(-28f, 26f, 0f),
					fillCol: new(0.94f, 0.88f, 0.82f), fillE: 0.26f, fillRot: new(-14f, -42f, 0f),
					rimCol: new(1.0f, 0.94f, 0.86f), rimE: 0.40f, rimRot: new(-20f, 150f, 0f));
				break;

			case 8: // Chroma Key (Verde)
			case 9: // Chroma Key (Branco Puro)
				SetLighting(
					skyTop: new(0.76f, 0.78f, 0.80f), skyHor: new(0.82f, 0.84f, 0.86f), gndHor: new(0.48f, 0.50f, 0.52f),
					skyEnergy: 0.54f, ambEnergy: 0.30f,
					keyCol: new(1.0f, 0.99f, 0.98f), keyE: 0.94f, keyRot: new(-26f, 24f, 0f),
					fillCol: new(0.92f, 0.95f, 1.0f), fillE: 0.30f, fillRot: new(-14f, -40f, 0f),
					rimCol: new(0.96f, 0.98f, 1.0f), rimE: 0.36f, rimRot: new(-20f, 154f, 0f));
				break;
		}
	}

	private void SetLighting(
		Color skyTop, Color skyHor, Color gndHor, float skyEnergy, float ambEnergy,
		Color keyCol, float keyE, Vector3 keyRot,
		Color fillCol, float fillE, Vector3 fillRot,
		Color rimCol, float rimE, Vector3 rimRot)
	{
		_skyboxBaseAmbientEnergy = ambEnergy;
		if (_skyMat is not null)
		{
			_skyMat.SkyTopColor = skyTop;
			_skyMat.SkyHorizonColor = skyHor;
			_skyMat.GroundHorizonColor = gndHor;
			_skyMat.SkyEnergyMultiplier = skyEnergy;
		}
		if (_studioEnv is not null)
		{
			_studioEnv.AmbientLightEnergy = _studioLightingSettings.UseCustomLights
				? ambEnergy * _studioLightingSettings.AmbientMultiplier
				: ambEnergy;
		}

		if (_keyLight is not null)
		{
			_keyLight.LightColor = keyCol;
			_keyLight.LightEnergy = keyE;
			_keyLight.RotationDegrees = keyRot;
		}
		if (_fillLight is not null)
		{
			_fillLight.LightColor = fillCol;
			_fillLight.LightEnergy = fillE;
			_fillLight.RotationDegrees = fillRot;
		}
		if (_rimLight is not null)
		{
			_rimLight.LightColor = rimCol;
			_rimLight.LightEnergy = rimE;
			_rimLight.RotationDegrees = rimRot;
		}
	}

	private Control BuildCharacterTabPage()
	{
		var charScroll = new ScrollContainer
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			FollowFocus = true
		};

		var charPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		charPad.AddThemeConstantOverride("margin_right", 6);
		charPad.AddThemeConstantOverride("margin_top", 2);
		charPad.AddThemeConstantOverride("margin_bottom", 8);
		charScroll.AddChild(charPad);

		var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		vbox.AddThemeConstantOverride("separation", 10);
		charPad.AddChild(vbox);

		// === OFFICIAL FFXIV CHARACTER PRESET IMPORTER (FFXIV_CHARA_XX.dat, Read-Only) ===
		var presetCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		presetCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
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
		vbox.AddChild(presetCard);

		var presetVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		presetVbox.AddThemeConstantOverride("separation", 6);
		presetCard.AddChild(presetVbox);

		var presetTitle = new Label
		{
			Text = L.T("char.presets.title"),
			Modulate = XivTheme.TextGold
		};
		presetTitle.AddThemeFontSizeOverride("font_size", 12);
		presetVbox.AddChild(presetTitle);

		_presetInfoLabel = new Label
		{
			Text = L.T("char.presets.searching"),
			Modulate = XivTheme.TextMuted,
			ClipText = true,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
		};
		_presetInfoLabel.AddThemeFontSizeOverride("font_size", 10);
		presetVbox.AddChild(_presetInfoLabel);

		_presetOption = new OptionButton
		{
			ClipText = true,
			FitToLongestItem = false,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		presetVbox.AddChild(_presetOption);

		var presetBtnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		presetBtnRow.AddThemeConstantOverride("separation", 6);
		presetVbox.AddChild(presetBtnRow);

		_importPresetBtn = new Button
		{
			Text = L.T("char.presets.import"),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			TooltipText = L.T("char.presets.import.tip")
		};
		_importPresetBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_importPresetBtn, highlighted: true);
		_importPresetBtn.Pressed += OnImportSelectedPreset;
		presetBtnRow.AddChild(_importPresetBtn);

		var refreshPresetBtn = new Button
		{
			Text = "↻",
			CustomMinimumSize = new Vector2(32, 0),
			TooltipText = L.T("char.presets.refresh.tip")
		};
		refreshPresetBtn.AddThemeFontSizeOverride("font_size", 12);
		XivTheme.StylePillActionButton(refreshPresetBtn);
		refreshPresetBtn.Pressed += RefreshPresetList;
		presetBtnRow.AddChild(refreshPresetBtn);

		var browsePresetBtn = new Button
		{
			Text = L.T("char.presets.open_dat"),
			TooltipText = L.T("char.presets.open_dat.tip")
		};
		browsePresetBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(browsePresetBtn);
		browsePresetBtn.Pressed += () =>
		{
			if (!string.IsNullOrEmpty(_presetFolder) && Directory.Exists(_presetFolder))
				_presetFileDialog.CurrentDir = _presetFolder;
			_presetFileDialog.PopupCentered(new Vector2I(720, 480));
		};
		presetBtnRow.AddChild(browsePresetBtn);

		var exportPresetBtn = new Button
		{
			Text = L.T("char.presets.export_dat"),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			TooltipText = L.T("char.presets.export_dat.tip")
		};
		exportPresetBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(exportPresetBtn);
		exportPresetBtn.Pressed += () =>
		{
			if (!string.IsNullOrEmpty(_presetFolder) && Directory.Exists(_presetFolder))
				_savePresetFileDialog.CurrentDir = _presetFolder;
			_savePresetFileDialog.CurrentFile = "FFXIV_CHARA_40.dat";
			_savePresetFileDialog.PopupCentered(new Vector2I(720, 480));
		};
		presetVbox.AddChild(exportPresetBtn);

		vbox.AddChild(MakeSectionLabel(L.T("char.sec.race_body")));
		_clanOption = new OptionButton { ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		foreach (XivClan clan in Enum.GetValues<XivClan>())
			_clanOption.AddItem(FormatClanName(clan), (int)clan);
		_clanOption.Select(_clanOption.GetItemIndex((int)_state.Clan));
		_clanOption.ItemSelected += OnClanOrGenderChanged;
		vbox.AddChild(_clanOption);

		_genderOption = new OptionButton { ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_genderOption.AddItem(L.T("char.gender.male"), (int)XivGender.Male);
		_genderOption.AddItem(L.T("char.gender.female"), (int)XivGender.Female);
		_genderOption.Select(_genderOption.GetItemIndex((int)_state.Gender));
		_genderOption.ItemSelected += OnClanOrGenderChanged;
		vbox.AddChild(_genderOption);

		// Live Body Proportions (Height, Bust, Tail/Ear Length)
		(_heightSlider, _heightValLbl) = AddBodySliderRow(vbox, L.T("char.slider.height"), _state.Height, v =>
		{
			_state.Height = v;
			ApplyLiveBodyProportions();
		});

		(_bustRow, _bustSlider, _bustValLbl) = AddRemovableBodySliderRow(vbox, L.T("char.slider.bust"), _state.BustSize, v =>
		{
			_state.BustSize = v;
			ApplyLiveBodyProportions();
		});

		(_tailLenRow, _tailLenTitleLbl, _tailLenSlider, _tailLenValLbl) = AddNamedBodySliderRow(vbox, L.T("char.slider.tail"), _state.TailOrEarLength, v =>
		{
			_state.TailOrEarLength = v;
			ApplyLiveBodyProportions();
		});

		vbox.AddChild(new HSeparator());
		vbox.AddChild(MakeSectionLabel(L.T("char.sec.face")));

		_faceGrid = new IconGridSelector(L.T("char.face"), columns: 4, tileSize: 66, maxHeight: 112);
		_faceGrid.OptionSelected += id =>
		{
			if (_suppressEvents) return;
			_state.FaceId = id;
			RefreshFacialFeatureButtons();
			RebuildCharacter();
		};
		vbox.AddChild(_faceGrid);

		// Compact 2-column grid for all 6 official Face Morph Targets (Shape Keys!)
		var shapeGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		shapeGrid.AddThemeConstantOverride("h_separation", 8);
		shapeGrid.AddThemeConstantOverride("v_separation", 6);
		vbox.AddChild(shapeGrid);

		_jawOption = AddFaceShapeSelector(shapeGrid, L.T("char.shape.jaw"), idx => { _state.Jaw = idx; RebuildCharacter(); });
		_eyeShapeOption = AddFaceShapeSelector(shapeGrid, L.T("char.shape.eye"), idx => { _state.EyeShape = idx; RebuildCharacter(); });
		_irisSizeOption = AddFaceShapeSelector(shapeGrid, L.T("char.shape.iris"), idx => { _state.IrisSize = idx; RebuildCharacter(); });
		_eyebrowsOption = AddFaceShapeSelector(shapeGrid, L.T("char.shape.eyebrows"), idx => { _state.Eyebrows = idx; RebuildCharacter(); });
		_noseOption = AddFaceShapeSelector(shapeGrid, L.T("char.shape.nose"), idx => { _state.Nose = idx; RebuildCharacter(); });
		_mouthOption = AddFaceShapeSelector(shapeGrid, L.T("char.shape.mouth"), idx => { _state.Mouth = idx; RebuildCharacter(); });

		_irisSizeOption.AddItem(L.T("char.iris.large"), 0);
		_irisSizeOption.AddItem(L.T("char.iris.small"), 1);

		// 7 Official Toggleable Facial Features / Tattoos (atr_fv_a..atr_fv_g)
		var ffTitle = new Label
		{
			Text = L.T("char.features.title"),
			Modulate = XivTheme.TextMuted,
			ClipText = true
		};
		ffTitle.AddThemeFontSizeOverride("font_size", 11);
		vbox.AddChild(ffTitle);

		_facialFeatureRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_facialFeatureRow.AddThemeConstantOverride("separation", 4);
		vbox.AddChild(_facialFeatureRow);

		vbox.AddChild(new HSeparator());
		vbox.AddChild(MakeSectionLabel(L.T("char.sec.hair_tail")));

		_hairGrid = new IconGridSelector(L.T("char.hair"), columns: 4, tileSize: 66, maxHeight: 280, useOptionIdAsNumber: true);
		_unlockableHairCheck = new CheckBox
		{
			Text = L.T("char.hair.unlockable"),
			ButtonPressed = _includeUnlockableHairs,
			ClipText = true
		};
		_unlockableHairCheck.Toggled += pressed =>
		{
			_includeUnlockableHairs = pressed;
			ApplyHairFilter();
		};
		_hairGrid.AddDrawerHeaderControl(_unlockableHairCheck);
		_hairGrid.OptionSelected += id =>
		{
			if (_suppressEvents) return;
			_state.HairId = id;
			RebuildCharacter();
		};
		vbox.AddChild(_hairGrid);

		_tailGrid = new IconGridSelector(L.T("char.tail_or_ears"), columns: 4, tileSize: 66, maxHeight: 205);
		_tailGrid.OptionSelected += id =>
		{
			if (_suppressEvents) return;
			_state.TailOrEarId = id;
			RebuildCharacter();
		};
		vbox.AddChild(_tailGrid);

		vbox.AddChild(new HSeparator());
		vbox.AddChild(MakeSectionLabel(L.T("char.sec.colors")));

		_skinPalette = new PalettePickerControl(L.T("char.color.skin"));
		_skinPalette.ColorSelected += (idx, color) =>
		{
			_state.SkinColorIndex = idx;
			_state.SkinColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_skinPalette);

		_hairPalette = new PalettePickerControl(L.T("char.color.hair"));
		_hairPalette.ColorSelected += (idx, color) =>
		{
			_state.HairColorIndex = idx;
			_state.HairColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_hairPalette);

		_highlightsCheck = new CheckBox
		{
			Text = L.T("char.color.highlights_toggle"),
			ButtonPressed = _state.EnableHairHighlights,
			ClipText = true,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_highlightsCheck.Toggled += pressed =>
		{
			_state.EnableHairHighlights = pressed;
			_highlightPalette.Visible = pressed;
			RebuildCharacter();
		};
		vbox.AddChild(_highlightsCheck);

		_highlightPalette = new PalettePickerControl(L.T("char.color.highlights"))
		{
			Visible = _state.EnableHairHighlights
		};
		_highlightPalette.ColorSelected += (idx, color) =>
		{
			_state.HairHighlightColorIndex = idx;
			_state.HairHighlightColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_highlightPalette);

		_eyePalette = new PalettePickerControl(L.T("char.color.eye_left"));
		_eyePalette.ColorSelected += (idx, color) =>
		{
			_state.EyeColorIndex = idx;
			_state.EyeColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_eyePalette);

		_oddEyesCheck = new CheckBox
		{
			Text = L.T("char.color.odd_eyes"),
			ButtonPressed = _state.EnableOddEyes,
			ClipText = true,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_oddEyesCheck.Toggled += pressed =>
		{
			_state.EnableOddEyes = pressed;
			_eyeRightPalette.Visible = pressed;
			RebuildCharacter();
		};
		vbox.AddChild(_oddEyesCheck);

		_eyeRightPalette = new PalettePickerControl(L.T("char.color.eye_right"))
		{
			Visible = _state.EnableOddEyes
		};
		_eyeRightPalette.ColorSelected += (idx, color) =>
		{
			_state.EyeRightColorIndex = idx;
			_state.EyeRightColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_eyeRightPalette);

		// Lip Color (None / Light / Dark + 96 official colors)
		var lipRow = new HBoxContainer();
		lipRow.AddThemeConstantOverride("separation", 8);
		var lipLbl = new Label { Text = L.T("char.lip.label"), Modulate = XivTheme.TextMuted, CustomMinimumSize = new Vector2(58, 0) };
		lipLbl.AddThemeFontSizeOverride("font_size", 12);
		_lipModeOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, FitToLongestItem = false };
		_lipModeOption.AddItem(L.T("char.lip.none"), 0);
		_lipModeOption.AddItem(L.T("char.lip.light"), 1);
		_lipModeOption.AddItem(L.T("char.lip.dark"), 2);
		_lipModeOption.Select(_state.LipMode);
		_lipModeOption.ItemSelected += idx =>
		{
			if (_suppressEvents) return;
			_state.LipMode = (int)idx;
			_lipPalette.Visible = _state.LipMode > 0;
			if (_palettes is not null && _state.LipMode > 0)
			{
				_lipPalette.SetPalette(_palettes.GetLipPalette(dark: _state.LipMode == 2), _state.LipColorIndex);
				_state.LipColor = _lipPalette.SelectedColor;
			}
			RebuildCharacter();
		};
		lipRow.AddChild(lipLbl);
		lipRow.AddChild(_lipModeOption);
		vbox.AddChild(lipRow);

		_lipPalette = new PalettePickerControl(L.T("char.lip.color"))
		{
			Visible = _state.LipMode > 0
		};
		_lipPalette.ColorSelected += (idx, color) =>
		{
			_state.LipColorIndex = idx;
			_state.LipColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_lipPalette);

		_tattooPalette = new PalettePickerControl(L.T("char.color.tattoo"));
		_tattooPalette.ColorSelected += (idx, color) =>
		{
			_state.TattooColorIndex = idx;
			_state.TattooColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_tattooPalette);

		// Face Paint / Makeup (official decals + flip + intensity + 96 official colors)
		_facePaintGrid = new IconGridSelector(L.T("char.facepaint"), columns: 4, tileSize: 66, maxHeight: 220);
		_facePaintGrid.OptionSelected += id =>
		{
			if (_suppressEvents) return;
			_state.FacePaintId = id;
			bool hasFp = id > 0;
			_flipFacePaintCheck.Visible = hasFp;
			_facePaintModeOption.Visible = hasFp;
			_facePaintPalette.Visible = hasFp;
			RebuildCharacter();
		};
		vbox.AddChild(_facePaintGrid);

		_flipFacePaintCheck = new CheckBox
		{
			Text = L.T("char.facepaint.flip"),
			ButtonPressed = _state.FlipFacePaint,
			Visible = _state.FacePaintId > 0,
			ClipText = true,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_flipFacePaintCheck.Toggled += on =>
		{
			_state.FlipFacePaint = on;
			RebuildCharacter();
		};
		vbox.AddChild(_flipFacePaintCheck);

		_facePaintModeOption = new OptionButton
		{
			ClipText = true,
			FitToLongestItem = false,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			Visible = _state.FacePaintId > 0
		};
		_facePaintModeOption.AddItem(L.T("char.facepaint.light"), 1);
		_facePaintModeOption.AddItem(L.T("char.facepaint.dark"), 2);
		_facePaintModeOption.Select(_state.FacePaintMode == 1 ? 0 : 1);
		_facePaintModeOption.ItemSelected += idx =>
		{
			if (_suppressEvents) return;
			_state.FacePaintMode = (int)_facePaintModeOption.GetItemId((int)idx);
			if (_palettes is not null)
			{
				_facePaintPalette.SetPalette(_palettes.GetFacePaintPalette(dark: _state.FacePaintMode == 2), _state.FacePaintColorIndex);
				_state.FacePaintColor = _facePaintPalette.SelectedColor;
			}
			RebuildCharacter();
		};
		vbox.AddChild(_facePaintModeOption);

		_facePaintPalette = new PalettePickerControl(L.T("char.facepaint.color"))
		{
			Visible = _state.FacePaintId > 0
		};
		_facePaintPalette.ColorSelected += (idx, color) =>
		{
			_state.FacePaintColorIndex = idx;
			_state.FacePaintColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_facePaintPalette);

		return charScroll;
	}

	private Control BuildGlamourTabPage()
	{
		var glamourScroll = new ScrollContainer
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			FollowFocus = true
		};

		var glamourPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		glamourPad.AddThemeConstantOverride("margin_right", 6);
		glamourPad.AddThemeConstantOverride("margin_top", 2);
		glamourPad.AddThemeConstantOverride("margin_bottom", 8);
		glamourScroll.AddChild(glamourPad);

		_glamourPanel = new GlamourPanel { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_glamourPanel.GlamourChanged += () => RebuildCharacter();
		_glamourPanel.WeaponsSheathedToggled += OnWeaponsSheathedToggled;
		_glamourPanel.VisorToggled += OnVisorToggled;
		glamourPad.AddChild(_glamourPanel);

		return glamourScroll;
	}

	private Control BuildPluginsTabPage()
	{
		var pluginsScroll = new ScrollContainer
		{
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			FollowFocus = true
		};
		var pad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		pad.AddThemeConstantOverride("margin_left", 2);
		pad.AddThemeConstantOverride("margin_right", 8);
		pad.AddThemeConstantOverride("margin_top", 4);
		pad.AddThemeConstantOverride("margin_bottom", 8);
		pluginsScroll.AddChild(pad);

		_pluginsPanel = new PluginsPanel { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_pluginsPanel.GlamourerDesignApplied += OnGlamourerDesignApplied;
		_pluginsPanel.PenumbraVfsChanged += OnPenumbraVfsChanged;
		_pluginsPanel.EquipItemRequested += OnPluginEquipItemRequested;
		_pluginsPanel.ApplyHairRequested += OnPluginApplyHairRequested;
		_pluginsPanel.StatusMessage += msg => _statusLabel.Text = msg;
		pad.AddChild(_pluginsPanel);

		return pluginsScroll;
	}

	private Control BuildAnimationTabPage()
	{
		var poseScroll = new ScrollContainer
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			FollowFocus = true
		};

		var posePad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		posePad.AddThemeConstantOverride("margin_right", 6);
		posePad.AddThemeConstantOverride("margin_top", 2);
		posePad.AddThemeConstantOverride("margin_bottom", 8);
		poseScroll.AddChild(posePad);

		_poseEmotePanel = new PoseEmotePanel { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_poseEmotePanel.EnsureWeaponDrawnRequested += OnEnsureWeaponDrawnRequested;
		_poseEmotePanel.WeaponSheathedToggleRequested += OnWeaponSheathedFromPosePanel;
		_poseEmotePanel.EmotePropsRequested += OnEmotePropsRequested;
		_poseEmotePanel.FurnitureChanged += OnStudioFurnitureChanged;
		_poseEmotePanel.GizmoEnabledChanged += enabled => _poseGizmo?.SetGizmoEnabled(enabled);
		_poseEmotePanel.SelectedBoneChanged += bone => _poseGizmo?.SetSelectedBone(bone);
		posePad.AddChild(_poseEmotePanel);

		return poseScroll;
	}

	private Control BuildStudioTabPage()
	{
		var studioScroll = new ScrollContainer
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			FollowFocus = true
		};

		var studioPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		studioPad.AddThemeConstantOverride("margin_right", 6);
		studioPad.AddThemeConstantOverride("margin_top", 2);
		studioPad.AddThemeConstantOverride("margin_bottom", 8);
		studioScroll.AddChild(studioPad);

		_studioPanel = new StudioGposePanel { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_studioPanel.LookAtModeChanged += OnLookAtModeChanged;
		_studioPanel.LookAtTargetChanged += OnLookAtTargetChanged;
		_studioPanel.LookAtFrozenChanged += OnLookAtFrozenChanged;
		_studioPanel.CameraSettingsChanged += ApplyStudioCameraSettings;
		_studioPanel.ResetCameraOpticsRequested += OnResetStudioCameraOptics;
		_studioPanel.LightingSettingsChanged += ApplyStudioLightingSettings;
		_studioPanel.PlaceLightAtCameraRequested += OnPlaceLightAtCamera;
		_studioPanel.PostProcessSettingsChanged += ApplyStudioPostProcessSettings;
		_studioPanel.BackdropImageSelected += LoadCustomBackdropImage;
		_studioPanel.BackdropImageCleared += ClearCustomBackdropImage;
		_studioPanel.BackdropSettingsChanged += ApplyCustomBackdropSettings;
		_studioPanel.SavePresetRequested += OnSaveStudioPreset;
		_studioPanel.LoadPresetRequested += OnLoadStudioPreset;
		_studioPanel.DeletePresetRequested += OnDeleteStudioPreset;
		studioPad.AddChild(_studioPanel);

		return studioScroll;
	}

	private void CycleQuickLookAt()
	{
		if (_poseController is null) return;
		var next = _poseController.LookAtMode switch
		{
			LookAtMode.Off => LookAtMode.EyesOnly,
			LookAtMode.EyesOnly => LookAtMode.EyesAndHead,
			_ => LookAtMode.Off
		};
		OnLookAtModeChanged(next);
		_studioPanel?.SyncLookAtUi(next, _poseController.LookAtTarget, _poseController.LookAtFrozen);
	}

	private void OnLookAtModeChanged(LookAtMode mode)
	{
		_poseController?.SetLookAtMode(mode);
		UpdateLookAtQuickButton(mode, _poseController?.LookAtFrozen ?? false);
	}

	private void OnLookAtTargetChanged(LookAtTarget target)
	{
		_poseController?.SetLookAtTarget(target);
	}

	private void OnLookAtFrozenChanged(bool frozen)
	{
		if (_poseController is null) return;
		_poseController.SetLookAtFrozen(frozen);
		UpdateLookAtQuickButton(_poseController.LookAtMode, _poseController.LookAtFrozen);
	}

	private void ToggleLookAtFreezeShortcut()
	{
		if (_poseController is null) return;
		if (_poseController.LookAtMode == LookAtMode.Off)
		{
			// Conveniently enable Eyes Only tracking and freeze if user presses F while Look-At was Off
			_poseController.SetLookAtMode(LookAtMode.EyesOnly);
			_poseController.SetLookAtFrozen(true);
		}
		else
		{
			_poseController.SetLookAtFrozen(!_poseController.LookAtFrozen);
		}

		bool frozen = _poseController.LookAtFrozen;
		UpdateLookAtQuickButton(_poseController.LookAtMode, frozen);
		_studioPanel?.SyncLookAtUi(_poseController.LookAtMode, _poseController.LookAtTarget, frozen);
		_statusLabel.Text = L.T(frozen ? "studio.lookat.frozen_on" : "studio.lookat.frozen_off");
	}

	private void UpdateLookAtQuickButton(LookAtMode mode, bool frozen = false)
	{
		if (_lookAtQuickBtn is null || !IsInstanceValid(_lookAtQuickBtn))
			return;
		string suffix = mode switch
		{
			LookAtMode.EyesOnly => frozen ? " • ◉🔒" : " • ◉",
			LookAtMode.EyesAndHead => frozen ? " • ◎🔒" : " • ◎",
			_ => ""
		};
		_lookAtQuickBtn.Text = L.T("cam.lookat") + suffix;
		XivTheme.StylePillActionButton(_lookAtQuickBtn, highlighted: mode != LookAtMode.Off);
	}

	private void ApplyStudioCameraSettings(StudioCameraSettings cam)
	{
		if (_camera is null) return;
		_camera.SetFieldOfView(cam.Fov);
		_camera.SetRollDegrees(cam.RollDegrees);
		_camera.ApplyDofSettings(cam.DofEnabled, cam.DofAutoFocus, cam.DofFocusDistance, cam.DofTransition, cam.DofBlurAmount);
	}

	private void OnResetStudioCameraOptics()
	{
		_camera?.ResetCameraOptics();
		SyncStudioUiFromState();
	}

	private void LoadCustomBackdropImage(string path)
	{
		try
		{
			var img = Image.LoadFromFile(path);
			if (img is null || img.IsEmpty())
			{
				_statusLabel.Text = L.F("studio.bg.load_err", Path.GetFileName(path));
				return;
			}

			_customBackdropTex = ImageTexture.CreateFromImage(img);
			_studioBackdropSettings.ImagePath = path;
			_customBackdropInfo = L.F("studio.bg.loaded", Path.GetFileName(path), img.GetWidth(), img.GetHeight());

			if (_customBackdropMat is not null)
			{
				_customBackdropMat.SetShaderParameter("backdrop_tex", _customBackdropTex);
				_customBackdropMat.SetShaderParameter("has_tex", true);
				_customBackdropMat.SetShaderParameter("tex_aspect", img.GetWidth() / (float)Math.Max(1, img.GetHeight()));
			}
			if (_customBackdropMesh is not null)
				_customBackdropMesh.Visible = true;
			if (_backdropDome is not null)
				_backdropDome.Visible = false;
			if (_floorMesh is not null)
				_floorMesh.Visible = _studioBackdropSettings.ShowFloorWithImage;

			ApplyCustomBackdropSettings(_studioBackdropSettings);
			_studioPanel?.SetBackdropStatus(_customBackdropInfo, hasImage: true);
			_statusLabel.Text = _customBackdropInfo;
		}
		catch (Exception ex)
		{
			_statusLabel.Text = L.F("studio.bg.load_err", ex.Message);
		}
	}

	private void ClearCustomBackdropImage()
	{
		_customBackdropTex = null;
		_customBackdropInfo = null;
		_studioBackdropSettings.ImagePath = null;
		if (_customBackdropMat is not null)
			_customBackdropMat.SetShaderParameter("has_tex", false);
		if (_customBackdropMesh is not null)
			_customBackdropMesh.Visible = false;
		if (_backdropDome is not null)
			_backdropDome.Visible = true;
		ApplyStudioSkybox(_skyMode);
	}

	private void ApplyCustomBackdropSettings(StudioBackdropSettings bg)
	{
		if (_customBackdropMat is not null)
		{
			_customBackdropMat.SetShaderParameter("fit_mode", (int)bg.FitMode);
			_customBackdropMat.SetShaderParameter("blur_amount", bg.BlurAmount);
			_customBackdropMat.SetShaderParameter("brightness", bg.Brightness);
		}
		if (_customBackdropTex is not null && _floorMesh is not null)
			_floorMesh.Visible = bg.ShowFloorWithImage;
	}

	private void ApplyStudioLightingSettings(StudioLightingSettings settings)
	{
		settings.EnsureValid();
		bool custom = settings.UseCustomLights;

		if (_keyLight is not null) _keyLight.Visible = !custom;
		if (_fillLight is not null) _fillLight.Visible = !custom;
		if (_rimLight is not null) _rimLight.Visible = !custom;

		if (_studioEnv is not null)
		{
			_studioEnv.AmbientLightEnergy = custom
				? _skyboxBaseAmbientEnergy * settings.AmbientMultiplier
				: _skyboxBaseAmbientEnergy;
		}

		for (int i = 0; i < Math.Min(_gposeLights.Length, settings.Lights.Length); i++)
		{
			var rig = _gposeLights[i];
			var slot = settings.Lights[i];
			var (r, g, b) = StudioLightMath.ParseHexRgb(slot.ColorHex);
			var col = new Color(r, g, b, 1f);
			var (lx, ly, lz) = StudioLightMath.OrbitalToCartesian(slot.AzimuthDegrees, slot.Height, slot.Distance);
			var pos = new Vector3(lx, ly, lz);

			bool active = custom && slot.Enabled;
			bool isOmni = slot.Type == StudioLightType.Omni;

			rig.Omni.Visible = active && isOmni;
			rig.Omni.Position = pos;
			rig.Omni.LightColor = col;
			// Calibrated so intensity 1.0 illuminates cleanly at ~2m distance with physically smooth falloff
			rig.Omni.LightEnergy = slot.Intensity * 2.15f;
			rig.Omni.OmniRange = slot.Range;
			rig.Omni.ShadowEnabled = slot.CastShadows;

			rig.Dir.Visible = active && !isOmni;
			rig.Dir.Position = pos;
			var target = new Vector3(0f, 1.05f, 0f);
			if (pos.DistanceSquaredTo(target) > 0.001f)
				rig.Dir.LookAt(target, Vector3.Up);
			rig.Dir.LightColor = col;
			rig.Dir.LightEnergy = slot.Intensity;
			rig.Dir.ShadowEnabled = slot.CastShadows;

			rig.Marker.Visible = active && isOmni && settings.ShowLightMarkers;
			rig.Marker.Position = pos;
			rig.MarkerMat.AlbedoColor = col;
		}
	}

	private void OnPlaceLightAtCamera(int lightIndex)
	{
		if (_camera is null) return;
		_studioLightingSettings.EnsureValid();
		int idx = Math.Clamp(lightIndex, 0, 2);
		var camPos = _camera.GlobalPosition;
		var (az, height, dist) = StudioLightMath.CartesianToOrbital(camPos.X, camPos.Y, camPos.Z);

		_studioLightingSettings.UseCustomLights = true;
		var slot = _studioLightingSettings.Lights[idx];
		slot.Enabled = true;
		slot.AzimuthDegrees = az;
		slot.Height = height;
		slot.Distance = dist;

		ApplyStudioLightingSettings(_studioLightingSettings);
		_studioPanel?.SyncLightingFromModel();
		_statusLabel.Text = L.F("studio.lights.placed_cam", idx + 1);
	}

	private void ApplyStudioPostProcessSettings(StudioPostProcessSettings settings)
	{
		settings.Normalize();
		_studioExposure = settings.Exposure;

		if (_topLightSlider is not null && IsInstanceValid(_topLightSlider))
			_topLightSlider.SetValueNoSignal(_studioExposure);

		if (_studioEnv is not null)
		{
			_studioEnv.TonemapExposure = settings.Exposure;
			_studioEnv.AdjustmentEnabled = true;
			_studioEnv.AdjustmentBrightness = settings.Brightness;
			_studioEnv.AdjustmentContrast = settings.Contrast;
			_studioEnv.AdjustmentSaturation = settings.Saturation;

			if (settings.TintStrength > 0.005f || settings.SepiaAmount > 0.005f)
			{
				_colorGradeLut = BuildColorGradeLutTexture(settings);
				_studioEnv.AdjustmentColorCorrection = _colorGradeLut;
			}
			else
			{
				_studioEnv.AdjustmentColorCorrection = null;
				_colorGradeLut = null;
			}

			_studioEnv.GlowEnabled = settings.BloomEnabled;
			if (settings.BloomEnabled)
			{
				_studioEnv.GlowNormalized = true;
				_studioEnv.GlowIntensity = settings.BloomIntensity;
				_studioEnv.GlowStrength = 0.85f;
				_studioEnv.GlowBloom = 0.16f;
				_studioEnv.GlowHdrThreshold = settings.BloomThreshold;
				_studioEnv.GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Softlight;
			}
		}

		if (_vignetteMat is not null && _vignetteLayer is not null)
		{
			_vignetteMat.SetShaderParameter("vignette_strength", settings.Vignette);
			_vignetteLayer.Visible = settings.Vignette > 0.005f;
		}
	}

	private static ImageTexture BuildColorGradeLutTexture(StudioPostProcessSettings settings)
	{
		var (tr, tg, tb) = StudioLightMath.ParseHexRgb(settings.TintHex);
		float tintStr = settings.TintStrength;
		float sepia = settings.SepiaAmount;

		var img = Image.CreateEmpty(256, 1, false, Image.Format.Rgb8);
		for (int i = 0; i < 256; i++)
		{
			float t = i / 255f;
			float r = t;
			float g = t;
			float b = t;

			if (sepia > 0.001f)
			{
				// Classic warm parchment curve (applied after saturation reduction)
				float sr = MathF.Min(1f, MathF.Pow(t, 0.88f) * 1.07f + 0.025f);
				float sg = MathF.Min(1f, MathF.Pow(t, 0.98f) * 0.96f + 0.012f);
				float sb = MathF.Min(1f, MathF.Pow(t, 1.15f) * 0.78f);
				r = Mathf.Lerp(r, sr, sepia);
				g = Mathf.Lerp(g, sg, sepia);
				b = Mathf.Lerp(b, sb, sepia);
			}

			if (tintStr > 0.001f)
			{
				// Filmic midtone-weighted tint so pure blacks stay crisp and highlights gently take color
				float midWeight = tintStr * (0.35f + 0.65f * MathF.Sin(t * MathF.PI));
				r = Mathf.Lerp(r, r * (0.65f + 0.55f * tr), midWeight);
				g = Mathf.Lerp(g, g * (0.65f + 0.55f * tg), midWeight);
				b = Mathf.Lerp(b, b * (0.65f + 0.55f * tb), midWeight);
			}

			img.SetPixel(i, 0, new Color(
				Math.Clamp(r, 0f, 1f),
				Math.Clamp(g, 0f, 1f),
				Math.Clamp(b, 0f, 1f),
				1f));
		}
		return ImageTexture.CreateFromImage(img);
	}

	private void OnSaveStudioPreset(string name)
	{
		try
		{
			var preset = new StudioGposePreset
			{
				Name = name,
				SkyboxMode = _skyMode,
				LookAtMode = _poseController?.LookAtMode ?? LookAtMode.Off,
				LookAtTarget = _poseController?.LookAtTarget ?? LookAtTarget.Camera
			};
			preset.Camera.CopyFrom(_studioCamSettings);
			preset.Lighting.CopyFrom(_studioLightingSettings);
			preset.PostProcess.CopyFrom(_studioPostSettings);
			preset.Backdrop.CopyFrom(_studioBackdropSettings);

			string savedPath = StudioPresetService.SavePreset(preset);
			_studioPanel?.RefreshPresetList(savedPath);
			_statusLabel.Text = L.F("studio.preset.saved", preset.Name);
		}
		catch (Exception ex)
		{
			_statusLabel.Text = $"Error saving preset: {ex.Message}";
		}
	}

	private void OnLoadStudioPreset(string filePath)
	{
		var preset = StudioPresetService.LoadPresetFile(filePath);
		if (preset is null)
		{
			_statusLabel.Text = L.T("studio.preset.load_err");
			return;
		}

		_studioCamSettings.CopyFrom(preset.Camera);
		_studioLightingSettings.CopyFrom(preset.Lighting);
		_studioPostSettings.CopyFrom(preset.PostProcess);
		_studioBackdropSettings.CopyFrom(preset.Backdrop);

		if (_skyboxOption is not null && IsInstanceValid(_skyboxOption))
			_skyboxOption.Select(Math.Clamp(preset.SkyboxMode, 0, 9));
		ApplyStudioSkybox(preset.SkyboxMode);

		OnLookAtModeChanged(preset.LookAtMode);
		OnLookAtTargetChanged(preset.LookAtTarget);
		ApplyStudioCameraSettings(_studioCamSettings);
		ApplyStudioLightingSettings(_studioLightingSettings);
		ApplyStudioPostProcessSettings(_studioPostSettings);

		if (!string.IsNullOrWhiteSpace(_studioBackdropSettings.ImagePath) &&
		    File.Exists(_studioBackdropSettings.ImagePath))
		{
			LoadCustomBackdropImage(_studioBackdropSettings.ImagePath);
		}
		else
		{
			ClearCustomBackdropImage();
		}

		SyncStudioUiFromState();
		_statusLabel.Text = L.F("studio.preset.loaded", preset.Name);
	}

	private void OnDeleteStudioPreset(string filePath)
	{
		string display = Path.GetFileNameWithoutExtension(filePath);
		if (StudioPresetService.DeletePresetFile(filePath))
		{
			_studioPanel?.RefreshPresetList();
			_statusLabel.Text = L.F("studio.preset.deleted", display);
		}
	}

	private void SyncStudioUiFromState()
	{
		var mode = _poseController?.LookAtMode ?? LookAtMode.Off;
		var target = _poseController?.LookAtTarget ?? LookAtTarget.Camera;
		bool frozen = _poseController?.LookAtFrozen ?? false;
		UpdateLookAtQuickButton(mode, frozen);
		_studioPanel?.SyncState(
			mode,
			target,
			frozen,
			_studioCamSettings,
			_studioLightingSettings,
			_studioPostSettings,
			_studioBackdropSettings,
			_customBackdropInfo);
	}

	private void BuildStudioScene(SubViewport viewport)
	{
		_skyMat = new ProceduralSkyMaterial
		{
			SkyTopColor = new Color(0.68f, 0.71f, 0.75f),
			SkyHorizonColor = new Color(0.78f, 0.80f, 0.83f),
			GroundHorizonColor = new Color(0.32f, 0.34f, 0.38f),
			GroundBottomColor = new Color(0.18f, 0.20f, 0.23f),
			SkyEnergyMultiplier = 0.55f
		};
		var studioSky = new Sky { SkyMaterial = _skyMat };

		var worldEnv = new WorldEnvironment();
		_studioEnv = new global::Godot.Environment
		{
			BackgroundMode = global::Godot.Environment.BGMode.Color,
			BackgroundColor = new Color(0.76f, 0.78f, 0.81f),
			Sky = studioSky,
			AmbientLightSource = global::Godot.Environment.AmbientSource.Sky,
			AmbientLightEnergy = 0.26f,
			ReflectedLightSource = global::Godot.Environment.ReflectionSource.Sky,
			TonemapMode = global::Godot.Environment.ToneMapper.Agx,
			TonemapExposure = 0.96f,
			SsaoEnabled = true,
			SsaoRadius = 0.14f,
			SsaoIntensity = 0.30f
		};
		worldEnv.Environment = _studioEnv;
		viewport.AddChild(worldEnv);

		// Multi-Mode Procedural Studio / FFXIV-Inspired Backdrop Dome
		var backdropShader = GD.Load<Shader>("res://Shaders/studio_backdrop.gdshader");
		if (backdropShader is not null)
		{
			_backdropMat = new ShaderMaterial { Shader = backdropShader };
			_backdropMat.SetShaderParameter("sky_mode", _skyMode);
			_backdropMat.SetShaderParameter("show_grid", _showStudioGrid);

			_backdropDome = new MeshInstance3D
			{
				Name = "StudioBackdropDome",
				Mesh = new SphereMesh
				{
					Radius = 26f,
					Height = 52f,
					RadialSegments = 48,
					Rings = 24
				},
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			_backdropDome.SetSurfaceOverrideMaterial(0, _backdropMat);
			viewport.AddChild(_backdropDome);
		}

		// Custom Image Backdrop (screen-space far-plane quad rendered strictly behind all 3D geometry!)
		var customBgShader = GD.Load<Shader>("res://Shaders/custom_backdrop.gdshader");
		if (customBgShader is not null)
		{
			_customBackdropMat = new ShaderMaterial { Shader = customBgShader };
			_customBackdropMesh = new MeshInstance3D
			{
				Name = "CustomBackdropPlane",
				Mesh = new QuadMesh { Size = new Vector2(2f, 2f) },
				ExtraCullMargin = 16384f,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			_customBackdropMesh.SetSurfaceOverrideMaterial(0, _customBackdropMat);
			viewport.AddChild(_customBackdropMesh);
		}

		// Adaptive Studio Floor with turntable markings & seamless horizon fade
		var floorShader = GD.Load<Shader>("res://Shaders/studio_floor.gdshader");
		_floorMesh = new MeshInstance3D
		{
			Name = "StudioFloor",
			Mesh = new PlaneMesh { Size = new Vector2(40f, 40f) },
			Position = new Vector3(0f, 0f, 0f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		if (floorShader is not null)
		{
			_floorMat = new ShaderMaterial { Shader = floorShader };
			_floorMat.SetShaderParameter("sky_mode", _skyMode);
			_floorMat.SetShaderParameter("show_grid", _showStudioGrid);
			_floorMesh.SetSurfaceOverrideMaterial(0, _floorMat);
		}
		else
		{
			_floorMesh.SetSurfaceOverrideMaterial(0, new StandardMaterial3D
			{
				AlbedoColor = new Color(0.28f, 0.30f, 0.33f),
				Roughness = 0.72f
			});
		}
		viewport.AddChild(_floorMesh);

		// Sculpted FFXIV-Inspired 3-Point Studio Lighting (synchronized per skybox!)
		_keyLight = new DirectionalLight3D
		{
			LightEnergy = 0.96f,
			LightColor = new Color(1.0f, 0.98f, 0.95f),
			ShadowEnabled = true,
			ShadowBias = 0.03f,
			ShadowBlur = 4.2f,
			ShadowOpacity = 0.45f,
			DirectionalShadowMaxDistance = 12f,
			RotationDegrees = new Vector3(-30f, 28f, 0f)
		};
		viewport.AddChild(_keyLight);

		_fillLight = new DirectionalLight3D
		{
			LightEnergy = 0.24f,
			LightColor = new Color(0.80f, 0.87f, 1.0f),
			RotationDegrees = new Vector3(-14f, -44f, 0f)
		};
		viewport.AddChild(_fillLight);

		_rimLight = new DirectionalLight3D
		{
			LightEnergy = 0.42f,
			LightColor = new Color(0.92f, 0.96f, 1.0f),
			RotationDegrees = new Vector3(-22f, 150f, 0f)
		};
		viewport.AddChild(_rimLight);

		// 3 Positionable GPose Lights (Omni / Directional + optional 3D gizmo markers hidden on photo capture)
		var gposeLightsRoot = new Node3D { Name = "GposeLights" };
		viewport.AddChild(gposeLightsRoot);
		_gposeLights = new GposeLightRig[3];
		for (int i = 0; i < 3; i++)
		{
			var omni = new OmniLight3D
			{
				Name = $"GposeOmni_{i + 1}",
				Visible = false,
				OmniAttenuation = 1.15f,
				ShadowBlur = 3.5f,
				ShadowOpacity = 0.45f,
				ShadowBias = 0.04f
			};
			var dir = new DirectionalLight3D
			{
				Name = $"GposeDir_{i + 1}",
				Visible = false,
				ShadowBlur = 3.8f,
				ShadowOpacity = 0.45f,
				ShadowBias = 0.03f,
				DirectionalShadowMaxDistance = 12f
			};
			var markerMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = Colors.White
			};
			var marker = new MeshInstance3D
			{
				Name = $"GposeMarker_{i + 1}",
				Mesh = new SphereMesh { Radius = 0.055f, Height = 0.11f, RadialSegments = 16, Rings = 8 },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			marker.SetSurfaceOverrideMaterial(0, markerMat);

			gposeLightsRoot.AddChild(omni);
			gposeLightsRoot.AddChild(dir);
			gposeLightsRoot.AddChild(marker);
			_gposeLights[i] = new GposeLightRig(omni, dir, marker, markerMat);
		}

		// Cinematic Vignette overlay inside the SubViewport (included in 1x/2x opaque captures, hidden in transparent PNGs)
		var postShader = GD.Load<Shader>("res://Shaders/gpose_post.gdshader");
		if (postShader is not null)
		{
			_vignetteMat = new ShaderMaterial { Shader = postShader };
			_vignetteMat.SetShaderParameter("vignette_strength", 0.0f);
			_vignetteLayer = new CanvasLayer { Name = "GposeVignetteLayer", Layer = 10, Visible = false };
			var vigRect = new ColorRect
			{
				MouseFilter = MouseFilterEnum.Ignore,
				Material = _vignetteMat
			};
			vigRect.SetAnchorsPreset(LayoutPreset.FullRect);
			_vignetteLayer.AddChild(vigRect);
			viewport.AddChild(_vignetteLayer);
		}

		ApplyStudioLightingSettings(_studioLightingSettings);
		ApplyStudioPostProcessSettings(_studioPostSettings);

		_characterRoot = new Node3D { Name = "CharacterRoot" };
		viewport.AddChild(_characterRoot);
		_assembler = new CharacterAssembler(_characterRoot);

		_furnitureRig = new StudioFurnitureRig();
		viewport.AddChild(_furnitureRig);

		_poseController = new PoseController { Name = "PoseController" };
		_poseController.WeaponsVisibilityChanged += visible => _assembler?.SetWeaponsVisible(visible);
		_poseController.SkillVfxTriggered += (vfx, dur) => _assembler?.PlaySkillVfx(vfx, dur);
		_poseController.SkillVfxProgressed += t => _assembler?.UpdateSkillVfx(t);
		_poseController.SkillVfxCleared += () => _assembler?.ClearSkillVfx();
		_poseController.AnimationStopped += () => _assembler?.ClearEmoteProps();
		viewport.AddChild(_poseController);

		_poseGizmo = new PoseGizmo3D();
		_poseGizmo.BoneSelected += bone => _poseEmotePanel?.SelectBoneFromGizmo(bone);
		_poseGizmo.DragStarted += () => _poseController?.BeginManualPoseDrag();
		_poseGizmo.BoneEulerDragged += (bone, euler) =>
		{
			_poseController?.SetManualBoneEuler(bone, euler, recordUndo: false);
			_poseEmotePanel?.RefreshPoseEditorAfterExternalChange();
		};
		_poseGizmo.DragEnded += () =>
		{
			_poseController?.CommitManualPoseDrag();
			_poseEmotePanel?.UpdateUndoRedoButtons();
		};
		viewport.AddChild(_poseGizmo);

		_camera = new OrbitalCamera
		{
			Fov = 36f,
			Near = 0.05f,
			Far = 100f,
			FramingBiasX = 0.13f
		};
		viewport.AddChild(_camera);
		_poseController.BindCamera(_camera, viewport, _subContainer);
	}

	private void InitializeGameData(string gameDir)
	{
		try
		{
			_gameData?.Dispose();
			_gameData = new GameDataService(gameDir);

			_texDecoder = new TextureDecoder(_gameData);
			var matDecoder = new MaterialDecoder(_gameData, _texDecoder);
			_modelDecoder = new ModelDecoder(_gameData, matDecoder);
			_catalog = new CharacterCatalog(_gameData);
			_palettes = new CharacterPaletteService(_gameData);
			_equipment = new EquipmentCatalog(_gameData);
			_gmp = new GmpService(_gameData);
			_skeletonDecoder = new SkeletonDecoder(_gameData);
			_emotes = new EmoteCatalog(_gameData);
			_splineDecoder = new HavokSplineDecoder(_gameData, _skeletonDecoder);

			_loadedGameDir = gameDir;
			_pathLabel.Text = gameDir;
			_pathLabel.TooltipText = gameDir;

			// Load global palettes (Eyes, Odd Eyes, Highlights, Lips, Tattoo, Face Paint)
			var eyePal = _palettes.GetEyePalette();
			_eyePalette.SetPalette(eyePal, _state.EyeColorIndex);
			_state.EyeColor = _eyePalette.SelectedColor;

			_eyeRightPalette.SetPalette(eyePal, _state.EyeRightColorIndex);
			_state.EyeRightColor = _eyeRightPalette.SelectedColor;

			_highlightPalette.SetPalette(_palettes.GetHairHighlightPalette(), _state.HairHighlightColorIndex);
			_state.HairHighlightColor = _highlightPalette.SelectedColor;

			_lipPalette.SetPalette(_palettes.GetLipPalette(dark: _state.LipMode == 2), _state.LipColorIndex);
			_state.LipColor = _lipPalette.SelectedColor;

			_tattooPalette.SetPalette(_palettes.GetTattooPalette(), _state.TattooColorIndex);
			_state.TattooColor = _tattooPalette.SelectedColor;

			_facePaintPalette.SetPalette(_palettes.GetFacePaintPalette(dark: _state.FacePaintMode == 2), _state.FacePaintColorIndex);
			_state.FacePaintColor = _facePaintPalette.SelectedColor;

			_glamourPanel.Initialize(_equipment, _catalog, _state, _gmp);
			_poseEmotePanel.Initialize(_gameData, _texDecoder, _emotes, _catalog, _splineDecoder, _poseController);
			_pluginsPanel.Initialize(_appSettings, _state, _catalog, _palettes, _equipment);
			_pluginsPanel.BindPoseContext(_poseController, _lastSkeleton, _lastRaceCode);

			RefreshPresetList();
			RefreshCatalogAndPalettes();
			RebuildCharacter(reframeCamera: true);
		}
		catch (Exception ex)
		{
			_statusLabel.Text = $"Error loading game data: {ex.Message}";
			GD.PrintErr(ex);
		}
	}

	private void RefreshPresetList()
	{
		_presetFolder = CharacterPresetService.AutoDetectPresetFolder();
		_detectedPresets = CharacterPresetService.ListPresets(_presetFolder);

		_presetOption.Clear();
		if (_detectedPresets.Count > 0)
		{
			for (int i = 0; i < _detectedPresets.Count; i++)
				_presetOption.AddItem(_detectedPresets[i].DisplayTitle, i);
			_presetOption.Select(0);
			_importPresetBtn.Disabled = false;
			_presetInfoLabel.Text = L.F("char.presets.found", _detectedPresets.Count);
			_presetInfoLabel.TooltipText = _presetFolder ?? string.Empty;
		}
		else
		{
			_presetOption.AddItem(L.T("char.presets.none_dropdown"), 0);
			_importPresetBtn.Disabled = true;
			_presetInfoLabel.Text = string.IsNullOrEmpty(_presetFolder)
				? L.T("char.presets.no_folder")
				: L.F("char.presets.none_in_folder", _presetFolder);
			_presetInfoLabel.TooltipText = _presetFolder ?? string.Empty;
		}
	}

	private void OnImportSelectedPreset()
	{
		int idx = _presetOption.Selected;
		if (idx < 0 || idx >= _detectedPresets.Count)
			return;
		ApplyImportedPreset(_detectedPresets[idx]);
	}

	private void ImportPresetFromFile(string filePath)
	{
		var preset = CharacterPresetService.LoadPresetFile(filePath);
		if (preset is null)
		{
			_statusLabel.Text = L.T("char.presets.invalid");
			return;
		}
		ApplyImportedPreset(preset);
	}

	private void ExportPresetToFile(string filePath)
	{
		if (_catalog is null) return;
		try
		{
			if (!filePath.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
				filePath += ".dat";
			CharacterPresetService.SavePresetFile(filePath, _state, _catalog, "XivCharViewer Preset");
			RefreshPresetList();
			_statusLabel.Text = L.F("char.presets.exported", Path.GetFileName(filePath));
		}
		catch (Exception ex)
		{
			_statusLabel.Text = $"Error exporting .dat: {ex.Message}";
			GD.PrintErr(ex);
		}
	}

	private void OnGlamourerDesignApplied(GlamourerDesignEntry design, bool appliedCustomize, bool appliedEquipment)
	{
		if (appliedCustomize)
			SyncCharacterUiFromState();

		_glamourPanel.RefreshFromState();
		RefreshCatalogAndPalettes();
		RebuildCharacter(reframeCamera: appliedCustomize);
		_statusLabel.Text = $"{L.F("status.glam_loaded", design.Name, design.SummaryTag)}\n{_statusLabel.Text}";
	}

	private void OnPenumbraVfsChanged(PenumbraVfsState vfs, string summary)
	{
		if (_gameData is null) return;
		_gameData.SetModOverrides(vfs);
		_equipment?.ClearImcCache();
		_skeletonDecoder?.ClearCaches();
		RebuildCharacter(reframeCamera: false);
		_statusLabel.Text = $"Penumbra: {summary}\n{_statusLabel.Text}";
	}

	private void OnPluginEquipItemRequested(EquipmentItem item)
	{
		if (!item.CanBeEquippedBy(_state.Clan, _state.Gender))
		{
			_statusLabel.Text = L.F("status.pen_incompat", item.Name, item.RestrictionLabel);
			return;
		}
		_state.Equipment[item.Slot] = new EquippedSlotState { Item = item };
		_glamourPanel.RefreshFromState();
		RebuildCharacter(reframeCamera: false);
		_statusLabel.Text = $"{L.F("status.pen_equip", item.Name, item.Slot.ToLocalizedName())}\n{_statusLabel.Text}";
	}

	private void OnPluginApplyHairRequested(int hairId)
	{
		if (hairId <= 0) return;
		_state.HairId = hairId;
		if (!_includeUnlockableHairs)
		{
			_includeUnlockableHairs = true;
			if (_unlockableHairCheck is not null)
				_unlockableHairCheck.SetPressedNoSignal(true);
		}
		ApplyHairFilter(rebuild: false);
		RebuildCharacter(reframeCamera: false);
		_statusLabel.Text = $"{L.F("plug.pen.hair_applied", hairId)}\n{_statusLabel.Text}";
	}

	private void SyncCharacterUiFromState()
	{
		if (_catalog is null || _palettes is null) return;

		var allHairs = _catalog.GetHairOptions(_state.Clan, _state.Gender);
		var matchedHair = allHairs.FirstOrDefault(h => h.Id == _state.HairId);
		if (matchedHair is { IsUnlockable: true } && !_includeUnlockableHairs)
			_includeUnlockableHairs = true;

		_suppressEvents = true;
		try
		{
			_clanOption.Select(_clanOption.GetItemIndex((int)_state.Clan));
			_genderOption.Select(_genderOption.GetItemIndex((int)_state.Gender));

			_heightSlider.Value = _state.Height;
			_bustSlider.Value = _state.BustSize;
			_tailLenSlider.Value = _state.TailOrEarLength;
			_heightValLbl.Text = _state.Height.ToString();
			_bustValLbl.Text = _state.BustSize.ToString();
			_tailLenValLbl.Text = _state.TailOrEarLength.ToString();

			_unlockableHairCheck.ButtonPressed = _includeUnlockableHairs;
			_highlightsCheck.ButtonPressed = _state.EnableHairHighlights;
			_highlightPalette.Visible = _state.EnableHairHighlights;

			_oddEyesCheck.ButtonPressed = _state.EnableOddEyes;
			_eyeRightPalette.Visible = _state.EnableOddEyes;

			_lipModeOption.Select(Math.Clamp(_state.LipMode, 0, 2));
			_lipPalette.Visible = _state.LipMode > 0;

			_flipFacePaintCheck.ButtonPressed = _state.FlipFacePaint;
			_facePaintModeOption.Select(_state.FacePaintMode == 1 ? 0 : 1);

			var eyePal = _palettes.GetEyePalette();
			_eyePalette.SetPalette(eyePal, _state.EyeColorIndex);
			_eyeRightPalette.SetPalette(eyePal, _state.EyeRightColorIndex);
			_highlightPalette.SetPalette(_palettes.GetHairHighlightPalette(), _state.HairHighlightColorIndex);
			_tattooPalette.SetPalette(_palettes.GetTattooPalette(), _state.TattooColorIndex);
			if (_state.LipMode > 0)
				_lipPalette.SetPalette(_palettes.GetLipPalette(dark: _state.LipMode == 2), _state.LipColorIndex);
			_facePaintPalette.SetPalette(_palettes.GetFacePaintPalette(dark: _state.FacePaintMode == 2), _state.FacePaintColorIndex);
		}
		finally
		{
			_suppressEvents = false;
		}
	}

	private void ApplyImportedPreset(CharacterPresetInfo preset)
	{
		if (_catalog is null || _palettes is null)
			return;

		var prevClan = _state.Clan;
		var prevGender = _state.Gender;

		CharacterPresetService.ApplyToState(preset, _state, _catalog, _palettes);
		SyncCharacterUiFromState();

		var removedItems = (prevClan != _state.Clan || prevGender != _state.Gender)
			? _glamourPanel.OnCharacterRaceOrGenderChanged()
			: [];

		RefreshCatalogAndPalettes();
		RebuildCharacter(reframeCamera: true);

		string note = L.F("char.presets.imported", preset.DisplayTitle);
		if (removedItems.Count > 0)
			note += $" • {L.F("char.presets.removed_items", string.Join(", ", removedItems))}";
		_statusLabel.Text = $"{note}\n{_statusLabel.Text}";
	}

	private void OnClanOrGenderChanged(long _)
	{
		if (_suppressEvents) return;
		_state.Clan = (XivClan)_clanOption.GetSelectedId();
		_state.Gender = (XivGender)_genderOption.GetSelectedId();
		var removedItems = _glamourPanel.OnCharacterRaceOrGenderChanged();
		RefreshCatalogAndPalettes();
		RebuildCharacter(reframeCamera: true);
		if (removedItems.Count > 0)
			_statusLabel.Text += $"\n{L.F("char.presets.removed_items", string.Join(", ", removedItems))}";
	}

	private void RefreshCatalogAndPalettes()
	{
		if (_catalog is null || _palettes is null) return;

		_suppressEvents = true;
		try
		{
			var skinColors = _palettes.GetSkinPalette(_state.Clan, _state.Gender);
			_skinPalette.SetPalette(skinColors, _state.SkinColorIndex);
			_state.SkinColor = _skinPalette.SelectedColor;

			var hairColors = _palettes.GetHairPalette(_state.Clan, _state.Gender);
			_hairPalette.SetPalette(hairColors, _state.HairColorIndex);
			_state.HairColor = _hairPalette.SelectedColor;

			_currentFaces = _catalog.GetFaceOptions(_state.Clan, _state.Gender);
			if (!_currentFaces.Any(f => f.Id == _state.FaceId))
				_state.FaceId = _currentFaces[0].Id;
			int faceRows = Math.Max(1, (int)Math.Ceiling(_currentFaces.Count / 4.0));
			_faceGrid.SetTitleOverride(L.T("char.face"));
			_faceGrid.SetOptions(_currentFaces, _state.FaceId, _catalog, overrideHeight: Math.Min(210, faceRows * 100 + 8));

			// Populate official Face Morph Targets (Jaw, Eye Shape, Eyebrows, Nose, Mouth) & Body slider visibility
			var limits = _catalog.GetCreatorLimits(_state.Clan, _state.Gender);
			_bustRow.Visible = limits.HasBust;
			_tailLenRow.Visible = limits.HasTailOrEarLength;
			_tailLenTitleLbl.Text = PathResolver.HasVieraEars(_state.Clan) ? L.T("char.slider.ears") : L.T("char.slider.tail");

			_state.Jaw = PopulateNumberedOptions(_jawOption, limits.JawCount, _state.Jaw);
			_state.EyeShape = PopulateNumberedOptions(_eyeShapeOption, limits.EyeShapeCount, _state.EyeShape);
			_state.Eyebrows = PopulateNumberedOptions(_eyebrowsOption, limits.EyebrowsCount, _state.Eyebrows);
			_state.Nose = PopulateNumberedOptions(_noseOption, limits.NoseCount, _state.Nose);
			_state.Mouth = PopulateNumberedOptions(_mouthOption, limits.MouthCount, _state.Mouth);
			_irisSizeOption.Select(Math.Clamp(_state.IrisSize, 0, 1));

			RefreshFacialFeatureButtons();

			// Official Face Paint decals for this clan/gender
			var facePaints = _catalog.GetFacePaintOptions(_state.Clan, _state.Gender);
			if (!facePaints.Any(p => p.Id == _state.FacePaintId))
				_state.FacePaintId = 0;
			_facePaintGrid.SetTitleOverride(L.T("char.facepaint"));
			_facePaintGrid.SetOptions(facePaints, _state.FacePaintId, _catalog, overrideHeight: 220);
			bool hasFp = _state.FacePaintId > 0;
			_flipFacePaintCheck.Visible = hasFp;
			_facePaintModeOption.Visible = hasFp;
			_facePaintPalette.Visible = hasFp;

			_allHairOptions = _catalog.GetHairOptions(_state.Clan, _state.Gender);
			ApplyHairFilter(rebuild: false);

			var tails = _catalog.GetTailOrEarOptions(_state.Clan, _state.Gender);
			if (tails.Count > 0)
			{
				_tailGrid.Visible = true;
				if (!tails.Any(t => t.Id == _state.TailOrEarId))
					_state.TailOrEarId = tails[0].Id;
				string tailTitle = PathResolver.HasVieraEars(_state.Clan) ? L.T("char.ears") : L.T("char.tail");
				int tailRows = Math.Min(2, Math.Max(1, (int)Math.Ceiling(tails.Count / 4.0)));
				_tailGrid.SetTitleOverride(tailTitle);
				_tailGrid.SetOptions(tails, _state.TailOrEarId, _catalog, overrideHeight: tailRows * 100 + 8);
			}
			else
			{
				_tailGrid.Visible = false;
			}
		}
		finally
		{
			_suppressEvents = false;
		}
	}

	private void ApplyHairFilter(bool rebuild = true)
	{
		if (_catalog is null) return;

		var filtered = _includeUnlockableHairs
			? _allHairOptions
			: _allHairOptions.Where(h => !h.IsUnlockable).ToList();

		if (filtered.Count == 0)
			filtered = _allHairOptions;

		bool changedSelection = false;
		if (filtered.Count > 0 && !filtered.Any(h => h.Id == _state.HairId))
		{
			_state.HairId = filtered[0].Id;
			changedSelection = true;
		}

		_hairGrid.SetTitleOverride(L.T("char.hair"));
		_hairGrid.SetOptions(filtered, _state.HairId, _catalog);

		if (rebuild && changedSelection)
			RebuildCharacter();
	}

	private void OnWeaponsSheathedToggled(bool sheathed)
	{
		_poseEmotePanel?.UpdateWeaponState(_state.MainHand.Item, sheathed);

		// Smooth in-place draw/sheathe animation: keep weapon in hand/sheath while arm moves,
		// and hand it off at the exact FK minimum-distance frame where the hand reaches the sheath/hilt!
		if (_assembler is not null && _assembler.HasWeaponAttachments &&
		    _splineDecoder is not null && _state.MainHand.Item is { } mh)
		{
			string btFolder = AtchService.GetBattleAnimFolder(mh);
			int raceCode = PathResolver.GetRaceCode(_state.Clan, _state.Gender);
			var drawSheatheAnim = _splineDecoder.DecodeDrawOrSheatheClip(raceCode, btFolder, draw: !sheathed);
			if (drawSheatheAnim is not null)
			{
				var handOffBones = _assembler.GetPrimaryWeaponHandOffBones();
				float switchTime = handOffBones.HasValue
					? _splineDecoder.EstimateWeaponHandOffTime(
						drawSheatheAnim, _lastSkeleton, handOffBones.Value.HandBone, handOffBones.Value.SheathBone)
					: drawSheatheAnim.Duration * 0.42f;

				bool targetSheathed = sheathed;
				_poseController.PlayAnimation(
					drawSheatheAnim,
					linkedFacialAnim: null,
					keepWeaponsVisible: true,
					weaponClipName: null,
					skillVfx: null,
					oneShot: true,
					weaponSwitchTime: switchTime,
					onWeaponSwitch: () =>
					{
						_assembler?.ApplyWeaponSheathedState(targetSheathed);
						_poseController.UpdateWeaponRigSheathedState(targetSheathed, targetSheathed ? "cbbw_deact" : "cbbw_activ");
					});
				return;
			}
		}

		// Fallback (e.g. Monk fists that were hidden & not assembled while sheathed, or weapon without draw clip)
		RebuildCharacter(reframeCamera: false, playWeaponTransition: true);
	}

	private void OnEnsureWeaponDrawnRequested()
	{
		if (!_state.WeaponsSheathed)
			return;
		_glamourPanel.SetWeaponsSheathed(false, silent: true);
		_poseEmotePanel?.UpdateWeaponState(_state.MainHand.Item, false);
		RebuildCharacter(reframeCamera: false, playWeaponTransition: true);
	}

	private void OnWeaponSheathedFromPosePanel(bool sheathed)
	{
		_state.WeaponsSheathed = sheathed;
		_glamourPanel?.SetWeaponsSheathed(sheathed, silent: true);
		OnWeaponsSheathedToggled(sheathed);
	}

	private void OnEmotePropsRequested(List<EmotePropSpec> props)
	{
		if (_assembler is null || _modelDecoder is null)
			return;

		if (props is null || props.Count == 0)
		{
			_assembler.ClearEmoteProps();
			return;
		}

		int raceCode = PathResolver.GetRaceCode(_state.Clan, _state.Gender);
		var decoded = new List<DecodedPart>(props.Count);
		foreach (var spec in props)
		{
			var part = _modelDecoder.DecodeEmoteProp(spec, raceCode, _equipment);
			if (part is not null)
				decoded.Add(part);
		}
		_assembler.AttachEmoteProps(decoded, _state);
	}

	private void RebuildCharacter(bool reframeCamera = false, bool playWeaponTransition = false)
	{
		if (_modelDecoder is null || _assembler is null)
			return;

		try
		{
			int raceCode = PathResolver.GetRaceCode(_state.Clan, _state.Gender);
			var headItem = _state.Equipment.TryGetValue(EquipmentSlot.Head, out var headSlot) ? headSlot.Item : null;
			string? extraHeadSkelPath = (headItem is not null && _gameData is not null && _gmp is not null && headItem.CanBeEquippedBy(_state.Clan, _state.Gender))
				? _gmp.ResolveHeadExtraSkeletonPath(_gameData, headItem.ModelId, raceCode)
				: null;
			var headVisorGmp = (headItem is not null && _gmp is not null && headItem.CanBeEquippedBy(_state.Clan, _state.Gender))
				? _gmp.GetVisorEntry(headItem.ModelId)
				: GmpEntry.Disabled;

			var skeleton = _skeletonDecoder?.GetCombinedSkeleton(raceCode, _state.FaceId, extraHeadSkelPath);
			_lastSkeleton = skeleton;
			_lastRaceCode = raceCode;
			var facePaintDecal = _state.FacePaintId > 0 ? _catalog?.DecodeFacePaintDecal(_state.FacePaintId) : null;
			float heightScale = _palettes?.ComputeHeightScale(_state.Clan, _state.Gender, _state.Height) ?? 1.0f;
			_lastHeightScale = heightScale;

			var parts = _modelDecoder.DecodeCharacter(_state, _equipment, _gmp);
			var stats = _assembler.Assemble(parts, _state, skeleton, facePaintDecal, heightScale);
			_lastSkeleton3D = stats.Skeleton3D;
			_assembler.SetHeadVisorGlow(_state.VisorOpen, headVisorGmp);
			_assembler.SetWeaponsVisible(!_poseController.AreWeaponsHiddenByEmote);

			if (_skeletonDecoder is not null)
			{
				var blinkAnim = (skeleton is not null && skeleton.FaceSkeletonId > 0)
					? _splineDecoder?.DecodeFacialClip(raceCode, skeleton.FaceSkeletonId, "cfxb_blink1", "Blink")
					: null;
				var tailIdleAnim = PathResolver.HasTail(_state.Clan)
					? _splineDecoder?.DecodeTailIdleClip(raceCode)
					: null;
				_poseController.BindSkeleton(stats.Skeleton3D, skeleton, _skeletonDecoder, blinkAnim, tailIdleAnim);
				_poseGizmo?.Bind(stats.Skeleton3D, skeleton, _poseController);
				_poseController.BindWeaponRigs(_assembler.WeaponRigs, _splineDecoder, playTransition: playWeaponTransition);
				_poseController.SetVisorState(_state.VisorOpen, headVisorGmp, animate: false);
				ApplyLiveBodyProportions();
			}
			_poseEmotePanel.UpdateSkeleton(skeleton, raceCode);
			_poseEmotePanel.UpdateWeaponState(_state.MainHand.Item, _state.WeaponsSheathed);
			_poseEmotePanel.EmitEffectiveFurniture();
			_pluginsPanel.UpdateSkeletonContext(skeleton, raceCode);

			_camera.SetCharacterBounds(stats.TotalHeight, stats.FaceCenterY, autoReframe: reframeCamera);
			_statusLabel.Text = L.F("status.char_stats", parts.Count, stats.Meshes, skeleton?.Bones.Count ?? 0, stats.TotalHeight, stats.Triangles);
		}
		catch (Exception ex)
		{
			_statusLabel.Text = $"Error assembling character: {ex.Message}";
			GD.PrintErr(ex);
		}
	}

	private static readonly Dictionary<uint, ImageTexture?> _ffIconCache = new();

	private (HSlider Slider, Label ValLbl) AddBodySliderRow(VBoxContainer parent, string label, int initVal, Action<int> onChanged)
	{
		var (_, _, slider, valLbl) = AddNamedBodySliderRow(parent, label, initVal, onChanged);
		return (slider, valLbl);
	}

	private (Control Row, HSlider Slider, Label ValLbl) AddRemovableBodySliderRow(VBoxContainer parent, string label, int initVal, Action<int> onChanged)
	{
		var (row, _, slider, valLbl) = AddNamedBodySliderRow(parent, label, initVal, onChanged);
		return (row, slider, valLbl);
	}

	private (Control Row, Label TitleLbl, HSlider Slider, Label ValLbl) AddNamedBodySliderRow(
		VBoxContainer parent, string label, int initVal, Action<int> onChanged)
	{
		var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		row.AddThemeConstantOverride("separation", 8);

		var titleLbl = new Label
		{
			Text = label,
			Modulate = XivTheme.TextMuted,
			CustomMinimumSize = new Vector2(82, 0),
			ClipText = true
		};
		titleLbl.AddThemeFontSizeOverride("font_size", 12);
		row.AddChild(titleLbl);

		var slider = new HSlider
		{
			MinValue = 0,
			MaxValue = 100,
			Step = 1,
			Rounded = true,
			Value = initVal,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter
		};
		row.AddChild(slider);

		var valLbl = new Label
		{
			Text = initVal.ToString(),
			HorizontalAlignment = HorizontalAlignment.Right,
			Modulate = XivTheme.TextPrimary,
			CustomMinimumSize = new Vector2(30, 0)
		};
		valLbl.AddThemeFontSizeOverride("font_size", 12);
		row.AddChild(valLbl);

		slider.ValueChanged += v =>
		{
			int iv = (int)Math.Round(v);
			valLbl.Text = iv.ToString();
			if (_suppressEvents) return;
			onChanged(iv);
		};

		parent.AddChild(row);
		return (row, titleLbl, slider, valLbl);
	}

	private OptionButton AddFaceShapeSelector(GridContainer grid, string title, Action<int> onSelected)
	{
		var cell = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		cell.AddThemeConstantOverride("separation", 3);

		var lbl = new Label { Text = title, Modulate = XivTheme.TextMuted, ClipText = true };
		lbl.AddThemeFontSizeOverride("font_size", 11);
		cell.AddChild(lbl);

		var opt = new OptionButton
		{
			ClipText = true,
			FitToLongestItem = false,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		opt.ItemSelected += idx =>
		{
			if (_suppressEvents) return;
			onSelected((int)idx);
		};
		cell.AddChild(opt);
		grid.AddChild(cell);
		return opt;
	}

	private static int PopulateNumberedOptions(OptionButton opt, int count, int currentVal)
	{
		opt.Clear();
		int safeCount = Math.Max(1, count);
		for (int i = 0; i < safeCount; i++)
			opt.AddItem(L.F("char.shape.type_n", i + 1), i);

		int clamped = Math.Clamp(currentVal, 0, safeCount - 1);
		opt.Select(clamped);
		return clamped;
	}

	private void RefreshFacialFeatureButtons()
	{
		foreach (Node child in _facialFeatureRow.GetChildren())
			child.QueueFree();
		_facialFeatureBtns.Clear();

		if (_catalog is null)
			return;

		int faceListIdx = _currentFaces.FindIndex(f => f.Id == _state.FaceId);
		if (faceListIdx < 0) faceListIdx = 0;

		var features = _catalog.GetFacialFeatureOptions(_state.Clan, _state.Gender, faceListIdx);
		for (int i = 0; i < features.Count; i++)
		{
			int bitIndex = i;
			var opt = features[i];
			bool isActive = (_state.FacialFeatureMask & (1 << bitIndex)) != 0;

			var btn = new Button
			{
				ToggleMode = true,
				ButtonPressed = isActive,
				CustomMinimumSize = new Vector2(36, 38),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				TooltipText = L.F("char.features.toggle_tip", opt.Label)
			};

			ImageTexture? iconTex = null;
			if (opt.IconId > 0)
			{
				if (!_ffIconCache.TryGetValue(opt.IconId, out iconTex))
				{
					iconTex = TextureBuilder.CreateTexture(_catalog.DecodeIcon(opt.IconId));
					_ffIconCache[opt.IconId] = iconTex;
				}
			}

			if (iconTex is not null)
			{
				var texRect = new TextureRect
				{
					Texture = iconTex,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				};
				texRect.SetAnchorsPreset(LayoutPreset.FullRect);
				texRect.OffsetLeft = 3;
				texRect.OffsetTop = 3;
				texRect.OffsetRight = -3;
				texRect.OffsetBottom = -3;
				btn.AddChild(texRect);
			}
			else
			{
				btn.Text = (bitIndex + 1).ToString();
			}

			StyleFacialFeatureButton(btn, isActive);
			btn.Toggled += pressed =>
			{
				if (_suppressEvents) return;
				if (pressed)
					_state.FacialFeatureMask |= (byte)(1 << bitIndex);
				else
					_state.FacialFeatureMask &= (byte)~(1 << bitIndex);
				StyleFacialFeatureButton(btn, pressed);
				RebuildCharacter();
			};

			_facialFeatureRow.AddChild(btn);
			_facialFeatureBtns.Add(btn);
		}
	}

	private static void StyleFacialFeatureButton(Button btn, bool active)
	{
		var style = new StyleBoxFlat
		{
			BgColor = active ? new Color(0.13f, 0.21f, 0.35f, 0.96f) : new Color(0.08f, 0.11f, 0.18f, 0.92f),
			BorderColor = active ? XivTheme.AccentGold : XivTheme.GoldBorderSoft,
			BorderWidthLeft = active ? 2 : 1,
			BorderWidthRight = active ? 2 : 1,
			BorderWidthTop = active ? 2 : 1,
			BorderWidthBottom = active ? 2 : 1,
			CornerRadiusTopLeft = 5,
			CornerRadiusTopRight = 5,
			CornerRadiusBottomLeft = 5,
			CornerRadiusBottomRight = 5,
			ContentMarginLeft = 3,
			ContentMarginRight = 3,
			ContentMarginTop = 3,
			ContentMarginBottom = 3
		};
		var hover = (StyleBoxFlat)style.Duplicate();
		hover.BorderColor = active ? XivTheme.AccentGold : XivTheme.AccentAether;

		var focus = (StyleBoxFlat)style.Duplicate();
		focus.BorderColor = XivTheme.AccentAether;
		focus.BorderWidthLeft = 2;
		focus.BorderWidthRight = 2;
		focus.BorderWidthTop = 2;
		focus.BorderWidthBottom = 2;

		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", hover);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("hover_pressed", hover);
		btn.AddThemeStyleboxOverride("focus", focus);
	}

	private void OnVisorToggled(bool open)
	{
		var headItem = _state.Equipment.TryGetValue(EquipmentSlot.Head, out var headSlot) ? headSlot.Item : null;
		var gmp = (headItem is not null && _gmp is not null && headItem.CanBeEquippedBy(_state.Clan, _state.Gender))
			? _gmp.GetVisorEntry(headItem.ModelId)
			: GmpEntry.Disabled;

		// Full-face helmets with mechanical visors reveal/hide the Face mesh when toggled!
		if (headItem is not null && gmp.HasMechanicalRotation)
			RebuildCharacter(reframeCamera: false);

		_poseController.SetVisorState(open, gmp, animate: true);
		_assembler?.SetHeadVisorGlow(open, gmp);
	}

	private void ApplyLiveBodyProportions()
	{
		if (_palettes is null) return;

		float heightScale = _palettes.ComputeHeightScale(_state.Clan, _state.Gender, _state.Height);
		var bust = _palettes.ComputeBustScale(_state.Clan, _state.Gender, _state.BustSize);
		float tailScale = _palettes.ComputeTailOrEarScale(_state.Clan, _state.Gender, _state.TailOrEarLength);

		if (_characterRoot is not null)
			_characterRoot.Scale = Vector3.One * heightScale;

		_heightValLbl.Text = _state.Height.ToString();
		_bustValLbl.Text = _state.BustSize.ToString();
		_tailLenValLbl.Text = _state.TailOrEarLength.ToString();

		_poseController.SetBodyProportions(new Vector3(bust.X, bust.Y, bust.Z), tailScale);
	}

	private static Label MakeSectionLabel(string text)
	{
		var lbl = new Label
		{
			Text = text,
			Modulate = XivTheme.TextGold,
			ClipText = true
		};
		lbl.AddThemeFontSizeOverride("font_size", 12);
		return lbl;
	}

	private static string FormatClanName(XivClan clan) => clan switch
	{
		XivClan.Midlander => "Hyur — Midlander",
		XivClan.Highlander => "Hyur — Highlander",
		XivClan.Wildwood => "Elezen — Wildwood",
		XivClan.Duskwight => "Elezen — Duskwight",
		XivClan.Plainsfolk => "Lalafell — Plainsfolk",
		XivClan.Dunesfolk => "Lalafell — Dunesfolk",
		XivClan.SeekerOfTheSun => "Miqo'te — Seeker of the Sun",
		XivClan.KeeperOfTheMoon => "Miqo'te — Keeper of the Moon",
		XivClan.SeaWolf => "Roegadyn — Sea Wolf",
		XivClan.Hellsguard => "Roegadyn — Hellsguard",
		XivClan.Raen => "Au Ra — Raen",
		XivClan.Xaela => "Au Ra — Xaela",
		XivClan.Helions => "Hrothgar — Helions",
		XivClan.TheLost => "Hrothgar — The Lost",
		XivClan.Rava => "Viera — Rava",
		XivClan.Veena => "Viera — Veena",
		_ => clan.ToString()
	};
}
