using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

/// <summary>
/// Plugins tab panel hosting opt-in integrations for:
/// 1. Glamourer — toggle integration, browse/load/save PC Glamourer .json presets, and import/export Base64 strings.
/// 2. Penumbra — toggle integration, browse PC Penumbra mods, import .pmp archives, configure option groups, and drive VFS overrides.
/// </summary>
public sealed partial class PluginsPanel : VBoxContainer
{
    public event Action<GlamourerDesignEntry, bool, bool>? GlamourerDesignApplied;
    public event Action<PenumbraVfsState, string>? PenumbraVfsChanged;
    public event Action<EquipmentItem>? EquipItemRequested;
    public event Action<int>? ApplyHairRequested;
    public event Action<string>? StatusMessage;

    private AppSettings _settings = new();
    private CharacterState _state = new();
    private CharacterCatalog? _catalog;
    private CharacterPaletteService? _palettes;
    private EquipmentCatalog? _equipment;

    // Collapsible accordion headers & content containers (Glamourer stacked above Penumbra)
    private Button _glamAccordionBtn = null!;
    private Button _penAccordionBtn = null!;
    private VBoxContainer _glamSection = null!;
    private VBoxContainer _penSection = null!;
    private bool _glamExpanded = true;
    private bool _penExpanded = true;

    // Glamourer controls
    private CheckButton _glamEnableToggle = null!;
    private VBoxContainer _glamBody = null!;
    private Label _glamDirLabel = null!;
    private CheckBox _glamApplyCustCheck = null!;
    private CheckBox _glamApplyEquipCheck = null!;
    private LineEdit _glamSearchEdit = null!;
    private VBoxContainer _glamListBox = null!;
    private LineEdit _glamSaveNameEdit = null!;
    private LineEdit _glamBase64Edit = null!;
    private List<GlamourerDesignEntry> _glamDesigns = new();

    // Penumbra controls
    private CheckButton _penEnableToggle = null!;
    private VBoxContainer _penBody = null!;
    private Label _penDirLabel = null!;
    private Label _penInstallDirLabel = null!;
    private Label _penVfsSummaryLabel = null!;
    private Button _importPmpBtn = null!;
    private Button _browsePenBtn = null!;
    private bool _isPmpDialogOpen;
    private LineEdit _penSearchEdit = null!;
    private VBoxContainer _penListBox = null!;
    private List<PenumbraModInfo> _penMods = new();
    private PenumbraVfsState _lastVfs = new();
    private readonly HashSet<string> _expandedModFolders = new(StringComparer.OrdinalIgnoreCase);

    // Native dialogs
    private FileDialog _glamDirDialog = null!;
    private FileDialog _penDirDialog = null!;
    private FileDialog _pmpFileDialog = null!;
    private ConfirmationDialog _uninstallConfirmDialog = null!;
    private PenumbraModInfo? _pendingUninstallMod;

    public PluginsPanel()
    {
        AddThemeConstantOverride("separation", 10);
        BuildUI();
    }

    public void Initialize(
        AppSettings settings,
        CharacterState state,
        CharacterCatalog catalog,
        CharacterPaletteService palettes,
        EquipmentCatalog equipment,
        bool applyVfsOnInit = true)
    {
        _settings = settings;
        _state = state;
        _catalog = catalog;
        _palettes = palettes;
        _equipment = equipment;

        if (string.IsNullOrWhiteSpace(_settings.GlamourerDesignsDirectory))
            _settings.GlamourerDesignsDirectory = GlamourerService.AutoDetectDesignsDirectory();

        if (string.IsNullOrWhiteSpace(_settings.PenumbraModsDirectory))
            _settings.PenumbraModsDirectory = PenumbraModService.AutoDetectModDirectory();

        _glamEnableToggle.SetPressedNoSignal(_settings.EnableGlamourerIntegration);
        _glamBody.Visible = _settings.EnableGlamourerIntegration;

        _penEnableToggle.SetPressedNoSignal(_settings.EnablePenumbraIntegration);
        _penBody.Visible = _settings.EnablePenumbraIntegration;

        InitializeBrioAndCustomize();
        UpdateAccordionHeaders();
        RefreshGlamourerDesigns();
        RefreshPenumbraMods(applyVfs: applyVfsOnInit && _settings.EnablePenumbraIntegration);
    }

    private void BuildUI()
    {
        BuildGlamourerSection();
        BuildPenumbraSection();
        BuildBrioSection();
        BuildCustomizePlusSection();
        BuildDialogs();
        BuildBrioAndCustomizeDialogs();
        UpdateAccordionHeaders();
    }

    private void UpdateAccordionHeaders()
    {
        _glamSection.Visible = _glamExpanded;
        _penSection.Visible = _penExpanded;

        string gArrow = _glamExpanded ? "▾" : "▸";
        string gState = _settings.EnableGlamourerIntegration ? L.T("plug.active") : L.T("plug.inactive");
        _glamAccordionBtn.Text = $"{gArrow}  Glamourer   ({gState})";
        XivTheme.StylePillActionButton(_glamAccordionBtn, highlighted: _settings.EnableGlamourerIntegration);

        string pArrow = _penExpanded ? "▾" : "▸";
        string pState = _settings.EnablePenumbraIntegration ? L.T("plug.active") : L.T("plug.inactive");
        _penAccordionBtn.Text = $"{pArrow}  Penumbra Mods   ({pState})";
        XivTheme.StylePillActionButton(_penAccordionBtn, highlighted: _settings.EnablePenumbraIntegration);

        UpdateBrioAndCustomizeHeaders();
    }

    // =========================================================================
    // GLAMOURER COLLAPSIBLE SECTION
    // =========================================================================
    private void BuildGlamourerSection()
    {
        var outerCard = CreateCard();
        AddChild(outerCard);

        var outerVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        outerVbox.AddThemeConstantOverride("separation", 8);
        outerCard.AddChild(outerVbox);

        _glamAccordionBtn = new Button
        {
            Text = "▾  Glamourer",
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Clique para expandir ou minimizar a integração com Glamourer"
        };
        _glamAccordionBtn.AddThemeFontSizeOverride("font_size", 12);
        _glamAccordionBtn.Pressed += () =>
        {
            _glamExpanded = !_glamExpanded;
            UpdateAccordionHeaders();
        };
        outerVbox.AddChild(_glamAccordionBtn);

        _glamSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _glamSection.AddThemeConstantOverride("separation", 8);
        outerVbox.AddChild(_glamSection);

        var toggleVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        toggleVbox.AddThemeConstantOverride("separation", 4);
        _glamSection.AddChild(toggleVbox);

        _glamEnableToggle = new CheckButton
        {
            Text = L.T("plug.glam.enable"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _glamEnableToggle.AddThemeFontSizeOverride("font_size", 12);
        _glamEnableToggle.Toggled += pressed =>
        {
            _settings.EnableGlamourerIntegration = pressed;
            _glamBody.Visible = pressed;
            AppSettingsService.Save(_settings);
            UpdateAccordionHeaders();
            if (pressed)
                RefreshGlamourerDesigns();
        };
        toggleVbox.AddChild(_glamEnableToggle);

        var hint = new Label
        {
            Text = L.T("plug.glam.hint"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        hint.AddThemeFontSizeOverride("font_size", 10);
        toggleVbox.AddChild(hint);

        _glamBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _glamBody.AddThemeConstantOverride("separation", 8);
        _glamSection.AddChild(_glamBody);

        // Apply Options Row
        var applyRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        applyRow.AddThemeConstantOverride("separation", 10);
        _glamApplyCustCheck = new CheckBox { Text = L.T("plug.glam.apply_cust"), ButtonPressed = true };
        _glamApplyCustCheck.AddThemeFontSizeOverride("font_size", 11);
        _glamApplyEquipCheck = new CheckBox { Text = L.T("plug.glam.apply_equip"), ButtonPressed = true };
        _glamApplyEquipCheck.AddThemeFontSizeOverride("font_size", 11);
        applyRow.AddChild(_glamApplyCustCheck);
        applyRow.AddChild(_glamApplyEquipCheck);
        _glamBody.AddChild(applyRow);

        // Base64 Import / Export Card
        var b64Card = CreateCard();
        _glamBody.AddChild(b64Card);
        var b64Vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        b64Vbox.AddThemeConstantOverride("separation", 6);
        b64Card.AddChild(b64Vbox);

        var b64Title = new Label { Text = L.T("plug.glam.b64_title"), Modulate = XivTheme.TextGold };
        b64Title.AddThemeFontSizeOverride("font_size", 12);
        b64Vbox.AddChild(b64Title);

        _glamBase64Edit = new LineEdit
        {
            PlaceholderText = L.T("plug.glam.b64_ph"),
            ClearButtonEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        b64Vbox.AddChild(_glamBase64Edit);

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
                _glamBase64Edit.Text = clip.Trim();
                ImportBase64Input();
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
        importB64Btn.Pressed += ImportBase64Input;
        b64BtnRow.AddChild(importB64Btn);

        var exportB64Btn = new Button
        {
            Text = L.T("plug.glam.copy_b64")
        };
        exportB64Btn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(exportB64Btn);
        exportB64Btn.Pressed += ExportBase64ToClipboard;
        b64BtnRow.AddChild(exportB64Btn);

        // PC Saved Glamourer Presets Card
        var pcCard = CreateCard();
        _glamBody.AddChild(pcCard);
        var pcVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pcVbox.AddThemeConstantOverride("separation", 6);
        pcCard.AddChild(pcVbox);

        var pcHeader = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pcHeader.AddThemeConstantOverride("separation", 6);
        var pcTitle = new Label
        {
            Text = L.T("plug.glam.pc_title"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = XivTheme.TextGold
        };
        pcTitle.AddThemeFontSizeOverride("font_size", 12);
        pcHeader.AddChild(pcTitle);

        var refreshGlamBtn = new Button { Text = "↻", CustomMinimumSize = new Vector2(30, 0) };
        XivTheme.StylePillActionButton(refreshGlamBtn);
        refreshGlamBtn.Pressed += RefreshGlamourerDesigns;
        pcHeader.AddChild(refreshGlamBtn);

        var browseGlamBtn = new Button { Text = L.T("plug.glam.folder") };
        browseGlamBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(browseGlamBtn);
        browseGlamBtn.Pressed += () =>
        {
            if (!string.IsNullOrEmpty(_settings.GlamourerDesignsDirectory) && Directory.Exists(_settings.GlamourerDesignsDirectory))
                _glamDirDialog.CurrentDir = _settings.GlamourerDesignsDirectory;
            _glamDirDialog.PopupCentered(new Vector2I(720, 480));
        };
        pcHeader.AddChild(browseGlamBtn);
        pcVbox.AddChild(pcHeader);

        _glamDirLabel = new Label
        {
            Text = "—",
            Modulate = XivTheme.TextMuted,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _glamDirLabel.AddThemeFontSizeOverride("font_size", 10);
        pcVbox.AddChild(_glamDirLabel);

        // Save current character as new Glamourer .json preset
        var saveRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        saveRow.AddThemeConstantOverride("separation", 6);
        _glamSaveNameEdit = new LineEdit
        {
            PlaceholderText = L.T("plug.glam.save_ph"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        var saveGlamBtn = new Button { Text = L.T("plug.glam.save_json") };
        saveGlamBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(saveGlamBtn);
        saveGlamBtn.Pressed += SaveCurrentAsGlamourerDesign;
        saveRow.AddChild(_glamSaveNameEdit);
        saveRow.AddChild(saveGlamBtn);
        pcVbox.AddChild(saveRow);

        _glamSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("plug.glam.filter_ph"),
            ClearButtonEnabled = true
        };
        _glamSearchEdit.TextChanged += _ => RenderGlamourerList();
        pcVbox.AddChild(_glamSearchEdit);

        var glamScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 240),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        pcVbox.AddChild(glamScroll);

        _glamListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _glamListBox.AddThemeConstantOverride("separation", 4);
        glamScroll.AddChild(_glamListBox);
    }

    private void RefreshGlamourerDesigns()
    {
        string? dir = _settings.GlamourerDesignsDirectory;
        _glamDesigns = GlamourerService.ListSavedDesigns(dir);

        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
        {
            _glamDirLabel.Text = $"{_glamDesigns.Count} design(s) • {dir}";
            _glamDirLabel.TooltipText = dir;
        }
        else
        {
            _glamDirLabel.Text = "Pasta Glamourer não encontrada (clique em 'Pasta...' ou salve um novo preset)";
            _glamDirLabel.TooltipText = string.Empty;
        }

        RenderGlamourerList();
    }

    private void RenderGlamourerList()
    {
        foreach (Node child in _glamListBox.GetChildren())
            child.QueueFree();

        string q = _glamSearchEdit.Text?.Trim() ?? string.Empty;
        var filtered = string.IsNullOrEmpty(q)
            ? _glamDesigns
            : _glamDesigns.Where(d => d.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        if (filtered.Count == 0)
        {
            _glamListBox.AddChild(new Label
            {
                Text = _glamDesigns.Count == 0
                    ? L.T("plug.glam.none")
                    : L.T("plug.glam.no_match"),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = XivTheme.TextMuted
            });
            return;
        }

        foreach (var d in filtered.Take(80))
        {
            var captured = d;
            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 6);

            var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 1);
            var nameLbl = new Label
            {
                Text = captured.Name,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            nameLbl.AddThemeFontSizeOverride("font_size", 12);
            var subLbl = new Label
            {
                Text = captured.SummaryTag,
                Modulate = XivTheme.TextMuted,
                ClipText = true
            };
            subLbl.AddThemeFontSizeOverride("font_size", 10);
            col.AddChild(nameLbl);
            col.AddChild(subLbl);
            row.AddChild(col);

            var loadBtn = new Button { Text = L.T("plug.glam.load"), CustomMinimumSize = new Vector2(72, 28) };
            loadBtn.AddThemeFontSizeOverride("font_size", 11);
            XivTheme.StylePillActionButton(loadBtn);
            loadBtn.Pressed += () => ApplyGlamourerDesign(captured);
            row.AddChild(loadBtn);

            _glamListBox.AddChild(row);
        }
    }

    private void ImportBase64Input()
    {
        var parsed = GlamourerService.ParseBase64OrJson(_glamBase64Edit.Text);
        if (parsed is null)
        {
            StatusMessage?.Invoke(L.T("plug.glam.invalid"));
            return;
        }
        ApplyGlamourerDesign(parsed);
    }

    private void ApplyGlamourerDesign(GlamourerDesignEntry design)
    {
        if (_catalog is null || _palettes is null || _equipment is null)
            return;

        bool applyCust = _glamApplyCustCheck.ButtonPressed;
        bool applyEq = _glamApplyEquipCheck.ButtonPressed;
        GlamourerService.ApplyToState(design, _state, _catalog, _palettes, _equipment, applyCust, applyEq);
        GlamourerDesignApplied?.Invoke(design, applyCust, applyEq);
    }

    private void ExportBase64ToClipboard()
    {
        if (_catalog is null) return;
        string name = string.IsNullOrWhiteSpace(_glamSaveNameEdit.Text) ? "XivCharViewer Design" : _glamSaveNameEdit.Text.Trim();
        string b64 = GlamourerService.ExportBase64Design(
            _state, _catalog, name,
            includeCustomize: _glamApplyCustCheck.ButtonPressed,
            includeEquipment: _glamApplyEquipCheck.ButtonPressed);
        _glamBase64Edit.Text = b64;
        DisplayServer.ClipboardSet(b64);
        StatusMessage?.Invoke(L.T("plug.glam.copied"));
    }

    private void SaveCurrentAsGlamourerDesign()
    {
        if (_catalog is null) return;
        string targetDir = !string.IsNullOrWhiteSpace(_settings.GlamourerDesignsDirectory)
            ? _settings.GlamourerDesignsDirectory
            : Path.Combine(AppSettingsService.SettingsDirectory, "GlamourerDesigns");

        string name = string.IsNullOrWhiteSpace(_glamSaveNameEdit.Text)
            ? $"XivCharViewer_{DateTime.Now:yyyyMMdd_HHmmss}"
            : _glamSaveNameEdit.Text.Trim();

        try
        {
            string savedPath = GlamourerService.SaveDesignFile(targetDir, name, _state, _catalog);
            _settings.GlamourerDesignsDirectory = targetDir;
            AppSettingsService.Save(_settings);
            RefreshGlamourerDesigns();
            StatusMessage?.Invoke($"Preset Glamourer salvo: {Path.GetFileName(savedPath)}");
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke($"Erro ao salvar preset Glamourer: {ex.Message}");
        }
    }

    // =========================================================================
    // PENUMBRA COLLAPSIBLE SECTION
    // =========================================================================
    private void BuildPenumbraSection()
    {
        var outerCard = CreateCard();
        AddChild(outerCard);

        var outerVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        outerVbox.AddThemeConstantOverride("separation", 8);
        outerCard.AddChild(outerVbox);

        _penAccordionBtn = new Button
        {
            Text = "▾  Penumbra Mods",
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Clique para expandir ou minimizar a integração com Penumbra"
        };
        _penAccordionBtn.AddThemeFontSizeOverride("font_size", 12);
        _penAccordionBtn.Pressed += () =>
        {
            _penExpanded = !_penExpanded;
            UpdateAccordionHeaders();
        };
        outerVbox.AddChild(_penAccordionBtn);

        _penSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _penSection.AddThemeConstantOverride("separation", 8);
        outerVbox.AddChild(_penSection);

        var toggleVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        toggleVbox.AddThemeConstantOverride("separation", 4);
        _penSection.AddChild(toggleVbox);

        _penEnableToggle = new CheckButton
        {
            Text = L.T("plug.pen.enable"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _penEnableToggle.AddThemeFontSizeOverride("font_size", 12);
        _penEnableToggle.Toggled += pressed =>
        {
            _settings.EnablePenumbraIntegration = pressed;
            _penBody.Visible = pressed;
            AppSettingsService.Save(_settings);
            UpdateAccordionHeaders();
            ApplyPenumbraVfs();
        };
        toggleVbox.AddChild(_penEnableToggle);

        var hint = new Label
        {
            Text = L.T("plug.pen.hint"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        hint.AddThemeFontSizeOverride("font_size", 10);
        toggleVbox.AddChild(hint);

        _penBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _penBody.AddThemeConstantOverride("separation", 8);
        _penSection.AddChild(_penBody);

        var modsCard = CreateCard();
        _penBody.AddChild(modsCard);
        var modsVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        modsVbox.AddThemeConstantOverride("separation", 6);
        modsCard.AddChild(modsVbox);

        var header = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        header.AddThemeConstantOverride("separation", 6);
        var title = new Label
        {
            Text = L.T("plug.pen.title"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = XivTheme.TextGold
        };
        title.AddThemeFontSizeOverride("font_size", 12);
        header.AddChild(title);

        var refreshPenBtn = new Button { Text = "↻", CustomMinimumSize = new Vector2(30, 0) };
        XivTheme.StylePillActionButton(refreshPenBtn);
        refreshPenBtn.Pressed += () => RefreshPenumbraMods(applyVfs: true);
        header.AddChild(refreshPenBtn);

        _browsePenBtn = new Button { Text = L.T("plug.glam.folder") };
        _browsePenBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_browsePenBtn);
        _browsePenBtn.Pressed += () =>
        {
            if (_penDirDialog.Visible) return;
            _browsePenBtn.Disabled = true;
            if (!string.IsNullOrEmpty(_settings.PenumbraModsDirectory) && Directory.Exists(_settings.PenumbraModsDirectory))
                _penDirDialog.CurrentDir = _settings.PenumbraModsDirectory;
            _penDirDialog.PopupCentered(new Vector2I(720, 480));
        };
        header.AddChild(_browsePenBtn);
        modsVbox.AddChild(header);

        _penDirLabel = new Label
        {
            Text = "—",
            Modulate = XivTheme.TextMuted,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _penDirLabel.AddThemeFontSizeOverride("font_size", 10);
        modsVbox.AddChild(_penDirLabel);

        // Always show where imported .pmp mods are installed on disk + 1-click Open Folder button
        var installRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        installRow.AddThemeConstantOverride("separation", 6);
        string localModsDir = PenumbraModService.LocalImportedModsDirectory;
        _penInstallDirLabel = new Label
        {
            Text = L.F("plug.pen.install_dir", localModsDir),
            TooltipText = localModsDir,
            Modulate = XivTheme.TextMuted,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        _penInstallDirLabel.AddThemeFontSizeOverride("font_size", 10);
        installRow.AddChild(_penInstallDirLabel);

        var openModsDirBtn = new Button
        {
            Text = $"📂 {L.T("plug.pen.open_dir")}",
            TooltipText = L.T("plug.pen.open_dir.tip")
        };
        openModsDirBtn.AddThemeFontSizeOverride("font_size", 10);
        XivTheme.StylePillActionButton(openModsDirBtn);
        openModsDirBtn.Pressed += () =>
        {
            Directory.CreateDirectory(PenumbraModService.LocalImportedModsDirectory);
            OS.ShellOpen(PenumbraModService.LocalImportedModsDirectory);
        };
        installRow.AddChild(openModsDirBtn);
        modsVbox.AddChild(installRow);

        var actionRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        actionRow.AddThemeConstantOverride("separation", 6);

        _importPmpBtn = new Button
        {
            Text = L.T("plug.pen.import_pmp"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _importPmpBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(_importPmpBtn, highlighted: true);
        _importPmpBtn.Pressed += () =>
        {
            if (_isPmpDialogOpen || _pmpFileDialog.Visible) return;
            _isPmpDialogOpen = true;
            _importPmpBtn.Disabled = true;
            _pmpFileDialog.PopupCentered(new Vector2I(720, 480));
        };
        actionRow.AddChild(_importPmpBtn);

        var disableAllBtn = new Button
        {
            Text = L.T("plug.pen.disable_all")
        };
        disableAllBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(disableAllBtn);
        disableAllBtn.Pressed += () =>
        {
            _settings.EnabledPenumbraMods.Clear();
            AppSettingsService.Save(_settings);
            ApplyPenumbraVfs();
            RenderPenumbraList();
        };
        actionRow.AddChild(disableAllBtn);
        modsVbox.AddChild(actionRow);

        _penVfsSummaryLabel = new Label
        {
            Text = L.T("plug.pen.vanilla"),
            Modulate = XivTheme.AccentAether
        };
        _penVfsSummaryLabel.AddThemeFontSizeOverride("font_size", 11);
        modsVbox.AddChild(_penVfsSummaryLabel);

        var prioHint = new Label
        {
            Text = L.T("plug.pen.prio_hint"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted
        };
        prioHint.AddThemeFontSizeOverride("font_size", 9);
        modsVbox.AddChild(prioHint);

        _penSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("plug.pen.filter_ph"),
            ClearButtonEnabled = true
        };
        _penSearchEdit.TextChanged += _ => RenderPenumbraList();
        modsVbox.AddChild(_penSearchEdit);

        var penScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 300),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        modsVbox.AddChild(penScroll);

        _penListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _penListBox.AddThemeConstantOverride("separation", 5);
        penScroll.AddChild(_penListBox);
    }

    private void RefreshPenumbraMods(bool applyVfs)
    {
        _penMods = PenumbraModService.ScanMods(_settings.PenumbraModsDirectory);

        string dirDisplay = !string.IsNullOrWhiteSpace(_settings.PenumbraModsDirectory) && Directory.Exists(_settings.PenumbraModsDirectory)
            ? _settings.PenumbraModsDirectory
            : PenumbraModService.LocalImportedModsDirectory;

        _penDirLabel.Text = $"{_penMods.Count} mod(s) encontrado(s) • {dirDisplay}";
        _penDirLabel.TooltipText = dirDisplay;

        if (applyVfs)
            ApplyPenumbraVfs();
        RenderPenumbraList();
    }

    private void RenderPenumbraList()
    {
        foreach (Node child in _penListBox.GetChildren())
            child.QueueFree();

        string q = _penSearchEdit.Text?.Trim() ?? string.Empty;
        var enabledSet = new HashSet<string>(_settings.EnabledPenumbraMods, StringComparer.OrdinalIgnoreCase);

        // Show enabled mods first (in priority order), then remaining alphabetical mods
        var ordered = _penMods
            .Where(m => string.IsNullOrEmpty(q) ||
                        m.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        m.Author.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(m => enabledSet.Contains(m.FolderName))
            .ThenBy(m => enabledSet.Contains(m.FolderName) ? _settings.EnabledPenumbraMods.FindIndex(x => x.Equals(m.FolderName, StringComparison.OrdinalIgnoreCase)) : int.MaxValue)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Take(80)
            .ToList();

        if (ordered.Count == 0)
        {
            _penListBox.AddChild(new Label
            {
                Text = _penMods.Count == 0
                    ? L.T("plug.pen.none")
                    : L.T("plug.pen.no_match"),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = XivTheme.TextMuted
            });
            return;
        }

        foreach (var mod in ordered)
        {
            var captured = mod;
            int enabledIdx = _settings.EnabledPenumbraMods.FindIndex(x => x.Equals(captured.FolderName, StringComparison.OrdinalIgnoreCase));
            bool isEnabled = enabledIdx >= 0;
            bool isExpanded = _expandedModFolders.Contains(captured.FolderName);
            var affectedItems = ResolveAffectedItems(captured);
            var affectedHairs = captured.GetAffectedHairIds();
            bool hasDetails = captured.ConfigurableGroupCount > 0 || affectedItems.Count > 0 || affectedHairs.Count > 0;

            _lastVfs.ConflictsByMod.TryGetValue(captured.FolderName, out var conflictInfo);
            int totalConflicts = (conflictInfo?.FilesWon ?? 0) + (conflictInfo?.FilesOverridden ?? 0);

            var itemBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            itemBox.AddThemeConstantOverride("separation", 3);

            var topRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            topRow.AddThemeConstantOverride("separation", 4);

            string prioPrefix = isEnabled ? $"#{enabledIdx + 1} " : string.Empty;
            string conflictSuffix = (isEnabled && totalConflicts > 0) ? $" ⚡" : string.Empty;
            string conflictTip = (isEnabled && conflictInfo is not null && totalConflicts > 0)
                ? $"\nConflitos com: {string.Join(", ", conflictInfo.ConflictsWithMods)} (vence {conflictInfo.FilesWon}, sobrescrito {conflictInfo.FilesOverridden})"
                : string.Empty;

            var chk = new CheckBox
            {
                Text = $"{prioPrefix}{captured.Name}{conflictSuffix}",
                ButtonPressed = isEnabled,
                ClipText = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TooltipText = $"{captured.Name} {(string.IsNullOrEmpty(captured.Author) ? "" : $"por {captured.Author} ")}({captured.TotalFileCount} arquivos){conflictTip}"
            };
            chk.AddThemeFontSizeOverride("font_size", 11);
            chk.Toggled += pressed =>
            {
                _settings.EnabledPenumbraMods.RemoveAll(x => x.Equals(captured.FolderName, StringComparison.OrdinalIgnoreCase));
                if (pressed)
                    _settings.EnabledPenumbraMods.Insert(0, captured.FolderName);
                AppSettingsService.Save(_settings);
                ApplyPenumbraVfs();
                RenderPenumbraList();
            };
            topRow.AddChild(chk);

            if (isEnabled)
            {
                var upBtn = new Button { Text = "▲", CustomMinimumSize = new Vector2(24, 24), TooltipText = "Aumentar prioridade (sobrescreve mods abaixo)" };
                upBtn.AddThemeFontSizeOverride("font_size", 9);
                upBtn.Pressed += () => MoveModPriority(captured.FolderName, -1);
                topRow.AddChild(upBtn);

                var downBtn = new Button { Text = "▼", CustomMinimumSize = new Vector2(24, 24), TooltipText = "Diminuir prioridade" };
                downBtn.AddThemeFontSizeOverride("font_size", 9);
                downBtn.Pressed += () => MoveModPriority(captured.FolderName, +1);
                topRow.AddChild(downBtn);
            }

            if (hasDetails)
            {
                var optBtn = new Button
                {
                    Text = isExpanded ? "▾" : "⚙",
                    CustomMinimumSize = new Vector2(26, 24),
                    TooltipText = $"Opções ({captured.ConfigurableGroupCount}) • Itens/Cabelos ({affectedItems.Count + affectedHairs.Count})"
                };
                optBtn.AddThemeFontSizeOverride("font_size", 10);
                optBtn.Pressed += () =>
                {
                    if (!_expandedModFolders.Add(captured.FolderName))
                        _expandedModFolders.Remove(captured.FolderName);
                    RenderPenumbraList();
                };
                topRow.AddChild(optBtn);
            }

            if (captured.IsLocallyInstalled)
            {
                var delBtn = new Button
                {
                    Text = "🗑",
                    CustomMinimumSize = new Vector2(26, 24),
                    TooltipText = L.T("plug.pen.uninstall.tip")
                };
                delBtn.AddThemeFontSizeOverride("font_size", 11);
                delBtn.Pressed += () =>
                {
                    _pendingUninstallMod = captured;
                    _uninstallConfirmDialog.Title = L.T("plug.pen.uninstall.title");
                    _uninstallConfirmDialog.DialogText = L.F("plug.pen.uninstall.body", captured.Name, captured.ModDirectory);
                    _uninstallConfirmDialog.PopupCentered(new Vector2I(460, 150));
                };
                topRow.AddChild(delBtn);
            }

            itemBox.AddChild(topRow);

            // Expanded mod details: Changed Items / Hairstyles (with 1-click Equip/Apply) + Option groups (grouped by Penumbra PageNames)
            if (isExpanded && hasDetails)
            {
                var optCard = CreateCard();
                var optVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                optVbox.AddThemeConstantOverride("separation", 5);
                optCard.AddChild(optVbox);

                if (isEnabled && conflictInfo is not null && totalConflicts > 0)
                {
                    var cLbl = new Label
                    {
                        Text = L.F("plug.pen.conflicts", conflictInfo.FilesWon, conflictInfo.FilesOverridden, string.Join(", ", conflictInfo.ConflictsWithMods)),
                        AutowrapMode = TextServer.AutowrapMode.WordSmart,
                        Modulate = new Color(1.0f, 0.78f, 0.35f)
                    };
                    cLbl.AddThemeFontSizeOverride("font_size", 9);
                    optVbox.AddChild(cLbl);
                }

                if (affectedItems.Count > 0 || affectedHairs.Count > 0)
                {
                    var itemsHeader = new Label
                    {
                        Text = L.T("plug.pen.affected_items"),
                        Modulate = XivTheme.AccentAether,
                        ClipText = true
                    };
                    itemsHeader.AddThemeFontSizeOverride("font_size", 10);
                    optVbox.AddChild(itemsHeader);

                    foreach (int hairId in affectedHairs.Take(6))
                    {
                        int capHairId = hairId;
                        var hRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                        hRow.AddThemeConstantOverride("separation", 4);

                        var hLbl = new Label
                        {
                            Text = L.F("plug.pen.hair_item", capHairId),
                            SizeFlagsHorizontal = SizeFlags.ExpandFill,
                            ClipText = true,
                            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                            Modulate = XivTheme.TextPrimary
                        };
                        hLbl.AddThemeFontSizeOverride("font_size", 10);
                        hRow.AddChild(hLbl);

                        var hBtn = new Button { Text = L.T("plug.pen.apply_hair"), CustomMinimumSize = new Vector2(64, 22) };
                        hBtn.AddThemeFontSizeOverride("font_size", 10);
                        XivTheme.StylePillActionButton(hBtn, highlighted: true);
                        hBtn.Pressed += () => ApplyHairRequested?.Invoke(capHairId);
                        hRow.AddChild(hBtn);

                        optVbox.AddChild(hRow);
                    }

                    foreach (var eqItem in affectedItems.Take(6))
                    {
                        var capItem = eqItem;
                        var eqRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                        eqRow.AddThemeConstantOverride("separation", 4);

                        var eqLbl = new Label
                        {
                            Text = $"{capItem.Name} ({capItem.Slot.ToLocalizedName()})",
                            SizeFlagsHorizontal = SizeFlags.ExpandFill,
                            ClipText = true,
                            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                            Modulate = XivTheme.TextPrimary
                        };
                        eqLbl.AddThemeFontSizeOverride("font_size", 10);
                        eqRow.AddChild(eqLbl);

                        var eqBtn = new Button { Text = L.T("plug.pen.equip"), CustomMinimumSize = new Vector2(64, 22) };
                        eqBtn.AddThemeFontSizeOverride("font_size", 10);
                        XivTheme.StylePillActionButton(eqBtn, highlighted: true);
                        eqBtn.Pressed += () => EquipItemRequested?.Invoke(capItem);
                        eqRow.AddChild(eqBtn);

                        optVbox.AddChild(eqRow);
                    }
                }

                var configurableGroups = captured.Groups.Where(g => !g.IsFixedSingleOption).ToList();
                bool showPageHeaders = captured.PageNames.Count > 1 || configurableGroups.Select(g => g.Page).Distinct().Count() > 1;
                int lastPage = int.MinValue;

                foreach (var grp in configurableGroups.OrderBy(g => g.Page))
                {
                    if (showPageHeaders && grp.Page != lastPage)
                    {
                        lastPage = grp.Page;
                        string pageTitle = captured.PageNames.TryGetValue(grp.Page, out var pn) && !string.IsNullOrWhiteSpace(pn)
                            ? pn
                            : $"Página {grp.Page + 1}";
                        var pLbl = new Label
                        {
                            Text = $"── {pageTitle} ──",
                            Modulate = XivTheme.AccentAether,
                            ClipText = true
                        };
                        pLbl.AddThemeFontSizeOverride("font_size", 10);
                        optVbox.AddChild(pLbl);
                    }

                    var capGrp = grp;
                    var gLbl = new Label { Text = capGrp.Name, Modulate = XivTheme.TextGold, ClipText = true };
                    gLbl.AddThemeFontSizeOverride("font_size", 10);
                    if (!string.IsNullOrWhiteSpace(capGrp.Description))
                        gLbl.TooltipText = capGrp.Description;
                    optVbox.AddChild(gLbl);

                    var currentSelection = GetOrInitModGroupSelection(captured, capGrp);
                    if (capGrp.IsMultiSelect)
                    {
                        foreach (var opt in capGrp.Options)
                        {
                            var capOpt = opt;
                            var oChk = new CheckBox
                            {
                                Text = capOpt.Name,
                                ButtonPressed = currentSelection.Contains(capOpt.Name, StringComparer.OrdinalIgnoreCase),
                                ClipText = true
                            };
                            oChk.AddThemeFontSizeOverride("font_size", 10);
                            oChk.Toggled += p =>
                            {
                                var sel = GetOrInitModGroupSelection(captured, capGrp);
                                sel.RemoveAll(x => x.Equals(capOpt.Name, StringComparison.OrdinalIgnoreCase));
                                if (p) sel.Add(capOpt.Name);
                                AppSettingsService.Save(_settings);
                                if (isEnabled) ApplyPenumbraVfs();
                            };
                            optVbox.AddChild(oChk);
                        }
                    }
                    else
                    {
                        var dd = new OptionButton { ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                        int selIdx = 0;
                        for (int oi = 0; oi < capGrp.Options.Count; oi++)
                        {
                            dd.AddItem(capGrp.Options[oi].Name, oi);
                            if (currentSelection.Contains(capGrp.Options[oi].Name, StringComparer.OrdinalIgnoreCase))
                                selIdx = oi;
                        }
                        if (capGrp.Options.Count > 0)
                            dd.Select(selIdx);
                        dd.ItemSelected += idx =>
                        {
                            int ii = (int)idx;
                            if (ii < 0 || ii >= capGrp.Options.Count) return;
                            var sel = GetOrInitModGroupSelection(captured, capGrp);
                            sel.Clear();
                            sel.Add(capGrp.Options[ii].Name);
                            AppSettingsService.Save(_settings);
                            if (isEnabled) ApplyPenumbraVfs();
                        };
                        optVbox.AddChild(dd);
                    }
                }

                itemBox.AddChild(optCard);
            }

            _penListBox.AddChild(itemBox);
        }
    }

    private List<EquipmentItem> ResolveAffectedItems(PenumbraModInfo mod)
    {
        var list = new List<EquipmentItem>();
        if (_equipment is null)
            return list;

        var seen = new HashSet<uint>();
        foreach (var (modelId, slot) in mod.GetAffectedEquipmentTargets())
        {
            if (modelId == 0) continue; // Smallclothes e0000 is always active when unequipped
            foreach (var it in _equipment.GetItemsByModel(modelId, slot))
            {
                if (seen.Add(it.ItemId))
                    list.Add(it);
            }
        }
        return list;
    }

    private List<string> GetOrInitModGroupSelection(PenumbraModInfo mod, PenumbraOptionGroup grp)
    {
        if (!_settings.PenumbraModOptions.TryGetValue(mod.FolderName, out var modMap))
        {
            modMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            _settings.PenumbraModOptions[mod.FolderName] = modMap;
        }

        if (!modMap.TryGetValue(grp.Name, out var selected))
        {
            selected = new List<string>();
            if (grp.IsMultiSelect)
            {
                for (int bit = 0; bit < grp.Options.Count && bit < 32; bit++)
                {
                    if (((grp.DefaultSettings >> bit) & 1u) != 0)
                        selected.Add(grp.Options[bit].Name);
                }
            }
            else if (grp.Options.Count > 0)
            {
                int defIdx = (int)Math.Min(grp.DefaultSettings, (uint)(grp.Options.Count - 1));
                selected.Add(grp.Options[defIdx].Name);
            }
            modMap[grp.Name] = selected;
        }

        return selected;
    }

    private void MoveModPriority(string folderName, int delta)
    {
        int idx = _settings.EnabledPenumbraMods.FindIndex(x => x.Equals(folderName, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return;
        int next = Math.Clamp(idx + delta, 0, _settings.EnabledPenumbraMods.Count - 1);
        if (next == idx) return;

        var item = _settings.EnabledPenumbraMods[idx];
        _settings.EnabledPenumbraMods.RemoveAt(idx);
        _settings.EnabledPenumbraMods.Insert(next, item);
        AppSettingsService.Save(_settings);
        ApplyPenumbraVfs();
        RenderPenumbraList();
    }

    private void ApplyPenumbraVfs()
    {
        if (!_settings.EnablePenumbraIntegration || _settings.EnabledPenumbraMods.Count == 0)
        {
            _lastVfs = new PenumbraVfsState();
            _penVfsSummaryLabel.Text = _settings.EnablePenumbraIntegration
                ? L.T("plug.pen.vanilla")
                : L.T("plug.pen.disabled");
            PenumbraVfsChanged?.Invoke(_lastVfs, _penVfsSummaryLabel.Text);
            return;
        }

        var vfs = PenumbraModService.BuildVfsState(
            _penMods,
            _settings.EnabledPenumbraMods,
            _settings.PenumbraModOptions);
        _lastVfs = vfs;

        int activeCount = _settings.EnabledPenumbraMods.Count(f => _penMods.Any(m => m.FolderName.Equals(f, StringComparison.OrdinalIgnoreCase)));
        string manipText = vfs.TotalManipulationCount > 0 ? $" • {vfs.TotalManipulationCount} manip(s)" : string.Empty;
        string summary = L.F("plug.pen.summary", activeCount, vfs.TotalFileCount, manipText);
        _penVfsSummaryLabel.Text = summary;
        PenumbraVfsChanged?.Invoke(vfs, summary);
    }

    private void BuildDialogs()
    {
        _glamDirDialog = new FileDialog
        {
            Title = "Selecionar pasta de Designs do Glamourer",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenDir,
            UseNativeDialog = true
        };
        _glamDirDialog.DirSelected += dir =>
        {
            _settings.GlamourerDesignsDirectory = dir;
            AppSettingsService.Save(_settings);
            RefreshGlamourerDesigns();
        };
        AddChild(_glamDirDialog);

        _penDirDialog = new FileDialog
        {
            Title = "Selecionar pasta raiz de Mods do Penumbra",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenDir,
            UseNativeDialog = true
        };
        _penDirDialog.DirSelected += dir =>
        {
            _browsePenBtn.Disabled = false;
            _settings.PenumbraModsDirectory = dir;
            AppSettingsService.Save(_settings);
            RefreshPenumbraMods(applyVfs: _settings.EnablePenumbraIntegration);
        };
        _penDirDialog.Canceled += () => _browsePenBtn.Disabled = false;
        _penDirDialog.VisibilityChanged += () => { if (!_penDirDialog.Visible) _browsePenBtn.Disabled = false; };
        AddChild(_penDirDialog);

        _pmpFileDialog = new FileDialog
        {
            Title = "Importar Pacote de Mod Penumbra (.pmp)",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Filters = ["*.pmp ; Penumbra Mod Package (*.pmp)", "*.zip ; Arquivo ZIP de Mod (*.zip)"],
            UseNativeDialog = true
        };
        void UnlockImportBtn()
        {
            _isPmpDialogOpen = false;
            _importPmpBtn.Disabled = false;
        }
        _pmpFileDialog.Canceled += UnlockImportBtn;
        _pmpFileDialog.VisibilityChanged += () => { if (!_pmpFileDialog.Visible) UnlockImportBtn(); };
        _pmpFileDialog.FileSelected += path =>
        {
            try
            {
                var imported = PenumbraModService.ImportPmpArchive(path);
                if (imported is null)
                {
                    StatusMessage?.Invoke("Arquivo .pmp inválido (meta.json não encontrado).");
                    return;
                }

                if (!_settings.EnabledPenumbraMods.Contains(imported.FolderName, StringComparer.OrdinalIgnoreCase))
                    _settings.EnabledPenumbraMods.Insert(0, imported.FolderName);
                _expandedModFolders.Add(imported.FolderName);
                AppSettingsService.Save(_settings);
                RefreshPenumbraMods(applyVfs: _settings.EnablePenumbraIntegration);
                StatusMessage?.Invoke($"Mod Penumbra importado e ativado: {imported.Name} ({imported.TotalFileCount} arquivos)");
            }
            catch (Exception ex)
            {
                StatusMessage?.Invoke($"Erro ao importar .pmp: {ex.Message}");
            }
            finally
            {
                UnlockImportBtn();
            }
        };
        AddChild(_pmpFileDialog);

        _uninstallConfirmDialog = new ConfirmationDialog
        {
            Title = L.T("plug.pen.uninstall.title")
        };
        _uninstallConfirmDialog.Confirmed += () =>
        {
            var target = _pendingUninstallMod;
            _pendingUninstallMod = null;
            if (target is null) return;

            if (PenumbraModService.UninstallModToRecycleBin(target, out var err))
            {
                _settings.EnabledPenumbraMods.RemoveAll(x => x.Equals(target.FolderName, StringComparison.OrdinalIgnoreCase));
                _settings.PenumbraModOptions.Remove(target.FolderName);
                _expandedModFolders.Remove(target.FolderName);
                AppSettingsService.Save(_settings);
                RefreshPenumbraMods(applyVfs: _settings.EnablePenumbraIntegration);
                StatusMessage?.Invoke(L.F("plug.pen.uninstalled", target.Name));
            }
            else
            {
                StatusMessage?.Invoke(L.F("plug.pen.uninstall_err", err ?? "Unknown error"));
            }
        };
        _uninstallConfirmDialog.Canceled += () => _pendingUninstallMod = null;
        AddChild(_uninstallConfirmDialog);
    }

    private static PanelContainer CreateCard()
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.11f, 0.17f, 0.92f),
            BorderColor = XivTheme.GoldBorderSoft,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 9,
            ContentMarginRight = 9,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        });
        return card;
    }
}
