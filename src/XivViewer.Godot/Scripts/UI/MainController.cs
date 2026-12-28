using Godot;
using XivViewer.Core.Decoders;
using XivViewer.Core.Models;
using XivViewer.Core.Services;
using XivViewer.Godot.Rendering;

namespace XivViewer.Godot.UI;

public partial class MainController : Control
{
	private GameDataService? _gameData;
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
	private int _activeTabIndex; // 0 = Personagem, 1 = Roupas, 2 = Animações
	private bool _inspectorVisible = true;
	private int _skyMode; // 0..9 (Estúdio Claro, Escuro, Etéreo, Pôr do Sol, Luar, Elpis, Preto, Creme, Chroma Verde/Branco)
	private bool _showStudioGrid = true;
	private bool _isBorderlessFullscreen;

	// UI Controls
	private Label _breadcrumbLabel = null!;
	private Label _drawerTitleLabel = null!;
	private Label _pathLabel = null!;
	private Label _statusLabel = null!;
	private PanelContainer _inspectorDrawer = null!;
	private Button _railCharBtn = null!;
	private Button _railGearBtn = null!;
	private Button _railAnimBtn = null!;
	private Button _railPluginsBtn = null!;
	private Button _railToggleBtn = null!;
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
	private FileDialog _folderDialog = null!;
	private FileDialog _savePresetFileDialog = null!;

	// 3D Studio
	private SubViewportContainer _subContainer = null!;
	private SubViewport _subViewport = null!;
	private OrbitalCamera _camera = null!;
	private Node3D _characterRoot = null!;
	private PoseController _poseController = null!;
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
		Theme = XivTheme.CreateGlobalTheme();
		BuildUI();

		var detected = GameDataService.AutoDetectGamePath();
		if (detected is not null)
		{
			InitializeGameData(detected);
		}
		else
		{
			_pathLabel.Text = "FFXIV não detectado";
			_statusLabel.Text = "Clique em 'Pasta FFXIV' no topo para selecionar a instalação do jogo.";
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
		else if (key.Keycode == Key.F12)
		{
			TriggerCapturePrimary(quickSaveIfTransparent: true);
			GetViewport().SetInputAsHandled();
		}
		else if (key.Keycode == Key.Escape)
		{
			if (_photoCropDialog is { Visible: true })
			{
				_photoCropDialog.Visible = false;
				GetViewport().SetInputAsHandled();
			}
			else if (_capturePopover is { Visible: true })
			{
				_capturePopover.Visible = false;
				GetViewport().SetInputAsHandled();
			}
		}
	}

	private void BuildUI()
	{
		// =====================================================================
		// 1. FULL-BLEED 3D STUDIO VIEWPORT (100% OF WINDOW)
		// =====================================================================
		_subContainer = new SubViewportContainer
		{
			Stretch = true,
			MouseFilter = MouseFilterEnum.Stop
		};
		_subContainer.SetAnchorsPreset(LayoutPreset.FullRect);
		_subContainer.GuiInput += ev => _camera?.HandleViewportInput(ev);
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

		// =====================================================================
		// 2. TOP-LEFT FLOATING HEADER (BREADCRUMB + GAME FOLDER)
		// =====================================================================
		var topLeftPill = new PanelContainer();
		topLeftPill.AddThemeStyleboxOverride("panel", XivTheme.CreateHudPillBox());
		topLeftPill.AnchorLeft = 0f;
		topLeftPill.AnchorTop = 0f;
		topLeftPill.OffsetLeft = 18;
		topLeftPill.OffsetTop = 14;
		AddChild(topLeftPill);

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
			Text = "XIV CHAR VIEWER  /  PERSONAGEM",
			Modulate = Colors.White
		};
		_breadcrumbLabel.AddThemeFontSizeOverride("font_size", 13);
		_pathLabel = new Label
		{
			Text = "Detectando FFXIV...",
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
			Text = "Pasta FFXIV",
			TooltipText = "Selecionar pasta de instalação do Final Fantasy XIV (Somente Leitura)"
		};
		folderBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(folderBtn);
		folderBtn.Pressed += () => _folderDialog.PopupCentered(new Vector2I(720, 480));
		topLeftRow.AddChild(folderBtn);

		// =====================================================================
		// 3. TOP-RIGHT FLOATING STUDIO TOOLBAR (CAMERA, LIGHT, BACKDROP, FULLSCREEN)
		// =====================================================================
		var topRightPill = new PanelContainer();
		topRightPill.AddThemeStyleboxOverride("panel", XivTheme.CreateHudPillBox());
		topRightPill.AnchorLeft = 1f;
		topRightPill.AnchorRight = 1f;
		topRightPill.AnchorTop = 0f;
		topRightPill.GrowHorizontal = GrowDirection.Begin;
		topRightPill.OffsetRight = -18;
		topRightPill.OffsetTop = 14;
		AddChild(topRightPill);

		var topBarRow = new HBoxContainer();
		topBarRow.AddThemeConstantOverride("separation", 6);
		topRightPill.AddChild(topBarRow);

		var bodyCamBtn = new Button { Text = "Corpo", TooltipText = "Enquadrar corpo inteiro" };
		bodyCamBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(bodyCamBtn);
		bodyCamBtn.Pressed += () => _camera.FocusFullBody();
		topBarRow.AddChild(bodyCamBtn);

		var faceCamBtn = new Button { Text = "Rosto", TooltipText = "Focar câmera no rosto" };
		faceCamBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(faceCamBtn);
		faceCamBtn.Pressed += () => _camera.FocusFace();
		topBarRow.AddChild(faceCamBtn);

		var lightLbl = new Label { Text = "Luz", Modulate = XivTheme.TextMuted };
		lightLbl.AddThemeFontSizeOverride("font_size", 11);
		topBarRow.AddChild(lightLbl);

		var lightSlider = new HSlider
		{
			MinValue = 0.45,
			MaxValue = 1.55,
			Step = 0.05,
			Value = 0.92,
			CustomMinimumSize = new Vector2(82, 0),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			TooltipText = "Exposição da iluminação do estúdio"
		};
		lightSlider.ValueChanged += val =>
		{
			if (_studioEnv is not null)
				_studioEnv.TonemapExposure = (float)val;
		};
		topBarRow.AddChild(lightSlider);

		_skyboxOption = new OptionButton
		{
			ClipText = true,
			FitToLongestItem = false,
			CustomMinimumSize = new Vector2(158, 0),
			TooltipText = "Selecionar cenário / skybox e iluminação do estúdio"
		};
		_skyboxOption.AddThemeFontSizeOverride("font_size", 11);
		_skyboxOption.AddItem("Estúdio Claro", 0);
		_skyboxOption.AddItem("Estúdio Escuro", 1);
		_skyboxOption.AddItem("Etéreo (Criador FFXIV)", 2);
		_skyboxOption.AddItem("Pôr do Sol (Costa del Sol)", 3);
		_skyboxOption.AddItem("Luar (Ishgard)", 4);
		_skyboxOption.AddItem("Céu Pastel (Elpis)", 5);
		_skyboxOption.AddItem("Preto Infinito (Spotlight)", 6);
		_skyboxOption.AddItem("Estúdio Quente (Creme)", 7);
		_skyboxOption.AddItem("Chroma Key (Verde)", 8);
		_skyboxOption.AddItem("Chroma Key (Branco)", 9);
		_skyboxOption.Select(_skyMode);
		_skyboxOption.ItemSelected += idx => ApplyStudioSkybox((int)idx);
		topBarRow.AddChild(_skyboxOption);

		_gridToggleBtn = new Button
		{
			Text = "Grade",
			TooltipText = "Mostrar/ocultar grade arquitetônica do fundo e do chão"
		};
		_gridToggleBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_gridToggleBtn, highlighted: _showStudioGrid);
		_gridToggleBtn.Pressed += ToggleStudioGrid;
		topBarRow.AddChild(_gridToggleBtn);

		_captureBtn = new Button
		{
			Text = "📷 Foto",
			TooltipText = "Capturar PNG da personagem (com ou sem fundo, até 2× resolução) — F12: Captura Rápida"
		};
		_captureBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_captureBtn, highlighted: true);
		_captureBtn.Pressed += ToggleCapturePopover;
		topBarRow.AddChild(_captureBtn);

		_fullscreenBtn = new Button
		{
			Text = "⛶ Tela Cheia",
			TooltipText = "Alternar Tela Cheia em Janela (Borderless) — Atalho: F11"
		};
		_fullscreenBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_fullscreenBtn);
		_fullscreenBtn.Pressed += ToggleBorderlessFullscreen;
		topBarRow.AddChild(_fullscreenBtn);

		// =====================================================================
		// 4. RIGHT-EDGE VERTICAL NAVIGATION RAIL (PERSONAGEM / ROUPAS / ANIMAÇÕES)
		// =====================================================================
		var railVBox = new VBoxContainer
		{
			AnchorLeft = 1f,
			AnchorRight = 1f,
			AnchorTop = 0.5f,
			AnchorBottom = 0.5f,
			OffsetLeft = -88,
			OffsetRight = 0,
			OffsetTop = -205,
			OffsetBottom = 205
		};
		railVBox.AddThemeConstantOverride("separation", 6);
		AddChild(railVBox);

		_railCharBtn = CreateRailButton("◈\nPersonagem", "Customizar Raça, Rosto, Cabelo e Cores (Tecla 1)", 0);
		_railGearBtn = CreateRailButton("❖\nRoupas", "Glamour, Facewear, /visor e Tinturas 2 Canais (Tecla 2)", 1);
		_railAnimBtn = CreateRailButton("▶\nAnimações", "Emotes, Expressões Faciais e Poses 3D (Tecla 3)", 2);
		_railPluginsBtn = CreateRailButton("✦\nPlugins", "Integração Glamourer e Penumbra Mods (Tecla 4)", 3);

		_railToggleBtn = new Button
		{
			Text = "▸\nOcultar",
			CustomMinimumSize = new Vector2(88, 48),
			TooltipText = "Ocultar / Mostrar painel lateral (Atalho: Tab)"
		};
		_railToggleBtn.AddThemeFontSizeOverride("font_size", 10);
		XivTheme.StyleRailButton(_railToggleBtn, active: false);
		_railToggleBtn.Pressed += () => SetInspectorVisible(!_inspectorVisible);

		railVBox.AddChild(_railCharBtn);
		railVBox.AddChild(_railGearBtn);
		railVBox.AddChild(_railAnimBtn);
		railVBox.AddChild(_railPluginsBtn);
		railVBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
		railVBox.AddChild(_railToggleBtn);

		// =====================================================================
		// 5. FLOATING RIGHT INSPECTOR DRAWER (TRANSLUCENT CHARCOAL GLASS)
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
		AddChild(_inspectorDrawer);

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
			Text = "PERSONAGEM",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			Modulate = XivTheme.TextGold
		};
		_drawerTitleLabel.AddThemeFontSizeOverride("font_size", 15);
		drawerHeader.AddChild(_drawerTitleLabel);
		drawerRoot.AddChild(drawerHeader);
		drawerRoot.AddChild(new HSeparator());

		// Content stack (3 pages toggled cleanly by the side rail!)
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

		_tabPages = [charPage, gearPage, animPage, pluginsPage];
		foreach (var page in _tabPages)
		{
			page.SetAnchorsPreset(LayoutPreset.FullRect);
			contentStack.AddChild(page);
		}

		drawerRoot.AddChild(new HSeparator());

		_statusLabel = new Label
		{
			Text = "Inicializando...",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			Modulate = XivTheme.TextMuted
		};
		_statusLabel.AddThemeFontSizeOverride("font_size", 11);
		drawerRoot.AddChild(_statusLabel);

		// =====================================================================
		// 6. BOTTOM-LEFT CONTROLS HINT PILL
		// =====================================================================
		var hintPill = new PanelContainer();
		hintPill.AddThemeStyleboxOverride("panel", XivTheme.CreateHudPillBox());
		hintPill.AnchorLeft = 0f;
		hintPill.AnchorTop = 1f;
		hintPill.AnchorBottom = 1f;
		hintPill.GrowVertical = GrowDirection.Begin;
		hintPill.OffsetLeft = 18;
		hintPill.OffsetBottom = -14;
		AddChild(hintPill);

		var hint = new Label
		{
			Text = "Arraste Esq.: Girar   •   Arraste Dir.: Mover   •   Scroll: Zoom   •   F11: Tela Cheia   •   F12: Foto   •   Tab: Ocultar Painel",
			Modulate = new Color(0.90f, 0.92f, 0.95f, 0.90f)
		};
		hint.AddThemeFontSizeOverride("font_size", 11);
		hintPill.AddChild(hint);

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
		AddChild(_capturePopover);

		var capVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		capVbox.AddThemeConstantOverride("separation", 8);
		_capturePopover.AddChild(capVbox);

		var capHeader = new HBoxContainer();
		var capTitle = new Label
		{
			Text = "CAPTURAR FOTO (PNG SEM HUD)",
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
			Text = "Fundo transparente (só personagem)",
			ButtonPressed = false,
			ClipText = true,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_captureTransparentCheck.Toggled += _ => UpdateCaptureResolutionPreview();
		capVbox.AddChild(_captureTransparentCheck);

		_captureHiResCheck = new CheckBox
		{
			Text = "Alta qualidade (2× resolução do canvas)",
			ButtonPressed = true,
			ClipText = true,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_captureHiResCheck.Toggled += _ => UpdateCaptureResolutionPreview();
		capVbox.AddChild(_captureHiResCheck);

		_captureResLabel = new Label
		{
			Text = "Saída: —",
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
			Text = "Prévia & Recorte...",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			TooltipText = "Capturar foto e abrir prévia para escolher o recorte do canvas"
		};
		_capturePrimaryBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_capturePrimaryBtn, highlighted: true);
		_capturePrimaryBtn.Pressed += () => TriggerCapturePrimary(quickSaveIfTransparent: false);
		capBtnRow.AddChild(_capturePrimaryBtn);

		_captureQuickBtn = new Button
		{
			Text = "Salvar Rápido",
			Visible = false,
			TooltipText = "Salva direto na pasta Imagens\\XivCharViewer com recorte automático (Atalho: F12)"
		};
		_captureQuickBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_captureQuickBtn);
		_captureQuickBtn.Pressed += () => TriggerCapturePrimary(quickSaveIfTransparent: true);
		capBtnRow.AddChild(_captureQuickBtn);

		var openPhotosDirBtn = new Button
		{
			Text = "Abrir Pasta de Fotos",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			TooltipText = "Abrir pasta Imagens\\XivCharViewer no Windows Explorer"
		};
		openPhotosDirBtn.AddThemeFontSizeOverride("font_size", 11);
		openPhotosDirBtn.Pressed += () =>
		{
			string dir = GetDefaultPhotosDirectory();
			Directory.CreateDirectory(dir);
			OS.ShellOpen(dir);
		};
		capVbox.AddChild(openPhotosDirBtn);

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
		AddChild(_photoCropDialog);

		// Save Photo PNG file dialog
		_savePhotoDialog = new FileDialog
		{
			Title = "Salvar Foto da Personagem (PNG)",
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.SaveFile,
			Filters = ["*.png ; Imagem PNG (*.png)"],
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
		AddChild(_savePhotoDialog);

		// Folder picker dialog
		_folderDialog = new FileDialog
		{
			Title = "Selecione a pasta FINAL FANTASY XIV Online",
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.OpenDir,
			UseNativeDialog = true
		};
		_folderDialog.DirSelected += InitializeGameData;
		AddChild(_folderDialog);

		// Character preset (.dat) file picker dialog (read-only)
		_presetFileDialog = new FileDialog
		{
			Title = "Importar Preset de Personagem do FFXIV (FFXIV_CHARA_XX.dat)",
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.OpenFile,
			Filters = ["*.dat ; Presets de Personagem FFXIV (*.dat)"],
			UseNativeDialog = true
		};
		_presetFileDialog.FileSelected += ImportPresetFromFile;
		AddChild(_presetFileDialog);

		// Export official FFXIV Character Preset (.dat) dialog
		_savePresetFileDialog = new FileDialog
		{
			Title = "Exportar Preset de Personagem do FFXIV (FFXIV_CHARA_XX.dat)",
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.SaveFile,
			Filters = ["*.dat ; Presets de Personagem FFXIV (*.dat)"],
			UseNativeDialog = true
		};
		_savePresetFileDialog.FileSelected += ExportPresetToFile;
		AddChild(_savePresetFileDialog);

		SelectTab(0);
	}

	private Button CreateRailButton(string text, string tooltip, int tabIndex)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(88, 72),
			TooltipText = tooltip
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

		string tabTitle = _activeTabIndex switch
		{
			0 => "PERSONAGEM",
			1 => "ROUPAS / GLAMOUR",
			2 => "ANIMAÇÕES & POSES",
			_ => "PLUGINS (GLAMOURER / PENUMBRA)"
		};
		_drawerTitleLabel.Text = tabTitle;
		_breadcrumbLabel.Text = $"XIV CHAR VIEWER  /  {tabTitle}";
	}

	private void SetInspectorVisible(bool visible)
	{
		_inspectorVisible = visible;
		_inspectorDrawer.Visible = visible;
		_railToggleBtn.Text = visible ? "▸\nOcultar" : "◂\nPainel";

		XivTheme.StyleRailButton(_railCharBtn, _activeTabIndex == 0 && _inspectorVisible);
		XivTheme.StyleRailButton(_railGearBtn, _activeTabIndex == 1 && _inspectorVisible);
		XivTheme.StyleRailButton(_railAnimBtn, _activeTabIndex == 2 && _inspectorVisible);
		XivTheme.StyleRailButton(_railPluginsBtn, _activeTabIndex == 3 && _inspectorVisible);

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
			_fullscreenBtn.Text = "🗗 Janela";
			XivTheme.StylePillActionButton(_fullscreenBtn, highlighted: true);
		}
		else
		{
			DisplayServer.WindowSetMode(DisplayServer.WindowMode.Maximized);
			_fullscreenBtn.Text = "⛶ Tela Cheia";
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

		_capturePrimaryBtn.Text = transp ? "Salvar PNG..." : "Prévia & Recorte...";
		_capturePrimaryBtn.TooltipText = transp
			? "Renderiza só a personagem com recorte automático e escolhe onde salvar"
			: "Renderiza com skybox e abre a prévia para escolher o canvas antes de exportar";
		_captureQuickBtn.Visible = transp;

		_captureResLabel.Text = transp
			? $"Render: {w} × {h} px • Recorte automático na personagem"
			: $"Render: {w} × {h} px • Abre prévia de recorte do canvas";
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
			string bgLabel = transparentBg ? "transparente recortado" : "com skybox";
			_statusLabel.Text = $"📸 Foto salva ({img.GetWidth()}×{img.GetHeight()}, {bgLabel}): {Path.GetFileName(outputPath)}";
		}
		else
		{
			_statusLabel.Text = $"Erro ao salvar PNG ({err}): {outputPath}";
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
		var origBgMode = _studioEnv.BackgroundMode;
		var origBgColor = _studioEnv.BackgroundColor;

		try
		{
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

		if (_floorMesh is not null)
			_floorMesh.Visible = !isChroma;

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
		if (_skyMat is not null)
		{
			_skyMat.SkyTopColor = skyTop;
			_skyMat.SkyHorizonColor = skyHor;
			_skyMat.GroundHorizonColor = gndHor;
			_skyMat.SkyEnergyMultiplier = skyEnergy;
		}
		if (_studioEnv is not null)
			_studioEnv.AmbientLightEnergy = ambEnergy;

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
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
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
			Text = "Presets do Criador do FFXIV (.dat)",
			Modulate = XivTheme.TextGold
		};
		presetTitle.AddThemeFontSizeOverride("font_size", 12);
		presetVbox.AddChild(presetTitle);

		_presetInfoLabel = new Label
		{
			Text = "Procurando presets salvos no PC...",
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
			Text = "Importar Preset",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			TooltipText = "Carregar todas as customizações de rosto, corpo, cabelo e cores deste preset do FFXIV"
		};
		_importPresetBtn.AddThemeFontSizeOverride("font_size", 11);
		XivTheme.StylePillActionButton(_importPresetBtn, highlighted: true);
		_importPresetBtn.Pressed += OnImportSelectedPreset;
		presetBtnRow.AddChild(_importPresetBtn);

		var refreshPresetBtn = new Button
		{
			Text = "↻",
			CustomMinimumSize = new Vector2(32, 0),
			TooltipText = "Atualizar lista de presets salvos do FFXIV"
		};
		refreshPresetBtn.AddThemeFontSizeOverride("font_size", 12);
		XivTheme.StylePillActionButton(refreshPresetBtn);
		refreshPresetBtn.Pressed += RefreshPresetList;
		presetBtnRow.AddChild(refreshPresetBtn);

		var browsePresetBtn = new Button
		{
			Text = "Abrir .dat...",
			TooltipText = "Selecionar manualmente qualquer arquivo FFXIV_CHARA_XX.dat"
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
			Text = "Exportar .dat...",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			TooltipText = "Salvar aparência atual como arquivo oficial FFXIV_CHARA_XX.dat compatível com o Criador do FFXIV"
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

		vbox.AddChild(MakeSectionLabel("Raça / Clã e Corpo"));
		_clanOption = new OptionButton { ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		foreach (XivClan clan in Enum.GetValues<XivClan>())
			_clanOption.AddItem(FormatClanName(clan), (int)clan);
		_clanOption.Select(_clanOption.GetItemIndex((int)_state.Clan));
		_clanOption.ItemSelected += OnClanOrGenderChanged;
		vbox.AddChild(_clanOption);

		_genderOption = new OptionButton { ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_genderOption.AddItem("Masculino", (int)XivGender.Male);
		_genderOption.AddItem("Feminino", (int)XivGender.Female);
		_genderOption.Select(_genderOption.GetItemIndex((int)_state.Gender));
		_genderOption.ItemSelected += OnClanOrGenderChanged;
		vbox.AddChild(_genderOption);

		// Live Body Proportions (Altura, Busto, Tamanho da Cauda/Orelhas)
		(_heightSlider, _heightValLbl) = AddBodySliderRow(vbox, "Altura:", _state.Height, v =>
		{
			_state.Height = v;
			ApplyLiveBodyProportions();
		});

		(_bustRow, _bustSlider, _bustValLbl) = AddRemovableBodySliderRow(vbox, "Busto:", _state.BustSize, v =>
		{
			_state.BustSize = v;
			ApplyLiveBodyProportions();
		});

		(_tailLenRow, _tailLenTitleLbl, _tailLenSlider, _tailLenValLbl) = AddNamedBodySliderRow(vbox, "Cauda:", _state.TailOrEarLength, v =>
		{
			_state.TailOrEarLength = v;
			ApplyLiveBodyProportions();
		});

		vbox.AddChild(new HSeparator());
		vbox.AddChild(MakeSectionLabel("Rosto e Traços Faciais"));

		_faceGrid = new IconGridSelector("Rosto", columns: 4, tileSize: 66, maxHeight: 112);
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

		_jawOption = AddFaceShapeSelector(shapeGrid, "Mandíbula", idx => { _state.Jaw = idx; RebuildCharacter(); });
		_eyeShapeOption = AddFaceShapeSelector(shapeGrid, "Forma dos Olhos", idx => { _state.EyeShape = idx; RebuildCharacter(); });
		_irisSizeOption = AddFaceShapeSelector(shapeGrid, "Tamanho da Íris", idx => { _state.IrisSize = idx; RebuildCharacter(); });
		_eyebrowsOption = AddFaceShapeSelector(shapeGrid, "Sobrancelhas", idx => { _state.Eyebrows = idx; RebuildCharacter(); });
		_noseOption = AddFaceShapeSelector(shapeGrid, "Nariz", idx => { _state.Nose = idx; RebuildCharacter(); });
		_mouthOption = AddFaceShapeSelector(shapeGrid, "Boca", idx => { _state.Mouth = idx; RebuildCharacter(); });

		_irisSizeOption.AddItem("Grande", 0);
		_irisSizeOption.AddItem("Pequena", 1);

		// 7 Official Toggleable Facial Features / Tattoos (atr_fv_a..atr_fv_g)
		var ffTitle = new Label
		{
			Text = "Características Faciais (Cicatrizes / Marcas)",
			Modulate = XivTheme.TextMuted,
			ClipText = true
		};
		ffTitle.AddThemeFontSizeOverride("font_size", 11);
		vbox.AddChild(ffTitle);

		_facialFeatureRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_facialFeatureRow.AddThemeConstantOverride("separation", 4);
		vbox.AddChild(_facialFeatureRow);

		vbox.AddChild(new HSeparator());
		vbox.AddChild(MakeSectionLabel("Cabelo e Cauda / Orelhas"));

		_hairGrid = new IconGridSelector("Cabelo", columns: 4, tileSize: 66, maxHeight: 280, useOptionIdAsNumber: true);
		_unlockableHairCheck = new CheckBox
		{
			Text = "Incluir desbloqueáveis (Modern Aesthetics ★)",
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

		_tailGrid = new IconGridSelector("Cauda / Orelhas", columns: 4, tileSize: 66, maxHeight: 205);
		_tailGrid.OptionSelected += id =>
		{
			if (_suppressEvents) return;
			_state.TailOrEarId = id;
			RebuildCharacter();
		};
		vbox.AddChild(_tailGrid);

		vbox.AddChild(new HSeparator());
		vbox.AddChild(MakeSectionLabel("Cores Oficiais e Maquiagem (human.cmp)"));

		_skinPalette = new PalettePickerControl("Cor da Pele");
		_skinPalette.ColorSelected += (idx, color) =>
		{
			_state.SkinColorIndex = idx;
			_state.SkinColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_skinPalette);

		_hairPalette = new PalettePickerControl("Cor do Cabelo");
		_hairPalette.ColorSelected += (idx, color) =>
		{
			_state.HairColorIndex = idx;
			_state.HairColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_hairPalette);

		_highlightsCheck = new CheckBox
		{
			Text = "Ativar Mechas (Highlights)",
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

		_highlightPalette = new PalettePickerControl("Cor das Mechas")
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

		_eyePalette = new PalettePickerControl("Cor dos Olhos (Esq.)");
		_eyePalette.ColorSelected += (idx, color) =>
		{
			_state.EyeColorIndex = idx;
			_state.EyeColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_eyePalette);

		_oddEyesCheck = new CheckBox
		{
			Text = "Heterocromia (Olho Dir. diferente)",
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

		_eyeRightPalette = new PalettePickerControl("Cor do Olho Dir.")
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

		// Lip Color (Nenhum / Claro / Escuro + 96 official colors)
		var lipRow = new HBoxContainer();
		lipRow.AddThemeConstantOverride("separation", 8);
		var lipLbl = new Label { Text = "Lábios:", Modulate = XivTheme.TextMuted, CustomMinimumSize = new Vector2(58, 0) };
		lipLbl.AddThemeFontSizeOverride("font_size", 12);
		_lipModeOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, FitToLongestItem = false };
		_lipModeOption.AddItem("Nenhum (Natural)", 0);
		_lipModeOption.AddItem("Claro (Suave)", 1);
		_lipModeOption.AddItem("Escuro (Intenso)", 2);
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

		_lipPalette = new PalettePickerControl("Cor dos Lábios")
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

		_tattooPalette = new PalettePickerControl("Cor de Tatuagem / Características");
		_tattooPalette.ColorSelected += (idx, color) =>
		{
			_state.TattooColorIndex = idx;
			_state.TattooColor = color;
			RebuildCharacter();
		};
		vbox.AddChild(_tattooPalette);

		// Face Paint / Makeup (official decals + flip + intensity + 96 official colors)
		_facePaintGrid = new IconGridSelector("Pintura Facial", columns: 4, tileSize: 66, maxHeight: 220);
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
			Text = "Inverter Pintura Facial (Espelhar)",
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
		_facePaintModeOption.AddItem("Pintura Clara (Suave)", 1);
		_facePaintModeOption.AddItem("Pintura Escura (Intensa)", 2);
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

		_facePaintPalette = new PalettePickerControl("Cor da Pintura Facial")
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
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
		};

		var glamourPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		glamourPad.AddThemeConstantOverride("margin_right", 6);
		glamourPad.AddThemeConstantOverride("margin_top", 2);
		glamourPad.AddThemeConstantOverride("margin_bottom", 8);
		glamourScroll.AddChild(glamourPad);

		_glamourPanel = new GlamourPanel { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_glamourPanel.GlamourChanged += () => RebuildCharacter();
		_glamourPanel.VisorToggled += OnVisorToggled;
		glamourPad.AddChild(_glamourPanel);

		return glamourScroll;
	}

	private Control BuildPluginsTabPage()
	{
		var pluginsScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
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
		_pluginsPanel.StatusMessage += msg => _statusLabel.Text = msg;
		pad.AddChild(_pluginsPanel);

		return pluginsScroll;
	}

	private Control BuildAnimationTabPage()
	{
		var poseScroll = new ScrollContainer
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
		};

		var posePad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		posePad.AddThemeConstantOverride("margin_right", 6);
		posePad.AddThemeConstantOverride("margin_top", 2);
		posePad.AddThemeConstantOverride("margin_bottom", 8);
		poseScroll.AddChild(posePad);

		_poseEmotePanel = new PoseEmotePanel { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		posePad.AddChild(_poseEmotePanel);

		return poseScroll;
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

		_characterRoot = new Node3D { Name = "CharacterRoot" };
		viewport.AddChild(_characterRoot);
		_assembler = new CharacterAssembler(_characterRoot);

		_poseController = new PoseController { Name = "PoseController" };
		viewport.AddChild(_poseController);

		_camera = new OrbitalCamera
		{
			Fov = 36f,
			Near = 0.05f,
			Far = 100f,
			FramingBiasX = 0.13f
		};
		viewport.AddChild(_camera);
	}

	private void InitializeGameData(string gameDir)
	{
		try
		{
			_gameData?.Dispose();
			_gameData = new GameDataService(gameDir);

			var texDecoder = new TextureDecoder(_gameData);
			var matDecoder = new MaterialDecoder(_gameData, texDecoder);
			_modelDecoder = new ModelDecoder(_gameData, matDecoder);
			_catalog = new CharacterCatalog(_gameData);
			_palettes = new CharacterPaletteService(_gameData);
			_equipment = new EquipmentCatalog(_gameData);
			_gmp = new GmpService(_gameData);
			_skeletonDecoder = new SkeletonDecoder(_gameData);
			_emotes = new EmoteCatalog(_gameData);
			_splineDecoder = new HavokSplineDecoder(_gameData, _skeletonDecoder);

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
			_poseEmotePanel.Initialize(_emotes, _catalog, _splineDecoder, _poseController);

			_appSettings = AppSettingsService.Load();
			_pluginsPanel.Initialize(_appSettings, _state, _catalog, _palettes, _equipment);

			RefreshPresetList();
			RefreshCatalogAndPalettes();
			RebuildCharacter(reframeCamera: true);
		}
		catch (Exception ex)
		{
			_statusLabel.Text = $"Erro ao abrir dados do jogo: {ex.Message}";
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
			_presetInfoLabel.Text = $"{_detectedPresets.Count} preset(s) encontrado(s) no FFXIV";
			_presetInfoLabel.TooltipText = _presetFolder ?? string.Empty;
		}
		else
		{
			_presetOption.AddItem("Nenhum FFXIV_CHARA_*.dat detectado", 0);
			_importPresetBtn.Disabled = true;
			_presetInfoLabel.Text = string.IsNullOrEmpty(_presetFolder)
				? "Pasta de presets não encontrada (use 'Abrir .dat...')"
				: $"Nenhum preset em {_presetFolder}";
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
			_statusLabel.Text = "Arquivo inválido: selecione um preset FFXIV_CHARA_XX.dat válido do jogo.";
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
			_statusLabel.Text = $"Preset FFXIV exportado: {Path.GetFileName(filePath)}";
		}
		catch (Exception ex)
		{
			_statusLabel.Text = $"Erro ao exportar preset .dat: {ex.Message}";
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
		_statusLabel.Text = $"Design Glamourer carregado: {design.Name} ({design.SummaryTag})\n{_statusLabel.Text}";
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
			_statusLabel.Text = $"'{item.Name}' não é compatível com a raça/gênero atual ({item.RestrictionLabel}).";
			return;
		}
		_state.Equipment[item.Slot] = new EquippedSlotState { Item = item };
		_glamourPanel.RefreshFromState();
		RebuildCharacter(reframeCamera: false);
		_statusLabel.Text = $"Equipado via Penumbra: {item.Name} ({item.Slot.ToDisplayNamePt()})\n{_statusLabel.Text}";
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

		string note = $"Preset importado: {preset.DisplayTitle}";
		if (removedItems.Count > 0)
			note += $" • Removido(s) por raça/gênero: {string.Join(", ", removedItems)}";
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
			_statusLabel.Text += $"\nRemovido(s) por restrição de raça/gênero: {string.Join(", ", removedItems)}";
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
			_faceGrid.SetTitleOverride("Rosto");
			_faceGrid.SetOptions(_currentFaces, _state.FaceId, _catalog, overrideHeight: Math.Min(210, faceRows * 100 + 8));

			// Populate official Face Morph Targets (Jaw, Eye Shape, Eyebrows, Nose, Mouth) & Body slider visibility
			var limits = _catalog.GetCreatorLimits(_state.Clan, _state.Gender);
			_bustRow.Visible = limits.HasBust;
			_tailLenRow.Visible = limits.HasTailOrEarLength;
			_tailLenTitleLbl.Text = PathResolver.HasVieraEars(_state.Clan) ? "Tam. Orelha:" : "Tam. Cauda:";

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
			_facePaintGrid.SetTitleOverride("Pintura Facial");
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
				string tailTitle = PathResolver.HasVieraEars(_state.Clan) ? "Orelhas" : "Cauda";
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

		_hairGrid.SetTitleOverride("Cabelo");
		_hairGrid.SetOptions(filtered, _state.HairId, _catalog);

		if (rebuild && changedSelection)
			RebuildCharacter();
	}

	private void RebuildCharacter(bool reframeCamera = false)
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
			var facePaintDecal = _state.FacePaintId > 0 ? _catalog?.DecodeFacePaintDecal(_state.FacePaintId) : null;
			float heightScale = _palettes?.ComputeHeightScale(_state.Clan, _state.Gender, _state.Height) ?? 1.0f;

			var parts = _modelDecoder.DecodeCharacter(_state, _equipment);
			var stats = _assembler.Assemble(parts, _state, skeleton, facePaintDecal, heightScale);
			_assembler.SetHeadVisorGlow(_state.VisorOpen, headVisorGmp);

			if (_skeletonDecoder is not null)
			{
				var blinkAnim = (skeleton is not null && skeleton.FaceSkeletonId > 0)
					? _splineDecoder?.DecodeFacialClip(raceCode, skeleton.FaceSkeletonId, "cfxb_blink1", "Blink")
					: null;
				_poseController.BindSkeleton(stats.Skeleton3D, skeleton, _skeletonDecoder, blinkAnim);
				_poseController.SetVisorState(_state.VisorOpen, headVisorGmp, animate: false);
				ApplyLiveBodyProportions();
			}
			_poseEmotePanel.UpdateSkeleton(skeleton, raceCode);

			_camera.SetCharacterBounds(stats.TotalHeight, stats.FaceCenterY, autoReframe: reframeCamera);
			_statusLabel.Text = $"{parts.Count} partes • {stats.Meshes} malhas • {skeleton?.Bones.Count ?? 0} ossos • Alt: {stats.TotalHeight:F2}m ({stats.Triangles:N0} tri)";
		}
		catch (Exception ex)
		{
			_statusLabel.Text = $"Erro ao montar personagem: {ex.Message}";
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
			opt.AddItem($"Tipo {i + 1}", i);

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
				TooltipText = $"{opt.Label} (Clique para ativar/desativar)"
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

		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", hover);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("hover_pressed", hover);
	}

	private void OnVisorToggled(bool open)
	{
		var headItem = _state.Equipment.TryGetValue(EquipmentSlot.Head, out var headSlot) ? headSlot.Item : null;
		var gmp = (headItem is not null && _gmp is not null && headItem.CanBeEquippedBy(_state.Clan, _state.Gender))
			? _gmp.GetVisorEntry(headItem.ModelId)
			: GmpEntry.Disabled;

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
