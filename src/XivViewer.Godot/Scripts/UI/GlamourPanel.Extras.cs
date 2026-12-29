using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

/// <summary>
/// Weapons (Main Hand / Off Hand + Drawn/Sheathed), Accessories (Ears, Neck, Wrists, Rings L/R),
/// and Fashion Accessories (Wings, Parasols, Backpacks, Spectacles) sub-sections inside GlamourPanel.
/// </summary>
public sealed partial class GlamourPanel
{
    public event Action<bool>? WeaponsSheathedToggled;

    public void SetWeaponsSheathed(bool sheathed, bool silent = false)
    {
        _state.WeaponsSheathed = sheathed;
        if (_sheatheWeaponsCheck is not null)
        {
            if (silent)
                _sheatheWeaponsCheck.SetPressedNoSignal(sheathed);
            else
                _sheatheWeaponsCheck.ButtonPressed = sheathed;
        }
    }

    private enum DyeTargetKind { Armor, Accessory, MainHand, OffHand }

    // 3 sub-tab switcher pills (Armor / Weapons / Accessories & Fashion)
    private Button _subArmorBtn = null!;
    private Button _subWeaponsBtn = null!;
    private Button _subAccBtn = null!;
    private VBoxContainer _armorSection = null!;
    private VBoxContainer _weaponsSection = null!;
    private VBoxContainer _accessoriesSection = null!;
    private int _activeSubTab;

    // Weapon widgets
    private CheckBox _sheatheWeaponsCheck = null!;
    private SlotRowWidgets _mainHandWidgets = null!;
    private SlotRowWidgets _offHandWidgets = null!;
    private PanelContainer _weaponPickerPanel = null!;
    private Label _weaponPickerTitle = null!;
    private OptionButton _weaponCatOption = null!;
    private LineEdit _weaponSearchEdit = null!;
    private CheckBox _weaponOnlyCompatCheck = null!;
    private VBoxContainer _weaponResultsBox = null!;
    private bool _weaponPickerIsOffHand;
    private readonly List<string> _weaponCatNames = new();

    // Accessory + Fashion Accessory widgets
    private readonly Dictionary<AccessorySlot, SlotRowWidgets> _accWidgets = new();
    private TextureRect _fashionIcon = null!;
    private Label _fashionNameLabel = null!;
    private Button _fashionClearBtn = null!;
    private PanelContainer _accPickerPanel = null!;
    private Label _accPickerTitle = null!;
    private LineEdit _accSearchEdit = null!;
    private CheckBox _accOnlyCompatCheck = null!;
    private VBoxContainer _accResultsBox = null!;
    private AccessorySlot _activeAccPickerSlot = AccessorySlot.Ears;
    private bool _accPickerIsFashion;

    // Active dye target routing (supports Armor, Accessories, MainHand, OffHand!)
    private DyeTargetKind _activeDyeTargetKind = DyeTargetKind.Armor;
    private AccessorySlot _activeDyeAccSlot = AccessorySlot.Ears;

    private void BuildSubTabBar()
    {
        var bar = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bar.AddThemeConstantOverride("separation", 5);
        AddChild(bar);

        _subArmorBtn = new Button { Text = L.T("glam.sub.armor"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _subWeaponsBtn = new Button { Text = L.T("glam.sub.weapons"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _subAccBtn = new Button { Text = L.T("glam.sub.accessories"), SizeFlagsHorizontal = SizeFlags.ExpandFill };

        foreach (var b in new[] { _subArmorBtn, _subWeaponsBtn, _subAccBtn })
            b.AddThemeFontSizeOverride("font_size", 11);

        _subArmorBtn.Pressed += () => SelectSubTab(0);
        _subWeaponsBtn.Pressed += () => SelectSubTab(1);
        _subAccBtn.Pressed += () => SelectSubTab(2);

        bar.AddChild(_subArmorBtn);
        bar.AddChild(_subWeaponsBtn);
        bar.AddChild(_subAccBtn);
    }

    private void SelectSubTab(int idx)
    {
        _activeSubTab = idx;
        _armorSection.Visible = idx == 0;
        _weaponsSection.Visible = idx == 1;
        _accessoriesSection.Visible = idx == 2;

        XivTheme.StylePillActionButton(_subArmorBtn, highlighted: idx == 0);
        XivTheme.StylePillActionButton(_subWeaponsBtn, highlighted: idx == 1);
        XivTheme.StylePillActionButton(_subAccBtn, highlighted: idx == 2);

        // Close open pickers from other sub-tabs
        if (idx != 0) { _setPickerPanel.Visible = false; _itemPickerPanel.Visible = false; }
        if (idx != 1) { _weaponPickerPanel.Visible = false; }
        if (idx != 2) { _accPickerPanel.Visible = false; }
        _dyePickerPanel.Visible = false;
    }

    private void BuildWeaponsSection()
    {
        _weaponsSection = new VBoxContainer { Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _weaponsSection.AddThemeConstantOverride("separation", 8);
        AddChild(_weaponsSection);

        _sheatheWeaponsCheck = new CheckBox
        {
            Text = L.T("glam.weapon.sheathed"),
            ButtonPressed = false
        };
        _sheatheWeaponsCheck.AddThemeFontSizeOverride("font_size", 11);
        _sheatheWeaponsCheck.Toggled += on =>
        {
            _state.WeaponsSheathed = on;
            if (WeaponsSheathedToggled is not null)
                WeaponsSheathedToggled.Invoke(on);
            else
                GlamourChanged?.Invoke();
        };
        _weaponsSection.AddChild(_sheatheWeaponsCheck);

        _mainHandWidgets = BuildGenericEquipmentCard(
            _weaponsSection,
            L.T("slot.mainhand"),
            L.T("glam.weapon.empty_mh"),
            onPick: () => OpenWeaponPicker(offHand: false),
            onClear: () =>
            {
                _state.MainHand.Item = null;
                _state.MainHand.Dye1Id = 0;
                _state.MainHand.Dye2Id = 0;
                RefreshWeaponCards();
                GlamourChanged?.Invoke();
            },
            onDye1: () => OpenDyePickerForTarget(DyeTargetKind.MainHand, L.T("slot.mainhand"), 1),
            onDye2: () => OpenDyePickerForTarget(DyeTargetKind.MainHand, L.T("slot.mainhand"), 2));

        _offHandWidgets = BuildGenericEquipmentCard(
            _weaponsSection,
            L.T("slot.offhand"),
            L.T("glam.weapon.empty_oh"),
            onPick: () => OpenWeaponPicker(offHand: true),
            onClear: () =>
            {
                _state.OffHand.Item = null;
                _state.OffHand.Dye1Id = 0;
                _state.OffHand.Dye2Id = 0;
                RefreshWeaponCards();
                GlamourChanged?.Invoke();
            },
            onDye1: () => OpenDyePickerForTarget(DyeTargetKind.OffHand, L.T("slot.offhand"), 1),
            onDye2: () => OpenDyePickerForTarget(DyeTargetKind.OffHand, L.T("slot.offhand"), 2));

        // Inline Weapon Search Drawer
        _weaponPickerPanel = CreateDrawerPanel();
        _weaponPickerPanel.Visible = false;
        _weaponsSection.AddChild(_weaponPickerPanel);

        var wVBox = new VBoxContainer();
        wVBox.AddThemeConstantOverride("separation", 6);
        _weaponPickerPanel.AddChild(wVBox);

        var wHdr = new HBoxContainer();
        _weaponPickerTitle = new Label
        {
            Text = L.T("slot.mainhand"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = new Color(0.95f, 0.84f, 0.52f)
        };
        _weaponPickerTitle.AddThemeFontSizeOverride("font_size", 13);
        var closeWBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0) };
        closeWBtn.Pressed += () => _weaponPickerPanel.Visible = false;
        wHdr.AddChild(_weaponPickerTitle);
        wHdr.AddChild(closeWBtn);
        wVBox.AddChild(wHdr);

        _weaponCatOption = new OptionButton
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _weaponCatOption.AddThemeFontSizeOverride("font_size", 11);
        _weaponCatOption.ItemSelected += _ => RefreshWeaponSearchResults();
        wVBox.AddChild(_weaponCatOption);

        _weaponSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("glam.weapon.search.ph"),
            ClearButtonEnabled = true
        };
        _weaponSearchEdit.TextChanged += _ => RefreshWeaponSearchResults();
        wVBox.AddChild(_weaponSearchEdit);

        _weaponOnlyCompatCheck = new CheckBox
        {
            Text = L.T("glam.only_compat"),
            ButtonPressed = true
        };
        _weaponOnlyCompatCheck.AddThemeFontSizeOverride("font_size", 11);
        _weaponOnlyCompatCheck.Toggled += _ => RefreshWeaponSearchResults();
        wVBox.AddChild(_weaponOnlyCompatCheck);

        var wScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 260),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        wVBox.AddChild(wScroll);

        _weaponResultsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _weaponResultsBox.AddThemeConstantOverride("separation", 4);
        wScroll.AddChild(_weaponResultsBox);
    }

    private void BuildAccessoriesSection()
    {
        _accessoriesSection = new VBoxContainer { Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _accessoriesSection.AddThemeConstantOverride("separation", 8);
        AddChild(_accessoriesSection);

        // Fashion Accessory (Ornament: Wings, Parasols, Backpacks, Spectacles) Card right at top
        _accessoriesSection.AddChild(BuildFashionAccessoryCard());

        // 5 Accessory Slots (Ears, Neck, Wrists, RingRight, RingLeft)
        foreach (AccessorySlot slot in Enum.GetValues<AccessorySlot>())
        {
            var captured = slot;
            _accWidgets[captured] = BuildGenericEquipmentCard(
                _accessoriesSection,
                captured.ToLocalizedName(),
                L.T("glam.acc.empty"),
                onPick: () => OpenAccessoryPicker(captured),
                onClear: () =>
                {
                    var st = _state.Accessories[captured];
                    st.Item = null;
                    st.Dye1Id = 0;
                    st.Dye2Id = 0;
                    RefreshAccessoryCard(captured);
                    GlamourChanged?.Invoke();
                },
                onDye1: () => OpenDyePickerForAccessory(captured, 1),
                onDye2: () => OpenDyePickerForAccessory(captured, 2));
        }

        // Inline Accessory / Fashion Accessory Search Drawer
        _accPickerPanel = CreateDrawerPanel();
        _accPickerPanel.Visible = false;
        _accessoriesSection.AddChild(_accPickerPanel);

        var aVBox = new VBoxContainer();
        aVBox.AddThemeConstantOverride("separation", 6);
        _accPickerPanel.AddChild(aVBox);

        var aHdr = new HBoxContainer();
        _accPickerTitle = new Label
        {
            Text = L.T("glam.sub.accessories"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = new Color(0.95f, 0.84f, 0.52f)
        };
        _accPickerTitle.AddThemeFontSizeOverride("font_size", 13);
        var closeABtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0) };
        closeABtn.Pressed += () => _accPickerPanel.Visible = false;
        aHdr.AddChild(_accPickerTitle);
        aHdr.AddChild(closeABtn);
        aVBox.AddChild(aHdr);

        _accSearchEdit = new LineEdit
        {
            PlaceholderText = L.T("glam.acc.search.ph"),
            ClearButtonEnabled = true
        };
        _accSearchEdit.TextChanged += _ => RefreshAccessorySearchResults();
        aVBox.AddChild(_accSearchEdit);

        _accOnlyCompatCheck = new CheckBox
        {
            Text = L.T("glam.only_compat"),
            ButtonPressed = true
        };
        _accOnlyCompatCheck.AddThemeFontSizeOverride("font_size", 11);
        _accOnlyCompatCheck.Toggled += _ => RefreshAccessorySearchResults();
        aVBox.AddChild(_accOnlyCompatCheck);

        var aScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 260),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        aVBox.AddChild(aScroll);

        _accResultsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _accResultsBox.AddThemeConstantOverride("separation", 4);
        aScroll.AddChild(_accResultsBox);
    }

    private Control BuildFashionAccessoryCard()
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.16f, 0.22f),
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
            BorderColor = XivTheme.GoldBorderSoft,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        });
        topRow.AddChild(iconFrame);

        _fashionIcon = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(36, 36)
        };
        iconFrame.AddChild(_fashionIcon);

        var textCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        textCol.AddThemeConstantOverride("separation", 1);
        var slotLbl = new Label { Text = L.T("slot.fashion"), Modulate = XivTheme.TextGold };
        slotLbl.AddThemeFontSizeOverride("font_size", 11);
        _fashionNameLabel = new Label
        {
            Text = L.T("glam.fashion.empty"),
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            ClipText = true
        };
        _fashionNameLabel.AddThemeFontSizeOverride("font_size", 12);
        textCol.AddChild(slotLbl);
        textCol.AddChild(_fashionNameLabel);
        topRow.AddChild(textCol);

        var pickBtn = new Button { Text = L.T("glam.change"), CustomMinimumSize = new Vector2(68, 0) };
        pickBtn.Pressed += OpenFashionPicker;
        topRow.AddChild(pickBtn);

        _fashionClearBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0), TooltipText = L.T("glam.remove.tip") };
        _fashionClearBtn.Pressed += () =>
        {
            _state.FashionAccessory = null;
            RefreshFashionCard();
            GlamourChanged?.Invoke();
        };
        topRow.AddChild(_fashionClearBtn);

        return card;
    }

    private SlotRowWidgets BuildGenericEquipmentCard(
        VBoxContainer parent,
        string slotTitle,
        string emptyLabel,
        Action onPick,
        Action onClear,
        Action onDye1,
        Action onDye2)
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
        parent.AddChild(card);

        var vBox = new VBoxContainer();
        vBox.AddThemeConstantOverride("separation", 6);
        card.AddChild(vBox);

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        vBox.AddChild(topRow);

        var iconFrame = new PanelContainer { CustomMinimumSize = new Vector2(40, 40) };
        iconFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f),
            BorderColor = new Color(0.32f, 0.35f, 0.42f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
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
        var slotLbl = new Label { Text = slotTitle, Modulate = new Color(0.68f, 0.74f, 0.85f) };
        slotLbl.AddThemeFontSizeOverride("font_size", 11);
        var nameLbl = new Label
        {
            Text = emptyLabel,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            ClipText = true
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 12);
        textCol.AddChild(slotLbl);
        textCol.AddChild(nameLbl);
        topRow.AddChild(textCol);

        var pickBtn = new Button { Text = L.T("glam.change"), CustomMinimumSize = new Vector2(68, 0) };
        pickBtn.Pressed += onPick;
        topRow.AddChild(pickBtn);

        var clearBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(28, 0), TooltipText = L.T("glam.remove.tip") };
        clearBtn.Pressed += onClear;
        topRow.AddChild(clearBtn);

        var dyeRow = new HBoxContainer();
        dyeRow.AddThemeConstantOverride("separation", 6);
        vBox.AddChild(dyeRow);

        var (d1Swatch, d1Btn) = MakeDyeButton(L.T("glam.dye1"), onDye1);
        var (d2Swatch, d2Btn) = MakeDyeButton(L.T("glam.dye2"), onDye2);
        dyeRow.AddChild(d1Swatch);
        dyeRow.AddChild(d1Btn);
        dyeRow.AddChild(d2Swatch);
        dyeRow.AddChild(d2Btn);

        return new SlotRowWidgets
        {
            Icon = iconRect,
            ItemName = nameLbl,
            ClearBtn = clearBtn,
            Dye1Btn = d1Btn,
            Dye1Swatch = d1Swatch,
            Dye2Btn = d2Btn,
            Dye2Swatch = d2Swatch
        };
    }

    private void OpenWeaponPicker(bool offHand)
    {
        if (_equipment is null) return;
        _lastOpenerControl = GetViewport()?.GuiGetFocusOwner();
        _weaponPickerIsOffHand = offHand;
        _dyePickerPanel.Visible = false;
        _weaponPickerPanel.Visible = true;
        _weaponPickerTitle.Text = L.F("glam.pick_title", offHand ? L.T("slot.offhand") : L.T("slot.mainhand"));

        _weaponCatOption.Clear();
        _weaponCatNames.Clear();
        _weaponCatOption.AddItem(L.F("glam.weapon.cat_all", _equipment.GetWeaponCount(offHand)), 0);
        _weaponCatNames.Add(string.Empty);
        foreach (string cat in _equipment.GetWeaponCategories(offHand))
        {
            _weaponCatOption.AddItem(cat, _weaponCatNames.Count);
            _weaponCatNames.Add(cat);
        }
        _weaponCatOption.Select(0);

        RefreshWeaponSearchResults();
        FocusFirstChildButton(_weaponResultsBox, _weaponSearchEdit);
    }

    private void RefreshWeaponSearchResults()
    {
        if (_equipment is null) return;
        foreach (Node child in _weaponResultsBox.GetChildren())
            child.QueueFree();

        int sel = _weaponCatOption.Selected;
        string? cat = (sel > 0 && sel < _weaponCatNames.Count) ? _weaponCatNames[sel] : null;

        var results = _equipment.SearchWeapons(
            _weaponPickerIsOffHand,
            _weaponSearchEdit.Text,
            cat,
            maxResults: 55,
            filterClan: _state.Clan,
            filterGender: _state.Gender,
            onlyCompatible: _weaponOnlyCompatCheck.ButtonPressed);

        if (results.Count == 0)
        {
            _weaponResultsBox.AddChild(new Label { Text = L.T("glam.weapon.not_found"), Modulate = new Color(0.7f, 0.72f, 0.78f) });
            return;
        }

        foreach (var w in results)
        {
            var captured = w;
            bool compat = captured.CanBeEquippedBy(_state.Clan, _state.Gender);
            string dyeTag = captured.DyeCount >= 2 ? " [2c]" : captured.DyeCount == 1 ? " [1c]" : "";
            string subTag = captured.HasSubModel ? " [2x]" : "";
            string prefix = compat ? "" : "🔒 ";

            var btn = new Button
            {
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 38),
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                ExpandIcon = true,
                Disabled = !compat,
                Text = $"{prefix}{captured.Name}{subTag}{dyeTag}",
                TooltipText = $"{captured.Name} ({captured.CategoryName} • Lv.{captured.EquipLevel} • w{captured.MainWeaponId:D4}b{captured.MainBodyId:D4} v{captured.MainVariantId}){(captured.HasSubModel ? $" • {L.T("glam.weapon.dual_hint")}" : "")}"
            };
            btn.AddThemeFontSizeOverride("font_size", 12);
            var tex = GetOrLoadIcon(captured.IconId);
            if (tex is not null) btn.Icon = tex;

            btn.Pressed += () =>
            {
                if (_weaponPickerIsOffHand)
                {
                    _state.OffHand.Item = captured;
                }
                else
                {
                    _state.MainHand.Item = captured;
                    if (captured.IsTwoHanded || captured.HasSubModel)
                    {
                        _state.OffHand.Item = null;
                        _state.OffHand.Dye1Id = 0;
                        _state.OffHand.Dye2Id = 0;
                    }
                }
                _weaponPickerPanel.Visible = false;
                RefreshWeaponCards();
                GlamourChanged?.Invoke();
                RefocusLastOpener();
            };
            _weaponResultsBox.AddChild(btn);
        }
    }

    private void OpenAccessoryPicker(AccessorySlot slot)
    {
        _lastOpenerControl = GetViewport()?.GuiGetFocusOwner();
        _accPickerIsFashion = false;
        _activeAccPickerSlot = slot;
        _dyePickerPanel.Visible = false;
        _accPickerPanel.Visible = true;
        _accOnlyCompatCheck.Visible = true;
        _accSearchEdit.PlaceholderText = L.T("glam.acc.search.ph");
        _accPickerTitle.Text = L.F("glam.pick_title", slot.ToLocalizedName());
        RefreshAccessorySearchResults();
        FocusFirstChildButton(_accResultsBox, _accSearchEdit);
    }

    private void OpenFashionPicker()
    {
        _lastOpenerControl = GetViewport()?.GuiGetFocusOwner();
        _accPickerIsFashion = true;
        _dyePickerPanel.Visible = false;
        _accPickerPanel.Visible = true;
        _accOnlyCompatCheck.Visible = false;
        _accSearchEdit.PlaceholderText = L.T("glam.fashion.search.ph");
        _accPickerTitle.Text = L.F("glam.fashion.pick_title", _equipment?.GetFashionAccessoryCount() ?? 0);
        RefreshAccessorySearchResults();
        FocusFirstChildButton(_accResultsBox, _accSearchEdit);
    }

    private void RefreshAccessorySearchResults()
    {
        if (_equipment is null) return;
        foreach (Node child in _accResultsBox.GetChildren())
            child.QueueFree();

        if (_accPickerIsFashion)
        {
            var ornaments = _equipment.SearchFashionAccessories(_accSearchEdit.Text, maxResults: 80);
            if (ornaments.Count == 0)
            {
                _accResultsBox.AddChild(new Label { Text = L.T("glam.fashion.not_found"), Modulate = new Color(0.7f, 0.72f, 0.78f) });
                return;
            }

            foreach (var orn in ornaments)
            {
                var captured = orn;
                var btn = new Button
                {
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = new Vector2(0, 38),
                    ClipText = true,
                    TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                    ExpandIcon = true,
                    Text = captured.Name,
                    TooltipText = $"{captured.Name} (#{captured.OrnamentId} • m{captured.ModelId:D4}b{captured.BodyId:D4} v{captured.VariantId})"
                };
                btn.AddThemeFontSizeOverride("font_size", 12);
                var tex = GetOrLoadIcon(captured.IconId);
                if (tex is not null) btn.Icon = tex;

                btn.Pressed += () =>
                {
                    _state.FashionAccessory = captured;
                    _accPickerPanel.Visible = false;
                    RefreshFashionCard();
                    GlamourChanged?.Invoke();
                    RefocusLastOpener();
                };
                _accResultsBox.AddChild(btn);
            }
            return;
        }

        var results = _equipment.SearchAccessories(
            _activeAccPickerSlot,
            _accSearchEdit.Text,
            maxResults: 55,
            filterClan: _state.Clan,
            filterGender: _state.Gender,
            onlyCompatible: _accOnlyCompatCheck.ButtonPressed);

        if (results.Count == 0)
        {
            _accResultsBox.AddChild(new Label { Text = L.T("glam.acc.not_found"), Modulate = new Color(0.7f, 0.72f, 0.78f) });
            return;
        }

        foreach (var acc in results)
        {
            var captured = acc;
            bool compat = captured.CanBeEquippedBy(_state.Clan, _state.Gender);
            string dyeTag = captured.DyeCount >= 2 ? " [2c]" : captured.DyeCount == 1 ? " [1c]" : "";
            string prefix = compat ? "" : "🔒 ";

            var btn = new Button
            {
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 38),
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                ExpandIcon = true,
                Disabled = !compat,
                Text = $"{prefix}{captured.Name}{dyeTag}",
                TooltipText = $"{captured.Name} (Lv.{captured.EquipLevel} • a{captured.ModelId:D4} v{captured.VariantId})"
            };
            btn.AddThemeFontSizeOverride("font_size", 12);
            var tex = GetOrLoadIcon(captured.IconId);
            if (tex is not null) btn.Icon = tex;

            btn.Pressed += () =>
            {
                _state.Accessories[_activeAccPickerSlot].Item = captured;
                _accPickerPanel.Visible = false;
                RefreshAccessoryCard(_activeAccPickerSlot);
                GlamourChanged?.Invoke();
                RefocusLastOpener();
            };
            _accResultsBox.AddChild(btn);
        }
    }

    private void OpenDyePickerForAccessory(AccessorySlot slot, int channel)
    {
        _activeDyeAccSlot = slot;
        OpenDyePickerForTarget(DyeTargetKind.Accessory, slot.ToLocalizedName(), channel);
    }

    private void OpenDyePickerForTarget(DyeTargetKind kind, string title, int channel)
    {
        _lastOpenerControl = GetViewport()?.GuiGetFocusOwner();
        _activeDyeTargetKind = kind;
        _activeDyeChannel = channel;
        _setPickerPanel.Visible = false;
        _itemPickerPanel.Visible = false;
        _weaponPickerPanel.Visible = false;
        _accPickerPanel.Visible = false;
        _dyePickerPanel.Visible = true;
        _dyePickerTitle.Text = L.F("glam.dye_title", title, channel);
        RefreshDyeGrid();
        FocusFirstChildButton(_dyeGrid, _dyeSearchEdit);
    }

    private void ApplyDyeToCurrentTarget(uint dyeId)
    {
        switch (_activeDyeTargetKind)
        {
            case DyeTargetKind.Armor:
                var eq = _state.Equipment[_activeDyeSlot];
                if (_activeDyeChannel == 1) eq.Dye1Id = dyeId; else eq.Dye2Id = dyeId;
                RefreshSlotCard(_activeDyeSlot);
                break;

            case DyeTargetKind.Accessory:
                var acc = _state.Accessories[_activeDyeAccSlot];
                if (_activeDyeChannel == 1) acc.Dye1Id = dyeId; else acc.Dye2Id = dyeId;
                RefreshAccessoryCard(_activeDyeAccSlot);
                break;

            case DyeTargetKind.MainHand:
                if (_activeDyeChannel == 1) _state.MainHand.Dye1Id = dyeId; else _state.MainHand.Dye2Id = dyeId;
                RefreshWeaponCards();
                break;

            case DyeTargetKind.OffHand:
                if (_activeDyeChannel == 1) _state.OffHand.Dye1Id = dyeId; else _state.OffHand.Dye2Id = dyeId;
                RefreshWeaponCards();
                break;
        }
    }

    private void RefreshExtraCards()
    {
        RefreshWeaponCards();
        RefreshFashionCard();
        foreach (AccessorySlot slot in Enum.GetValues<AccessorySlot>())
            RefreshAccessoryCard(slot);
    }

    private void RefreshWeaponCards()
    {
        if (_mainHandWidgets is null) return;
        _sheatheWeaponsCheck.SetPressedNoSignal(_state.WeaponsSheathed);

        UpdateWeaponWidget(_mainHandWidgets, _state.MainHand, L.T("glam.weapon.empty_mh"));
        UpdateWeaponWidget(_offHandWidgets, _state.OffHand, L.T("glam.weapon.empty_oh"));
    }

    private void UpdateWeaponWidget(SlotRowWidgets w, EquippedWeaponState st, string emptyText)
    {
        if (st.Item is { } item)
        {
            w.ItemName.Text = item.Name;
            w.Icon.Texture = GetOrLoadIcon(item.IconId);
            w.ClearBtn.Disabled = false;
            w.Dye1Btn.Disabled = item.DyeCount == 0;
            w.Dye2Btn.Disabled = item.DyeCount < 2;
        }
        else
        {
            w.ItemName.Text = emptyText;
            w.Icon.Texture = null;
            w.ClearBtn.Disabled = true;
            w.Dye1Btn.Disabled = true;
            w.Dye2Btn.Disabled = true;
        }
        UpdateDyeButtonVisual(w.Dye1Swatch, w.Dye1Btn, st.Dye1Id, L.T("glam.dye1"));
        UpdateDyeButtonVisual(w.Dye2Swatch, w.Dye2Btn, st.Dye2Id, L.T("glam.dye2"));
    }

    private void RefreshAccessoryCard(AccessorySlot slot)
    {
        if (!_accWidgets.TryGetValue(slot, out var w)) return;
        var st = _state.Accessories[slot];
        if (st.Item is { } item)
        {
            w.ItemName.Text = item.Name;
            w.Icon.Texture = GetOrLoadIcon(item.IconId);
            w.ClearBtn.Disabled = false;
            w.Dye1Btn.Disabled = item.DyeCount == 0;
            w.Dye2Btn.Disabled = item.DyeCount < 2;
        }
        else
        {
            w.ItemName.Text = L.T("glam.acc.empty");
            w.Icon.Texture = null;
            w.ClearBtn.Disabled = true;
            w.Dye1Btn.Disabled = true;
            w.Dye2Btn.Disabled = true;
        }
        UpdateDyeButtonVisual(w.Dye1Swatch, w.Dye1Btn, st.Dye1Id, L.T("glam.dye1"));
        UpdateDyeButtonVisual(w.Dye2Swatch, w.Dye2Btn, st.Dye2Id, L.T("glam.dye2"));
    }

    private void RefreshFashionCard()
    {
        if (_fashionNameLabel is null) return;
        if (_state.FashionAccessory is { } orn)
        {
            _fashionNameLabel.Text = orn.Name;
            _fashionIcon.Texture = GetOrLoadIcon(orn.IconId);
            _fashionClearBtn.Disabled = false;
        }
        else
        {
            _fashionNameLabel.Text = L.T("glam.fashion.empty");
            _fashionIcon.Texture = null;
            _fashionClearBtn.Disabled = true;
        }
    }

    private void ClearExtraEquipmentState()
    {
        foreach (var acc in _state.Accessories.Values)
        {
            acc.Item = null;
            acc.Dye1Id = 0;
            acc.Dye2Id = 0;
        }
        _state.MainHand.Item = null;
        _state.MainHand.Dye1Id = 0;
        _state.MainHand.Dye2Id = 0;
        _state.OffHand.Item = null;
        _state.OffHand.Dye1Id = 0;
        _state.OffHand.Dye2Id = 0;
        _state.FashionAccessory = null;
        _weaponPickerPanel.Visible = false;
        _accPickerPanel.Visible = false;
    }

    private bool CloseExtraOpenDrawers()
    {
        if (_weaponPickerPanel is { Visible: true })
        {
            _weaponPickerPanel.Visible = false;
            RefocusLastOpener();
            return true;
        }
        if (_accPickerPanel is { Visible: true })
        {
            _accPickerPanel.Visible = false;
            RefocusLastOpener();
            return true;
        }
        return false;
    }

    private void OnExtrasRaceOrGenderChanged(List<string> removed)
    {
        foreach (var acc in _state.Accessories.Values)
        {
            if (acc.Item is not null && !acc.Item.CanBeEquippedBy(_state.Clan, _state.Gender))
            {
                removed.Add(acc.Item.Name);
                acc.Item = null;
                acc.Dye1Id = 0;
                acc.Dye2Id = 0;
            }
        }
        if (_state.MainHand.Item is not null && !_state.MainHand.Item.CanBeEquippedBy(_state.Clan, _state.Gender))
        {
            removed.Add(_state.MainHand.Item.Name);
            _state.MainHand.Item = null;
            _state.MainHand.Dye1Id = 0;
            _state.MainHand.Dye2Id = 0;
        }
        if (_state.OffHand.Item is not null && !_state.OffHand.Item.CanBeEquippedBy(_state.Clan, _state.Gender))
        {
            removed.Add(_state.OffHand.Item.Name);
            _state.OffHand.Item = null;
            _state.OffHand.Dye1Id = 0;
            _state.OffHand.Dye2Id = 0;
        }

        if (_weaponPickerPanel.Visible)
            RefreshWeaponSearchResults();
        if (_accPickerPanel.Visible)
            RefreshAccessorySearchResults();
    }
}
