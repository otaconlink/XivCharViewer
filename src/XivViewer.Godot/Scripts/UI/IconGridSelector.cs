using Godot;
using XivViewer.Core.Services;
using XivViewer.Godot.Rendering;

namespace XivViewer.Godot.UI;

/// <summary>
/// Collapsible FFXIV visual option selector (Faces, Hairstyles, Tails/Ears):
/// - Header row with current thumbnail preview, expand/collapse button, and direct number input.
/// - Expandable grid of thumbnails with the corresponding number displayed underneath each tile.
/// - Supports either 1-based display numbering OR internal game database IDs (e.g. Glamourer hair IDs).
/// </summary>
public sealed partial class IconGridSelector : VBoxContainer
{
    public event Action<int>? OptionSelected;

    private readonly string _baseTitle;
    private readonly bool _useOptionIdAsNumber;
    private readonly TextureRect _headerThumb;
    private readonly Button _toggleButton;
    private readonly SpinBox _numberInput;
    private readonly PanelContainer _drawerPanel;
    private readonly VBoxContainer _drawerContent;
    private readonly ScrollContainer _scroll;
    private readonly GridContainer _grid;

    private readonly List<CustomizeOption> _options = new();
    private readonly List<Button> _tileButtons = new();
    private readonly int _tileSize;
    private int _selectedIndex; // 0-based index into _options
    private bool _suppressSpin;

    private static readonly Dictionary<uint, ImageTexture?> _godotIconCache = new();

    public IconGridSelector(
        string title,
        int columns = 4,
        int tileSize = 68,
        int maxHeight = 260,
        bool useOptionIdAsNumber = false)
    {
        _baseTitle = title;
        _useOptionIdAsNumber = useOptionIdAsNumber;
        _tileSize = tileSize;
        AddThemeConstantOverride("separation", 6);

        // === HEADER ROW: [Mini Preview] [Toggle Button] [# Number Input] ===
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 6);
        AddChild(headerRow);

        var thumbFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(36, 36)
        };
        thumbFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.075f, 0.125f),
            BorderColor = XivTheme.GoldBorder,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 2,
            ContentMarginRight = 2,
            ContentMarginTop = 2,
            ContentMarginBottom = 2
        });
        headerRow.AddChild(thumbFrame);

        _headerThumb = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(32, 32)
        };
        thumbFrame.AddChild(_headerThumb);

        _toggleButton = new Button
        {
            Text = $"{_baseTitle}  ▾",
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = L.T("grid.toggle.tip")
        };
        _toggleButton.Pressed += ToggleDrawer;
        headerRow.AddChild(_toggleButton);

        _numberInput = new SpinBox
        {
            MinValue = 1,
            MaxValue = 1,
            Value = 1,
            Step = 1,
            Rounded = true,
            Prefix = "#",
            CustomMinimumSize = new Vector2(76, 0),
            TooltipText = _useOptionIdAsNumber
                ? L.T("grid.num.id_tip")
                : L.T("grid.num.idx_tip")
        };
        _numberInput.ValueChanged += OnNumberInputChanged;
        var spinEdit = _numberInput.GetLineEdit();
        spinEdit.FocusMode = FocusModeEnum.Click; // Keep D-Pad Up/Down flowing smoothly without trapping inside SpinBox
        spinEdit.TextSubmitted += text =>
        {
            if (int.TryParse(text.Replace("#", "").Trim(), out int num))
                SelectByNumber(num, notify: true, scrollIntoView: true, stepDirection: 0);
        };
        headerRow.AddChild(_numberInput);

        // === COLLAPSIBLE DRAWER ===
        _drawerPanel = new PanelContainer
        {
            Visible = false
        };
        _drawerPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.075f, 0.125f, 0.96f),
            BorderColor = XivTheme.GoldBorderSoft,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5
        });
        AddChild(_drawerPanel);

        _drawerContent = new VBoxContainer();
        _drawerContent.AddThemeConstantOverride("separation", 6);
        _drawerPanel.AddChild(_drawerContent);

        _scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, maxHeight),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        _drawerContent.AddChild(_scroll);

        _grid = new GridContainer
        {
            Columns = columns,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _grid.AddThemeConstantOverride("h_separation", 6);
        _grid.AddThemeConstantOverride("v_separation", 6);
        _scroll.AddChild(_grid);
    }

    /// <summary>
    /// Inserts an optional control (such as a filter checkbox) at the top of the collapsible drawer.
    /// </summary>
    public void AddDrawerHeaderControl(Control control)
    {
        _drawerContent.AddChild(control);
        _drawerContent.MoveChild(control, 0);
    }

    public void SetTitleOverride(string title)
    {
        _toggleButton.SetMeta("custom_title", title);
        UpdateHeader();
    }

    public void SetOptions(List<CustomizeOption> options, int selectedId, CharacterCatalog catalog, int? overrideHeight = null)
    {
        _options.Clear();
        _options.AddRange(_useOptionIdAsNumber ? options.OrderBy(o => o.Id) : options);

        foreach (Node child in _grid.GetChildren())
            child.QueueFree();
        _tileButtons.Clear();

        if (overrideHeight.HasValue)
            _scroll.CustomMinimumSize = new Vector2(0, overrideHeight.Value);

        _selectedIndex = Math.Max(0, _options.FindIndex(o => o.Id == selectedId));

        for (int i = 0; i < _options.Count; i++)
        {
            int idx = i;
            var opt = _options[i];
            int displayNumber = _useOptionIdAsNumber ? opt.Id : i + 1;
            var iconTex = GetOrLoadIcon(opt.IconId, catalog);

            var btn = new Button
            {
                CustomMinimumSize = new Vector2(_tileSize + 8, _tileSize + 24),
                FocusMode = FocusModeEnum.All,
                TooltipText = opt.IsUnlockable
                    ? L.F("grid.unlockable.tip", opt.Id)
                    : $"ID #{opt.Id}"
            };

            var tileLayout = new VBoxContainer
            {
                MouseFilter = MouseFilterEnum.Ignore
            };
            tileLayout.SetAnchorsPreset(LayoutPreset.FullRect);
            tileLayout.AddThemeConstantOverride("separation", 2);
            btn.AddChild(tileLayout);

            var iconRect = new TextureRect
            {
                Texture = iconTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(_tileSize, _tileSize),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore
            };
            tileLayout.AddChild(iconRect);

            var numLabel = new Label
            {
                Text = opt.IsUnlockable ? $"{displayNumber} ★" : displayNumber.ToString(),
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
                Modulate = opt.IsUnlockable
                    ? new Color(1f, 0.88f, 0.48f)
                    : new Color(0.90f, 0.92f, 0.96f)
            };
            numLabel.AddThemeFontSizeOverride("font_size", 11);
            tileLayout.AddChild(numLabel);

            ApplyTileStyle(btn, idx == _selectedIndex);
            btn.Pressed += () => SelectIndex(idx, notify: true, scrollIntoView: false);
            _grid.AddChild(btn);
            _tileButtons.Add(btn);
        }

        _suppressSpin = true;
        if (_useOptionIdAsNumber && _options.Count > 0)
        {
            _numberInput.MinValue = _options.Min(o => o.Id);
            _numberInput.MaxValue = _options.Max(o => o.Id);
            _numberInput.Value = _options[_selectedIndex].Id;
        }
        else
        {
            _numberInput.MinValue = 1;
            _numberInput.MaxValue = Math.Max(1, _options.Count);
            _numberInput.Value = _selectedIndex + 1;
        }
        _suppressSpin = false;

        UpdateHeader(catalog);
    }

    private void OnNumberInputChanged(double value)
    {
        if (_suppressSpin || _options.Count == 0)
            return;

        int typed = (int)Math.Round(value);
        int currentNumber = _useOptionIdAsNumber ? _options[_selectedIndex].Id : _selectedIndex + 1;
        int dir = Math.Sign(typed - currentNumber);

        // If user clicked the SpinBox +/- arrows (delta of +/-1), step cleanly to the next/previous valid option
        if (_useOptionIdAsNumber && Math.Abs(typed - currentNumber) == 1)
        {
            int exactIdx = _options.FindIndex(o => o.Id == typed);
            if (exactIdx >= 0)
                SelectIndex(exactIdx, notify: true, scrollIntoView: true);
            else
                SelectIndex(Math.Clamp(_selectedIndex + dir, 0, _options.Count - 1), notify: true, scrollIntoView: true);
            return;
        }

        SelectByNumber(typed, notify: true, scrollIntoView: true, stepDirection: dir);
    }

    private void SelectByNumber(int targetNumber, bool notify, bool scrollIntoView, int stepDirection)
    {
        if (_options.Count == 0)
            return;

        if (!_useOptionIdAsNumber)
        {
            int clampedIdx = Math.Clamp(targetNumber - 1, 0, _options.Count - 1);
            SelectIndex(clampedIdx, notify, scrollIntoView);
            return;
        }

        // Exact match by internal game ID first (e.g. Glamourer hair ID 105, 135, 167...)
        int exact = _options.FindIndex(o => o.Id == targetNumber);
        if (exact >= 0)
        {
            SelectIndex(exact, notify, scrollIntoView);
            return;
        }

        // Otherwise snap to nearest valid ID (respecting direction if stepping)
        int bestIdx = 0;
        int bestDist = int.MaxValue;
        for (int i = 0; i < _options.Count; i++)
        {
            int dist = Math.Abs(_options[i].Id - targetNumber);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIdx = i;
            }
        }
        SelectIndex(bestIdx, notify, scrollIntoView);
    }

    private void SelectIndex(int newIndex, bool notify, bool scrollIntoView)
    {
        if (newIndex < 0 || newIndex >= _options.Count)
            return;

        if (_selectedIndex >= 0 && _selectedIndex < _tileButtons.Count)
            ApplyTileStyle(_tileButtons[_selectedIndex], isSelected: false);

        _selectedIndex = newIndex;

        if (_selectedIndex >= 0 && _selectedIndex < _tileButtons.Count)
        {
            ApplyTileStyle(_tileButtons[_selectedIndex], isSelected: true);
            if (scrollIntoView && _drawerPanel.Visible)
                _scroll.EnsureControlVisible(_tileButtons[_selectedIndex]);
        }

        _suppressSpin = true;
        _numberInput.Value = _useOptionIdAsNumber ? _options[_selectedIndex].Id : _selectedIndex + 1;
        _suppressSpin = false;

        UpdateHeader();

        if (notify)
            OptionSelected?.Invoke(_options[_selectedIndex].Id);
    }

    public bool IsOpen => _drawerPanel.Visible;

    /// <summary>
    /// Closes the thumbnail drawer if expanded and returns D-Pad focus cleanly to its toggle button.
    /// </summary>
    public bool CloseAndRefocus()
    {
        if (!_drawerPanel.Visible)
            return false;

        _drawerPanel.Visible = false;
        UpdateHeader();
        _toggleButton.GrabFocus();
        return true;
    }

    private void ToggleDrawer()
    {
        _drawerPanel.Visible = !_drawerPanel.Visible;
        UpdateHeader();

        if (_drawerPanel.Visible && _selectedIndex >= 0 && _selectedIndex < _tileButtons.Count)
        {
            var targetBtn = _tileButtons[_selectedIndex];
            Callable.From(() =>
            {
                if (!IsInstanceValid(targetBtn)) return;
                _scroll.EnsureControlVisible(targetBtn);
                if (InputModeManager.IsGamepad)
                    targetBtn.GrabFocus();
            }).CallDeferred();
        }
    }

    private void UpdateHeader(CharacterCatalog? catalog = null)
    {
        string title = _toggleButton.HasMeta("custom_title")
            ? _toggleButton.GetMeta("custom_title").AsString()
            : _baseTitle;
        string arrow = _drawerPanel.Visible ? "▴" : "▾";
        _toggleButton.Text = $"{title} ({_options.Count})  {arrow}";

        if (_selectedIndex >= 0 && _selectedIndex < _options.Count)
        {
            uint iconId = _options[_selectedIndex].IconId;
            if (_godotIconCache.TryGetValue(iconId, out var cached))
                _headerThumb.Texture = cached;
            else if (catalog is not null)
                _headerThumb.Texture = GetOrLoadIcon(iconId, catalog);
        }
    }

    private static ImageTexture? GetOrLoadIcon(uint iconId, CharacterCatalog catalog)
    {
        if (iconId == 0)
            return null;

        if (_godotIconCache.TryGetValue(iconId, out var cached))
            return cached;

        var decoded = catalog.DecodeIcon(iconId);
        var tex = TextureBuilder.CreateTexture(decoded);
        _godotIconCache[iconId] = tex;
        return tex;
    }

    private static void ApplyTileStyle(Button btn, bool isSelected)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = isSelected ? new Color(0.13f, 0.21f, 0.35f) : new Color(0.09f, 0.12f, 0.19f),
            BorderColor = isSelected ? XivTheme.AccentGold : XivTheme.GoldBorderSoft,
            BorderWidthLeft = isSelected ? 2 : 1,
            BorderWidthRight = isSelected ? 2 : 1,
            BorderWidthTop = isSelected ? 2 : 1,
            BorderWidthBottom = isSelected ? 2 : 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 3,
            ContentMarginRight = 3,
            ContentMarginTop = 3,
            ContentMarginBottom = 3
        };

        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BorderColor = isSelected ? XivTheme.TextGold : XivTheme.AccentAether;

        var focus = (StyleBoxFlat)normal.Duplicate();
        focus.BgColor = isSelected ? new Color(0.18f, 0.28f, 0.45f) : new Color(0.15f, 0.22f, 0.34f);
        focus.BorderColor = XivTheme.AccentAether;
        focus.BorderWidthLeft = 2;
        focus.BorderWidthRight = 2;
        focus.BorderWidthTop = 2;
        focus.BorderWidthBottom = 2;

        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", normal);
        btn.AddThemeStyleboxOverride("focus", focus);
    }
}
