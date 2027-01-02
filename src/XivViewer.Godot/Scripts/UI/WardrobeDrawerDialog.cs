using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

/// <summary>
/// Visual Wardrobe ("Armário de Looks") modal opened from the top toolbar:
/// displays saved complete looks (Appearance + Glamour + Pose + GPose Studio) as a searchable
/// thumbnail card grid with 1-click loading, granular scope toggles, save/update/duplicate/delete.
/// </summary>
public sealed partial class WardrobeDrawerDialog : PanelContainer
{
    public event Action<string>? SaveNewLookRequested;
    public event Action<string, WardrobeLoadScope>? LoadLookRequested;
    public event Action<string, string>? UpdateLookRequested;
    public event Action<string>? DuplicateLookRequested;
    public event Action<string>? DeleteLookRequested;

    private LineEdit _searchEdit = null!;
    private LineEdit _saveNameEdit = null!;
    private CheckBox _scopeAppearanceCheck = null!;
    private CheckBox _scopeEquipmentCheck = null!;
    private CheckBox _scopePoseCheck = null!;
    private CheckBox _scopeStudioCheck = null!;
    private GridContainer _grid = null!;
    private Label _countLbl = null!;
    private Label _emptyLbl = null!;
    private List<WardrobeLookEntry> _allLooks = [];

    public WardrobeDrawerDialog()
    {
        Visible = false;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.04f, 0.07f, 0.86f)
        });

        BuildUI();
    }

    public void OpenAndRefresh()
    {
        RefreshLooks();
        Visible = true;
    }

    public void RefreshLooks()
    {
        _allLooks = WardrobeService.ListLooks();
        RebuildGrid();
    }

    private void BuildUI()
    {
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 68);
        margin.AddThemeConstantOverride("margin_right", 68);
        margin.AddThemeConstantOverride("margin_top", 38);
        margin.AddThemeConstantOverride("margin_bottom", 38);
        AddChild(margin);

        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", XivTheme.CreateInspectorDrawerBox());
        margin.AddChild(card);

        var root = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 10);
        card.AddChild(root);

        // Header
        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 10);
        hdr.AddChild(new ColorRect { Color = XivTheme.AccentGold, CustomMinimumSize = new Vector2(3, 24) });
        var titleLbl = new Label { Text = L.T("ward.title"), SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = XivTheme.TextGold };
        titleLbl.AddThemeFontSizeOverride("font_size", 16);
        _countLbl = new Label { Text = "", Modulate = XivTheme.TextMuted };
        _countLbl.AddThemeFontSizeOverride("font_size", 12);
        var folderBtn = new Button { Text = L.T("studio.preset.folder"), CustomMinimumSize = new Vector2(72, 28) };
        folderBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(folderBtn);
        folderBtn.Pressed += () =>
        {
            string dir = WardrobeService.GetDefaultWardrobeDirectory();
            Directory.CreateDirectory(dir);
            OS.ShellOpen(dir);
        };
        var closeBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(32, 28) };
        closeBtn.Pressed += () => Visible = false;

        hdr.AddChild(titleLbl);
        hdr.AddChild(_countLbl);
        hdr.AddChild(folderBtn);
        hdr.AddChild(closeBtn);
        root.AddChild(hdr);
        root.AddChild(new HSeparator());

        // Save Current Look bar + Search filter
        var topControls = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        topControls.AddThemeConstantOverride("separation", 10);

        _saveNameEdit = new LineEdit
        {
            PlaceholderText = L.T("ward.save_ph"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _saveNameEdit.AddThemeFontSizeOverride("font_size", 12);
        _saveNameEdit.TextSubmitted += _ => TriggerSaveNewLook();

        var saveBtn = new Button
        {
            Text = L.T("ward.save_btn"),
            CustomMinimumSize = new Vector2(170, 30)
        };
        saveBtn.AddThemeFontSizeOverride("font_size", 12);
        XivTheme.StylePillActionButton(saveBtn, highlighted: true);
        saveBtn.Pressed += TriggerSaveNewLook;

        _searchEdit = new LineEdit
        {
            PlaceholderText = L.T("ward.search_ph"),
            ClearButtonEnabled = true,
            CustomMinimumSize = new Vector2(240, 0)
        };
        _searchEdit.AddThemeFontSizeOverride("font_size", 12);
        _searchEdit.TextChanged += _ => RebuildGrid();

        topControls.AddChild(_saveNameEdit);
        topControls.AddChild(saveBtn);
        topControls.AddChild(_searchEdit);
        root.AddChild(topControls);

        // Granular Load Scope bar
        var scopeBar = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scopeBar.AddThemeConstantOverride("separation", 14);
        var scopeLbl = new Label { Text = L.T("ward.scope_lbl"), Modulate = XivTheme.TextGold };
        scopeLbl.AddThemeFontSizeOverride("font_size", 12);
        _scopeAppearanceCheck = MakeScopeCheck(L.T("ward.scope.appearance"));
        _scopeEquipmentCheck = MakeScopeCheck(L.T("ward.scope.equipment"));
        _scopePoseCheck = MakeScopeCheck(L.T("ward.scope.pose"));
        _scopeStudioCheck = MakeScopeCheck(L.T("ward.scope.studio"));
        scopeBar.AddChild(scopeLbl);
        scopeBar.AddChild(_scopeAppearanceCheck);
        scopeBar.AddChild(_scopeEquipmentCheck);
        scopeBar.AddChild(_scopePoseCheck);
        scopeBar.AddChild(_scopeStudioCheck);
        root.AddChild(scopeBar);

        root.AddChild(new HSeparator());

        // Scrollable Thumbnail Grid
        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        root.AddChild(scroll);

        var gridWrap = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        gridWrap.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(gridWrap);

        _emptyLbl = new Label
        {
            Text = L.T("ward.empty"),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = XivTheme.TextMuted,
            Visible = false
        };
        _emptyLbl.AddThemeFontSizeOverride("font_size", 13);
        gridWrap.AddChild(_emptyLbl);

        _grid = new GridContainer
        {
            Columns = 4,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _grid.AddThemeConstantOverride("h_separation", 12);
        _grid.AddThemeConstantOverride("v_separation", 12);
        gridWrap.AddChild(_grid);
    }

    private void TriggerSaveNewLook()
    {
        string name = _saveNameEdit.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            name = $"Look_{DateTime.Now:yyyyMMdd_HHmm}";
        _saveNameEdit.Text = string.Empty;
        SaveNewLookRequested?.Invoke(name);
    }

    private WardrobeLoadScope ReadSelectedScope()
    {
        var scope = WardrobeLoadScope.None;
        if (_scopeAppearanceCheck.ButtonPressed) scope |= WardrobeLoadScope.Appearance;
        if (_scopeEquipmentCheck.ButtonPressed) scope |= WardrobeLoadScope.Equipment;
        if (_scopePoseCheck.ButtonPressed) scope |= WardrobeLoadScope.Pose;
        if (_scopeStudioCheck.ButtonPressed) scope |= WardrobeLoadScope.Studio;
        return scope == WardrobeLoadScope.None ? WardrobeLoadScope.All : scope;
    }

    private void RebuildGrid()
    {
        foreach (Node child in _grid.GetChildren())
            child.QueueFree();

        string q = _searchEdit.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _allLooks
            : _allLooks.Where(l =>
                l.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                l.RaceSummary.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _countLbl.Text = L.F("ward.count", filtered.Count);
        _emptyLbl.Visible = filtered.Count == 0;
        _grid.Visible = filtered.Count > 0;

        foreach (var entry in filtered)
            _grid.AddChild(BuildLookCard(entry));
    }

    private PanelContainer BuildLookCard(WardrobeLookEntry entry)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = XivTheme.SurfaceCard,
            BorderColor = XivTheme.GoldBorderSoft,
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 8
        });

        var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 6);
        card.AddChild(vbox);

        // Thumbnail frame
        var thumbFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, 210),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipContents = true
        };
        thumbFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.13f, 1f),
            BorderColor = XivTheme.GoldBorderSoft,
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6
        });

        if (File.Exists(entry.ThumbnailPath))
        {
            var img = Image.LoadFromFile(entry.ThumbnailPath);
            if (img is not null && !img.IsEmpty())
            {
                thumbFrame.AddChild(new TextureRect
                {
                    Texture = ImageTexture.CreateFromImage(img),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    SizeFlagsVertical = SizeFlags.ExpandFill
                });
            }
        }
        vbox.AddChild(thumbFrame);

        var nameLbl = new Label
        {
            Text = entry.Name,
            Modulate = XivTheme.TextGold,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(nameLbl);

        var subLbl = new Label
        {
            Text = $"{entry.RaceSummary} • {entry.SavedUtc.ToLocalTime():dd/MM HH:mm}",
            Modulate = XivTheme.TextMuted,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        subLbl.AddThemeFontSizeOverride("font_size", 10);
        vbox.AddChild(subLbl);

        var btnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        btnRow.AddThemeConstantOverride("separation", 4);

        var loadBtn = new Button
        {
            Text = L.T("studio.preset.load"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 26)
        };
        loadBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(loadBtn, highlighted: true);
        loadBtn.Pressed += () =>
        {
            LoadLookRequested?.Invoke(entry.JsonPath, ReadSelectedScope());
            Visible = false;
        };

        var updateBtn = new Button
        {
            Text = "↻",
            TooltipText = L.T("ward.update_tip"),
            CustomMinimumSize = new Vector2(28, 26)
        };
        updateBtn.AddThemeFontSizeOverride("font_size", 12);
        XivTheme.StylePillActionButton(updateBtn);
        updateBtn.Pressed += () => UpdateLookRequested?.Invoke(entry.JsonPath, entry.Name);

        var dupBtn = new Button
        {
            Text = "⧉",
            TooltipText = L.T("ward.dup_tip"),
            CustomMinimumSize = new Vector2(28, 26)
        };
        dupBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(dupBtn);
        dupBtn.Pressed += () => DuplicateLookRequested?.Invoke(entry.JsonPath);

        var delBtn = new Button
        {
            Text = "✕",
            TooltipText = L.T("studio.preset.delete"),
            CustomMinimumSize = new Vector2(28, 26)
        };
        delBtn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(delBtn);
        delBtn.Pressed += () => DeleteLookRequested?.Invoke(entry.JsonPath);

        btnRow.AddChild(loadBtn);
        btnRow.AddChild(updateBtn);
        btnRow.AddChild(dupBtn);
        btnRow.AddChild(delBtn);
        vbox.AddChild(btnRow);

        return card;
    }

    private static CheckBox MakeScopeCheck(string text)
    {
        var cb = new CheckBox { Text = text, ButtonPressed = true };
        cb.AddThemeFontSizeOverride("font_size", 11);
        return cb;
    }
}
