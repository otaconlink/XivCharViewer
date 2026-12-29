using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;
using XivViewer.Godot.Rendering;

namespace XivViewer.Godot.UI;

/// <summary>
/// MVP 2 Glamour / Equipment panel:
/// - 5 Equipment Slots (Head, Body, Hands, Legs, Feet) with live search & official FFXIV item icons.
/// - 2-Channel Dye selection backed by all 126 official FFXIV Stains.
/// </summary>
public sealed partial class GlamourPanel : VBoxContainer
{
    public event Action? GlamourChanged;
    public event Action<bool>? VisorToggled;

    private EquipmentCatalog? _equipment;
    private CharacterCatalog? _icons;
    private GmpService? _gmp;
    private CharacterState _state = new();

    private readonly Dictionary<EquipmentSlot, SlotRowWidgets> _slotWidgets = new();
    private Label _summaryLabel = null!;
    private Button? _visorBtn;

    // Dawntrail 7.0+ Facewear (Glasses) slot widgets
    private TextureRect _facewearIcon = null!;
    private Label _facewearNameLabel = null!;
    private Button _facewearClearBtn = null!;
    private bool _pickerIsFacewear;

    // Inline Complete Armor Set Picker Drawer (equips all matching slots at once)
    private Button _openSetsBtn = null!;
    private PanelContainer _setPickerPanel = null!;
    private LineEdit _setSearchEdit = null!;
    private CheckBox _setOnlyCompatCheck = null!;
    private VBoxContainer _setResultsBox = null!;

    // Inline Item Search Drawer
    private PanelContainer _itemPickerPanel = null!;
    private Label _itemPickerTitle = null!;
    private LineEdit _itemSearchEdit = null!;
    private CheckBox _onlyCompatibleCheck = null!;
    private VBoxContainer _itemResultsBox = null!;
    private EquipmentSlot _activePickerSlot = EquipmentSlot.Body;

    // Inline Dye Picker Drawer
    private PanelContainer _dyePickerPanel = null!;
    private Label _dyePickerTitle = null!;
    private LineEdit _dyeSearchEdit = null!;
    private GridContainer _dyeGrid = null!;
    private EquipmentSlot _activeDyeSlot = EquipmentSlot.Body;
    private int _activeDyeChannel = 1; // 1 or 2
    private Control? _lastOpenerControl;

    private static readonly Dictionary<uint, ImageTexture?> _itemIconCache = new();

    private sealed class SlotRowWidgets
    {
        public required TextureRect Icon { get; init; }
        public required Label ItemName { get; init; }
        public required Button ClearBtn { get; init; }
        public required Button Dye1Btn { get; init; }
        public required Panel Dye1Swatch { get; init; }
        public required Button Dye2Btn { get; init; }
        public required Panel Dye2Swatch { get; init; }
    }

    public GlamourPanel()
    {
        AddThemeConstantOverride("separation", 10);
        BuildUI();
    }

    public void Initialize(EquipmentCatalog equipment, CharacterCatalog iconCatalog, CharacterState state, GmpService? gmp = null)
    {
        _equipment = equipment;
        _icons = iconCatalog;
        _gmp = gmp;
        _state = state;

        _equipment.EnsureLoaded();
        UpdateSummaryLabel();
        RefreshAllSlotCards();
    }

    public void RefreshFromState()
    {
        UpdateSummaryLabel();
        RefreshAllSlotCards();
    }

    public bool CloseOpenDrawers()
    {
        if (CloseExtraOpenDrawers())
            return true;
        if (_setPickerPanel.Visible)
        {
            _setPickerPanel.Visible = false;
            RefocusLastOpener();
            return true;
        }
        if (_itemPickerPanel.Visible)
        {
            _itemPickerPanel.Visible = false;
            RefocusLastOpener();
            return true;
        }
        if (_dyePickerPanel.Visible)
        {
            _dyePickerPanel.Visible = false;
            RefocusLastOpener();
            return true;
        }
        return false;
    }

    private void RefocusLastOpener()
    {
        if (InputModeManager.IsGamepad && _lastOpenerControl is not null && IsInstanceValid(_lastOpenerControl) && _lastOpenerControl.IsVisibleInTree())
            _lastOpenerControl.GrabFocus();
    }

    private void FocusFirstChildButton(Container container, Control fallback)
    {
        if (!InputModeManager.IsGamepad)
        {
            fallback.GrabFocus();
            return;
        }

        Callable.From(() =>
        {
            foreach (Node child in container.GetChildren())
            {
                if (child is Button btn && !btn.Disabled && btn.Visible)
                {
                    btn.GrabFocus();
                    return;
                }
            }
            if (IsInstanceValid(fallback))
                fallback.GrabFocus();
        }).CallDeferred();
    }

    /// <summary>
    /// Called when the character's Race or Gender changes: automatically unequips any item
    /// locked to another race/gender in FFXIV and refreshes the compatible item list.
    /// </summary>
    public List<string> OnCharacterRaceOrGenderChanged()
    {
        var removed = new List<string>();
        foreach (var (slot, eq) in _state.Equipment)
        {
            if (eq.Item is not null && !eq.Item.CanBeEquippedBy(_state.Clan, _state.Gender))
            {
                removed.Add(eq.Item.Name);
                eq.Item = null;
                eq.Dye1Id = 0;
                eq.Dye2Id = 0;
                if (slot == EquipmentSlot.Head)
                    _state.VisorOpen = false;
            }
        }

        OnExtrasRaceOrGenderChanged(removed);
        UpdateSummaryLabel();
        RefreshAllSlotCards();
        if (_itemPickerPanel.Visible)
            RefreshItemSearchResults();
        if (_setPickerPanel.Visible)
            RefreshSetSearchResults();

        return removed;
    }

    private void UpdateSummaryLabel()
    {
        if (_equipment is null) return;
        int compatItems = Enum.GetValues<EquipmentSlot>().Sum(s => _equipment.GetCompatibleItemCount(s, _state.Clan, _state.Gender));
        int compatSets = _equipment.GetCompatibleSetCount(_state.Clan, _state.Gender);
        int totalDyes = Math.Max(0, _equipment.GetAllDyes().Count - 1);
        int fwCount = _equipment.GetFacewearCount();
        _summaryLabel.Text = L.F("glam.summary", compatItems, fwCount, totalDyes);
        if (_openSetsBtn is not null)
            _openSetsBtn.Text = L.F("glam.sets.btn", compatSets);
    }

    private void BuildUI()
    {
        _summaryLabel = new Label
        {
            Text = L.T("glam.loading"),
            Modulate = new Color(0.65f, 0.85f, 0.72f)
        };
        _summaryLabel.AddThemeFontSizeOverride("font_size", 11);
        AddChild(_summaryLabel);

        BuildSubTabBar();

        var resetAllBtn = new Button { Text = L.T("glam.reset_all") };
        resetAllBtn.Pressed += () =>
        {
            foreach (var eq in _state.Equipment.Values)
            {
                eq.Item = null;
                eq.Dye1Id = 0;
                eq.Dye2Id = 0;
            }
            _state.VisorOpen = false;
            _state.Facewear = null;
            ClearExtraEquipmentState();
            _setPickerPanel.Visible = false;
            _itemPickerPanel.Visible = false;
            _dyePickerPanel.Visible = false;
            RefreshAllSlotCards();
            GlamourChanged?.Invoke();
        };
        AddChild(resetAllBtn);

        AddChild(new HSeparator());

        // === SUB-TAB 0: ARMOR & FACEWEAR ===
        _armorSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _armorSection.AddThemeConstantOverride("separation", 8);
        AddChild(_armorSection);

        _openSetsBtn = new Button { Text = L.F("glam.sets.btn", 0) };
        _openSetsBtn.AddThemeFontSizeOverride("font_size", 12);
        XivTheme.StylePillActionButton(_openSetsBtn, highlighted: true);
        _openSetsBtn.Pressed += ToggleSetPicker;
        _armorSection.AddChild(_openSetsBtn);

        // === COMPLETE ARMOR SET PICKER DRAWER (expands right under Sets button) ===
        _setPickerPanel = CreateDrawerPanel();
        _setPickerPanel.Visible = false;
        _armorSection.AddChild(_setPickerPanel);

        var setVBox = new VBoxContainer();
        setVBox.AddThemeConstantOverride("separation", 6);
        _setPickerPanel.AddChild(setVBox);

        var setHeader = new HBoxContainer();
        var setTitle = new Label
        {
            Text = L.T("glam.sets.title"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = new Color(0.95f, 0.84f, 0.52f)
        };
        setTitle.AddThemeFontSizeOverride("font_size", 13);
        var closeSetBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0) };
        closeSetBtn.Pressed += () => _setPickerPanel.Visible = false;
        setHeader.AddChild(setTitle);
        setHeader.AddChild(closeSetBtn);
        setVBox.AddChild(setHeader);

        _setSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("glam.sets.search.ph"),
            ClearButtonEnabled = true
        };
        _setSearchEdit.TextChanged += _ => RefreshSetSearchResults();
        setVBox.AddChild(_setSearchEdit);

        _setOnlyCompatCheck = new CheckBox
        {
            Text = L.T("glam.only_compat"),
            ButtonPressed = true
        };
        _setOnlyCompatCheck.AddThemeFontSizeOverride("font_size", 11);
        _setOnlyCompatCheck.Toggled += _ => RefreshSetSearchResults();
        setVBox.AddChild(_setOnlyCompatCheck);

        var setScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 260),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        setVBox.AddChild(setScroll);

        _setResultsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _setResultsBox.AddThemeConstantOverride("separation", 4);
        setScroll.AddChild(_setResultsBox);

        // 5 Slot Cards + Dawntrail Facewear (Glasses) right after Head
        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>())
        {
            _armorSection.AddChild(BuildSlotCard(slot));
            if (slot == EquipmentSlot.Head)
                _armorSection.AddChild(BuildFacewearCard());
        }

        // === ITEM SEARCH DRAWER ===
        _itemPickerPanel = CreateDrawerPanel();
        _itemPickerPanel.Visible = false;
        _armorSection.AddChild(_itemPickerPanel);

        var pickerVBox = new VBoxContainer();
        pickerVBox.AddThemeConstantOverride("separation", 6);
        _itemPickerPanel.AddChild(pickerVBox);

        var pickerHeader = new HBoxContainer();
        _itemPickerTitle = new Label
        {
            Text = "Buscar Equipamento",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = new Color(0.95f, 0.84f, 0.52f)
        };
        _itemPickerTitle.AddThemeFontSizeOverride("font_size", 13);
        var closeItemBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0) };
        closeItemBtn.Pressed += () => _itemPickerPanel.Visible = false;
        pickerHeader.AddChild(_itemPickerTitle);
        pickerHeader.AddChild(closeItemBtn);
        pickerVBox.AddChild(pickerHeader);

        _itemSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("glam.search_item.ph"),
            ClearButtonEnabled = true
        };
        _itemSearchEdit.TextChanged += _ => RefreshItemSearchResults();
        pickerVBox.AddChild(_itemSearchEdit);

        _onlyCompatibleCheck = new CheckBox
        {
            Text = L.T("glam.only_compat"),
            ButtonPressed = true
        };
        _onlyCompatibleCheck.AddThemeFontSizeOverride("font_size", 11);
        _onlyCompatibleCheck.Toggled += _ => RefreshItemSearchResults();
        pickerVBox.AddChild(_onlyCompatibleCheck);

        var itemScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 260),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        pickerVBox.AddChild(itemScroll);

        _itemResultsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _itemResultsBox.AddThemeConstantOverride("separation", 4);
        itemScroll.AddChild(_itemResultsBox);

        // === DYE PICKER DRAWER ===
        _dyePickerPanel = CreateDrawerPanel();
        _dyePickerPanel.Visible = false;
        AddChild(_dyePickerPanel);

        var dyeVBox = new VBoxContainer();
        dyeVBox.AddThemeConstantOverride("separation", 6);
        _dyePickerPanel.AddChild(dyeVBox);

        var dyeHeader = new HBoxContainer();
        _dyePickerTitle = new Label
        {
            Text = "Escolher Tintura",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = new Color(0.95f, 0.84f, 0.52f)
        };
        _dyePickerTitle.AddThemeFontSizeOverride("font_size", 13);
        var closeDyeBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0) };
        closeDyeBtn.Pressed += () => _dyePickerPanel.Visible = false;
        dyeHeader.AddChild(_dyePickerTitle);
        dyeHeader.AddChild(closeDyeBtn);
        dyeVBox.AddChild(dyeHeader);

        _dyeSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("glam.search_dye.ph"),
            ClearButtonEnabled = true
        };
        _dyeSearchEdit.TextChanged += _ => RefreshDyeGrid();
        dyeVBox.AddChild(_dyeSearchEdit);

        var dyeScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 220),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        dyeVBox.AddChild(dyeScroll);

        _dyeGrid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _dyeGrid.AddThemeConstantOverride("h_separation", 4);
        _dyeGrid.AddThemeConstantOverride("v_separation", 4);
        dyeScroll.AddChild(_dyeGrid);

        // === SUB-TAB 1: WEAPONS & SUB-TAB 2: ACCESSORIES & FASHION ===
        BuildWeaponsSection();
        BuildAccessoriesSection();
        SelectSubTab(0);
    }

    private Control BuildSlotCard(EquipmentSlot slot)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.15f, 0.19f),
            BorderColor = new Color(0.24f, 0.27f, 0.34f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 7,
            ContentMarginBottom = 7
        });

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 6);
        card.AddChild(outer);

        // Top Row: [Icon] [Slot + Item Name] [Escolher] [X]
        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        outer.AddChild(topRow);

        var iconFrame = new PanelContainer { CustomMinimumSize = new Vector2(40, 40) };
        iconFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 2,
            ContentMarginRight = 2,
            ContentMarginTop = 2,
            ContentMarginBottom = 2
        });
        topRow.AddChild(iconFrame);

        var iconRect = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(36, 36)
        };
        iconFrame.AddChild(iconRect);

        var textCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        textCol.AddThemeConstantOverride("separation", 1);
        var slotLabel = new Label
        {
            Text = slot.ToDisplayNamePt(),
            Modulate = new Color(0.68f, 0.74f, 0.85f)
        };
        slotLabel.AddThemeFontSizeOverride("font_size", 11);
        var itemNameLabel = new Label
        {
            Text = L.T("glam.empty_body"),
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            ClipText = true
        };
        itemNameLabel.AddThemeFontSizeOverride("font_size", 12);
        textCol.AddChild(slotLabel);
        textCol.AddChild(itemNameLabel);
        topRow.AddChild(textCol);

        var pickBtn = new Button { Text = L.T("glam.change"), CustomMinimumSize = new Vector2(68, 0) };
        pickBtn.Pressed += () => OpenItemPicker(slot);
        topRow.AddChild(pickBtn);

        var clearBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0), TooltipText = L.T("glam.remove.tip") };
        clearBtn.Pressed += () =>
        {
            _state.Equipment[slot].Item = null;
            _state.Equipment[slot].Dye1Id = 0;
            _state.Equipment[slot].Dye2Id = 0;
            if (slot == EquipmentSlot.Head)
                _state.VisorOpen = false;
            RefreshSlotCard(slot);
            GlamourChanged?.Invoke();
        };
        topRow.AddChild(clearBtn);

        // Bottom Row: [Swatch1][Dye 1] [Swatch2][Dye 2]
        var dyeRow = new HBoxContainer();
        dyeRow.AddThemeConstantOverride("separation", 6);
        outer.AddChild(dyeRow);

        var (d1Swatch, d1Btn) = MakeDyeButton(L.T("glam.dye1"), () => OpenDyePicker(slot, channel: 1));
        var (d2Swatch, d2Btn) = MakeDyeButton(L.T("glam.dye2"), () => OpenDyePicker(slot, channel: 2));
        dyeRow.AddChild(d1Swatch);
        dyeRow.AddChild(d1Btn);
        dyeRow.AddChild(d2Swatch);
        dyeRow.AddChild(d2Btn);

        if (slot == EquipmentSlot.Head)
        {
            _visorBtn = new Button
            {
                Text = L.T("glam.visor.none"),
                Disabled = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TooltipText = L.T("glam.visor.unsupported.tip")
            };
            _visorBtn.AddThemeFontSizeOverride("font_size", 11);
            XivTheme.StylePillActionButton(_visorBtn);
            _visorBtn.Pressed += () =>
            {
                _state.VisorOpen = !_state.VisorOpen;
                UpdateVisorButtonVisual();
                VisorToggled?.Invoke(_state.VisorOpen);
            };
            outer.AddChild(_visorBtn);
        }

        _slotWidgets[slot] = new SlotRowWidgets
        {
            Icon = iconRect,
            ItemName = itemNameLabel,
            ClearBtn = clearBtn,
            Dye1Btn = d1Btn,
            Dye1Swatch = d1Swatch,
            Dye2Btn = d2Btn,
            Dye2Swatch = d2Swatch
        };

        return card;
    }

    private Control BuildFacewearCard()
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.12f, 0.14f, 0.20f),
            BorderColor = XivTheme.GoldBorderSoft,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 7,
            ContentMarginBottom = 7
        });

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        card.AddChild(topRow);

        var iconFrame = new PanelContainer { CustomMinimumSize = new Vector2(40, 40) };
        iconFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 2,
            ContentMarginRight = 2,
            ContentMarginTop = 2,
            ContentMarginBottom = 2
        });
        topRow.AddChild(iconFrame);

        _facewearIcon = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(36, 36)
        };
        iconFrame.AddChild(_facewearIcon);

        var textCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        textCol.AddThemeConstantOverride("separation", 1);
        var slotLabel = new Label
        {
            Text = L.T("glam.facewear.label"),
            Modulate = XivTheme.TextGold
        };
        slotLabel.AddThemeFontSizeOverride("font_size", 11);
        _facewearNameLabel = new Label
        {
            Text = L.T("glam.facewear.empty"),
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            ClipText = true
        };
        _facewearNameLabel.AddThemeFontSizeOverride("font_size", 12);
        textCol.AddChild(slotLabel);
        textCol.AddChild(_facewearNameLabel);
        topRow.AddChild(textCol);

        var pickBtn = new Button { Text = L.T("glam.change"), CustomMinimumSize = new Vector2(68, 0) };
        pickBtn.Pressed += OpenFacewearPicker;
        topRow.AddChild(pickBtn);

        _facewearClearBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0), TooltipText = L.T("glam.facewear.remove.tip") };
        _facewearClearBtn.Pressed += () =>
        {
            _state.Facewear = null;
            RefreshFacewearCard();
            GlamourChanged?.Invoke();
        };
        topRow.AddChild(_facewearClearBtn);

        return card;
    }

    private void OpenFacewearPicker()
    {
        _lastOpenerControl = GetViewport()?.GuiGetFocusOwner();
        _pickerIsFacewear = true;
        _setPickerPanel.Visible = false;
        _dyePickerPanel.Visible = false;
        _itemPickerPanel.Visible = true;
        _itemPickerTitle.Text = L.T("glam.facewear.pick_title");
        _onlyCompatibleCheck.Visible = false;
        RefreshItemSearchResults();
        FocusFirstChildButton(_itemResultsBox, _itemSearchEdit);
    }

    private static (Panel Swatch, Button Btn) MakeDyeButton(string label, Action onClick)
    {
        var swatch = new Panel { CustomMinimumSize = new Vector2(20, 22) };
        var btn = new Button
        {
            Text = label,
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        btn.AddThemeFontSizeOverride("font_size", 11);
        btn.Pressed += onClick;
        return (swatch, btn);
    }

    private void OpenItemPicker(EquipmentSlot slot)
    {
        _lastOpenerControl = GetViewport()?.GuiGetFocusOwner();
        _pickerIsFacewear = false;
        _activePickerSlot = slot;
        _setPickerPanel.Visible = false;
        _dyePickerPanel.Visible = false;
        _itemPickerPanel.Visible = true;
        _onlyCompatibleCheck.Visible = true;
        _itemPickerTitle.Text = L.F("glam.pick_title", slot.ToLocalizedName());
        RefreshItemSearchResults();
        FocusFirstChildButton(_itemResultsBox, _itemSearchEdit);
    }

    private void RefreshItemSearchResults()
    {
        if (_equipment is null) return;

        foreach (Node child in _itemResultsBox.GetChildren())
            child.QueueFree();

        if (_pickerIsFacewear)
        {
            var fwResults = _equipment.SearchFacewear(_itemSearchEdit.Text, maxResults: 60);
            if (fwResults.Count == 0)
            {
                _itemResultsBox.AddChild(new Label
                {
                    Text = L.T("glam.facewear.not_found"),
                    Modulate = new Color(0.7f, 0.72f, 0.78f)
                });
                return;
            }

            foreach (var fw in fwResults)
            {
                var capturedFw = fw;
                var btn = new Button
                {
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = new Vector2(0, 38),
                    ClipText = true,
                    TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                    ExpandIcon = true,
                    Text = capturedFw.Name,
                    TooltipText = $"{capturedFw.Name} (ID #{capturedFw.GlassesId} • Modelo e{capturedFw.ModelId:D4} v{capturedFw.VariantId})"
                };
                btn.AddThemeFontSizeOverride("font_size", 12);
                var iconTex = GetOrLoadIcon(capturedFw.IconId);
                if (iconTex is not null)
                    btn.Icon = iconTex;

                btn.Pressed += () =>
                {
                    _state.Facewear = capturedFw;
                    RefreshFacewearCard();
                    _itemPickerPanel.Visible = false;
                    GlamourChanged?.Invoke();
                    RefocusLastOpener();
                };
                _itemResultsBox.AddChild(btn);
            }
            return;
        }

        var results = _equipment.SearchItems(
            _activePickerSlot,
            _itemSearchEdit.Text,
            maxResults: 50,
            filterClan: _state.Clan,
            filterGender: _state.Gender,
            onlyCompatible: _onlyCompatibleCheck.ButtonPressed);
        if (results.Count == 0)
        {
            _itemResultsBox.AddChild(new Label
            {
                Text = L.T("glam.item_not_found"),
                Modulate = new Color(0.7f, 0.72f, 0.78f)
            });
            return;
        }

        foreach (var item in results)
        {
            var captured = item;
            bool compatible = captured.CanBeEquippedBy(_state.Clan, _state.Gender);
            bool hasVisor = _activePickerSlot == EquipmentSlot.Head && (_gmp?.HasVisor(captured.ModelId) ?? false);
            string visorTag = hasVisor ? " [Visor]" : "";
            string dyeTag = captured.DyeCount >= 2 ? " [2c]" : captured.DyeCount == 1 ? " [1c]" : "";
            string restrTag = !string.IsNullOrEmpty(captured.RestrictionLabel) ? $" [{captured.RestrictionLabel}]" : "";
            string prefix = compatible ? "" : "🔒 ";

            var btn = new Button
            {
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 38),
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                ExpandIcon = true,
                Disabled = !compatible,
                Text = $"{prefix}{captured.Name}{visorTag}{restrTag}{dyeTag}",
                TooltipText = compatible
                    ? $"{captured.Name} (Lv.{captured.EquipLevel} • Modelo e{captured.ModelId:D4} v{captured.VariantId}){(hasVisor ? " • Suporta /visor" : "")}{(string.IsNullOrEmpty(captured.RestrictionLabel) ? "" : $" • Restrição: {captured.RestrictionLabel}")}"
                    : $"Bloqueado para esta raça/gênero ({captured.RestrictionLabel})"
            };
            btn.AddThemeFontSizeOverride("font_size", 12);
            if (!compatible)
                btn.Modulate = new Color(0.75f, 0.65f, 0.65f, 0.8f);

            var iconTex = GetOrLoadIcon(captured.IconId);
            if (iconTex is not null)
                btn.Icon = iconTex;

            btn.Pressed += () =>
            {
                _state.Equipment[_activePickerSlot].Item = captured;
                if (_activePickerSlot == EquipmentSlot.Head)
                    _state.VisorOpen = false;
                RefreshSlotCard(_activePickerSlot);
                _itemPickerPanel.Visible = false;
                GlamourChanged?.Invoke();
                RefocusLastOpener();
            };

            _itemResultsBox.AddChild(btn);
        }
    }

    private void ToggleSetPicker()
    {
        if (_setPickerPanel.Visible)
        {
            _setPickerPanel.Visible = false;
            return;
        }
        _lastOpenerControl = GetViewport()?.GuiGetFocusOwner();
        _itemPickerPanel.Visible = false;
        _dyePickerPanel.Visible = false;
        _setPickerPanel.Visible = true;
        RefreshSetSearchResults();
        FocusFirstChildButton(_setResultsBox, _setSearchEdit);
    }

    private void RefreshSetSearchResults()
    {
        if (_equipment is null) return;

        foreach (Node child in _setResultsBox.GetChildren())
            child.QueueFree();

        var results = _equipment.SearchSets(
            _setSearchEdit.Text,
            maxResults: 60,
            filterClan: _state.Clan,
            filterGender: _state.Gender,
            onlyCompatible: _setOnlyCompatCheck.ButtonPressed);

        if (results.Count == 0)
        {
            _setResultsBox.AddChild(new Label
            {
                Text = L.T("glam.sets.not_found"),
                Modulate = new Color(0.7f, 0.72f, 0.78f)
            });
            return;
        }

        foreach (var set in results)
        {
            var captured = set;
            bool compatible = captured.CanBeEquippedBy(_state.Clan, _state.Gender);
            string piecesTag = L.F("glam.sets.pieces", captured.PieceCount);
            string restrTag = !string.IsNullOrEmpty(captured.RestrictionLabel) ? $" [{captured.RestrictionLabel}]" : "";
            string prefix = compatible ? "" : "🔒 ";

            var pieceSummary = string.Join("\n", captured.Pieces
                .OrderBy(kv => (int)kv.Key)
                .Select(kv => $"• {kv.Key.ToLocalizedName()}: {kv.Value.Name}"));

            var btn = new Button
            {
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 38),
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                ExpandIcon = true,
                Disabled = !compatible,
                Text = $"{prefix}{captured.Name} ({piecesTag}){restrTag}",
                TooltipText = $"{captured.Name} (Lv.{captured.EquipLevel} • e{captured.ModelId:D4} v{captured.VariantId})\n{pieceSummary}"
            };
            btn.AddThemeFontSizeOverride("font_size", 12);
            if (!compatible)
                btn.Modulate = new Color(0.75f, 0.65f, 0.65f, 0.8f);

            var iconTex = GetOrLoadIcon(captured.IconId);
            if (iconTex is not null)
                btn.Icon = iconTex;

            btn.Pressed += () => EquipArmorSet(captured);
            _setResultsBox.AddChild(btn);
        }
    }

    private void EquipArmorSet(EquipmentSet set)
    {
        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>())
        {
            var eq = _state.Equipment[slot];
            eq.Dye1Id = 0;
            eq.Dye2Id = 0;
            eq.Item = set.Pieces.TryGetValue(slot, out var piece) ? piece : null;
        }
        _state.VisorOpen = false;
        _setPickerPanel.Visible = false;
        RefreshAllSlotCards();
        GlamourChanged?.Invoke();
        RefocusLastOpener();
    }

    private void OpenDyePicker(EquipmentSlot slot, int channel)
    {
        _activeDyeSlot = slot;
        OpenDyePickerForTarget(DyeTargetKind.Armor, slot.ToLocalizedName(), channel);
    }

    private void RefreshDyeGrid()
    {
        if (_equipment is null) return;

        foreach (Node child in _dyeGrid.GetChildren())
            child.QueueFree();

        var query = _dyeSearchEdit.Text?.Trim() ?? string.Empty;
        var dyes = _equipment.GetAllDyes();

        foreach (var dye in dyes)
        {
            if (dye.Id != 0 && !string.IsNullOrEmpty(query) &&
                !dye.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;

            var captured = dye;
            var row = new Button
            {
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 28),
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Text = captured.IsMetallic ? $"✦ {captured.Name}" : captured.Name,
                TooltipText = captured.Name
            };
            row.AddThemeFontSizeOverride("font_size", 11);

            if (captured.Id > 0)
            {
                var c = captured.Color;
                var lum = c.Rf * 0.299f + c.Gf * 0.587f + c.Bf * 0.114f;
                var style = new StyleBoxFlat
                {
                    BgColor = new Color(c.Rf, c.Gf, c.Bf, 1f),
                    BorderColor = new Color(0f, 0f, 0f, 0.4f),
                    BorderWidthLeft = 1,
                    BorderWidthRight = 1,
                    BorderWidthTop = 1,
                    BorderWidthBottom = 1,
                    CornerRadiusTopLeft = 3,
                    CornerRadiusTopRight = 3,
                    CornerRadiusBottomLeft = 3,
                    CornerRadiusBottomRight = 3,
                    ContentMarginLeft = 6,
                    ContentMarginRight = 4
                };
                var focusStyle = (StyleBoxFlat)style.Duplicate();
                focusStyle.BorderColor = new Color(1f, 1f, 1f);
                focusStyle.BorderWidthLeft = 2;
                focusStyle.BorderWidthRight = 2;
                focusStyle.BorderWidthTop = 2;
                focusStyle.BorderWidthBottom = 2;
                row.AddThemeStyleboxOverride("normal", style);
                row.AddThemeStyleboxOverride("hover", style);
                row.AddThemeStyleboxOverride("pressed", style);
                row.AddThemeStyleboxOverride("focus", focusStyle);
                var textCol = lum > 0.52f ? new Color(0.08f, 0.08f, 0.10f) : new Color(0.96f, 0.96f, 0.98f);
                row.AddThemeColorOverride("font_color", textCol);
                row.AddThemeColorOverride("font_hover_color", textCol);
                row.AddThemeColorOverride("font_focus_color", textCol);
                row.AddThemeColorOverride("font_pressed_color", textCol);
            }

            row.Pressed += () =>
            {
                ApplyDyeToCurrentTarget(captured.Id);
                _dyePickerPanel.Visible = false;
                GlamourChanged?.Invoke();
                RefocusLastOpener();
            };

            _dyeGrid.AddChild(row);
        }
    }

    private void RefreshAllSlotCards()
    {
        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>())
            RefreshSlotCard(slot);
        RefreshFacewearCard();
        RefreshExtraCards();
    }

    private void RefreshFacewearCard()
    {
        if (_facewearNameLabel is null) return;
        if (_state.Facewear is { } fw)
        {
            _facewearNameLabel.Text = fw.Name;
            _facewearIcon.Texture = GetOrLoadIcon(fw.IconId);
            _facewearClearBtn.Disabled = false;
        }
        else
        {
            _facewearNameLabel.Text = L.T("glam.facewear.empty");
            _facewearIcon.Texture = null;
            _facewearClearBtn.Disabled = true;
        }
    }

    private void RefreshSlotCard(EquipmentSlot slot)
    {
        if (!_slotWidgets.TryGetValue(slot, out var w))
            return;

        var eq = _state.Equipment[slot];
        if (eq.Item is not null)
        {
            w.ItemName.Text = eq.Item.Name;
            w.Icon.Texture = GetOrLoadIcon(eq.Item.IconId);
            w.ClearBtn.Disabled = false;
            w.Dye1Btn.Disabled = eq.Item.DyeCount == 0;
            w.Dye2Btn.Disabled = eq.Item.DyeCount < 2;
        }
        else
        {
            w.ItemName.Text = slot == EquipmentSlot.Head ? L.T("glam.empty_head") : L.T("glam.empty_body");
            w.Icon.Texture = null;
            w.ClearBtn.Disabled = true;
            w.Dye1Btn.Disabled = true;
            w.Dye2Btn.Disabled = true;
        }

        UpdateDyeButtonVisual(w.Dye1Swatch, w.Dye1Btn, eq.Dye1Id, L.T("glam.dye1"));
        UpdateDyeButtonVisual(w.Dye2Swatch, w.Dye2Btn, eq.Dye2Id, L.T("glam.dye2"));

        if (slot == EquipmentSlot.Head)
            UpdateVisorButtonVisual();
    }

    private void UpdateVisorButtonVisual()
    {
        if (_visorBtn is null)
            return;

        var headItem = _state.Equipment[EquipmentSlot.Head].Item;
        var gmp = (headItem is not null && _gmp is not null)
            ? _gmp.GetVisorEntry(headItem.ModelId)
            : GmpEntry.Disabled;

        if (!gmp.Enabled)
        {
            _visorBtn.Disabled = true;
            _visorBtn.Text = headItem is null ? L.T("glam.visor.none") : L.T("glam.visor.unsupported");
            _visorBtn.TooltipText = L.T("glam.visor.unsupported.tip");
            XivTheme.StylePillActionButton(_visorBtn, highlighted: false);
        }
        else
        {
            _visorBtn.Disabled = false;
            _visorBtn.Text = _state.VisorOpen ? L.T("glam.visor.open") : L.T("glam.visor.closed");
            _visorBtn.TooltipText = L.F("glam.visor.tip", gmp.SummaryLabel);
            XivTheme.StylePillActionButton(_visorBtn, highlighted: _state.VisorOpen);
        }
    }

    private void UpdateDyeButtonVisual(Panel swatch, Button btn, uint dyeId, string defaultLabel)
    {
        var stain = _equipment?.GetDyeById(dyeId);
        Color bg = stain is not null
            ? new Color(stain.Color.Rf, stain.Color.Gf, stain.Color.Bf, 1f)
            : new Color(0.18f, 0.20f, 0.24f, 1f);

        swatch.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = new Color(0.55f, 0.58f, 0.65f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3
        });

        btn.Text = stain is not null ? stain.Name : defaultLabel;
    }

    private ImageTexture? GetOrLoadIcon(uint iconId)
    {
        if (iconId == 0 || _icons is null)
            return null;

        if (_itemIconCache.TryGetValue(iconId, out var cached))
            return cached;

        var decoded = _icons.DecodeIcon(iconId);
        var tex = TextureBuilder.CreateTexture(decoded);
        _itemIconCache[iconId] = tex;
        return tex;
    }

    private static PanelContainer CreateDrawerPanel()
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f),
            BorderColor = new Color(0.45f, 0.40f, 0.26f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        });
        return panel;
    }
}
