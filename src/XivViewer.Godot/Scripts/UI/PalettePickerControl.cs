using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

/// <summary>
/// Authentic FFXIV 8-column x 24-row (192 colors) palette picker backed by human.cmp.
/// </summary>
public sealed partial class PalettePickerControl : VBoxContainer
{
    public event Action<int, RgbaColor>? ColorSelected;

    private readonly string _title;
    private readonly Button _headerButton;
    private readonly Panel _previewSwatch;
    private readonly PanelContainer _gridPanel;
    private readonly GridContainer _grid;

    private RgbaColor[] _palette = [];
    private int _selectedIndex;
    private readonly List<Button> _swatchButtons = new();

    public PalettePickerControl(string title)
    {
        _title = title;
        AddThemeConstantOverride("separation", 6);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 8);
        AddChild(headerRow);

        _previewSwatch = new Panel
        {
            CustomMinimumSize = new Vector2(28, 28)
        };
        headerRow.AddChild(_previewSwatch);

        _headerButton = new Button
        {
            Text = $"{_title}  ▾",
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _headerButton.Pressed += ToggleExpanded;
        headerRow.AddChild(_headerButton);

        _gridPanel = new PanelContainer
        {
            Visible = false
        };
        var panelStyle = new StyleBoxFlat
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
        };
        _gridPanel.AddThemeStyleboxOverride("panel", panelStyle);
        AddChild(_gridPanel);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 220),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };
        _gridPanel.AddChild(scroll);

        _grid = new GridContainer
        {
            Columns = CharacterPaletteService.PaletteColumns,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _grid.AddThemeConstantOverride("h_separation", 3);
        _grid.AddThemeConstantOverride("v_separation", 3);
        scroll.AddChild(_grid);
    }

    public void SetPalette(RgbaColor[] palette, int selectedIndex)
    {
        _palette = palette;
        _selectedIndex = Math.Clamp(selectedIndex, 0, Math.Max(0, palette.Length - 1));

        foreach (Node child in _grid.GetChildren())
            child.QueueFree();
        _swatchButtons.Clear();

        for (int i = 0; i < palette.Length; i++)
        {
            int idx = i;
            var c = palette[i];
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(36, 24),
                TooltipText = $"{_title} #{idx + 1} (RGB {c.R}, {c.G}, {c.B})",
                FocusMode = FocusModeEnum.All
            };
            ApplySwatchStyle(btn, c, idx == _selectedIndex);
            btn.Pressed += () => SelectIndex(idx, notify: true);
            _grid.AddChild(btn);
            _swatchButtons.Add(btn);
        }

        UpdateHeaderPreview();
    }

    public RgbaColor SelectedColor =>
        _selectedIndex >= 0 && _selectedIndex < _palette.Length
            ? _palette[_selectedIndex]
            : new RgbaColor(255, 255, 255);

    private void SelectIndex(int newIndex, bool notify)
    {
        if (newIndex < 0 || newIndex >= _palette.Length)
            return;

        int oldIndex = _selectedIndex;
        _selectedIndex = newIndex;

        if (oldIndex >= 0 && oldIndex < _swatchButtons.Count)
            ApplySwatchStyle(_swatchButtons[oldIndex], _palette[oldIndex], isSelected: false);

        if (_selectedIndex >= 0 && _selectedIndex < _swatchButtons.Count)
            ApplySwatchStyle(_swatchButtons[_selectedIndex], _palette[_selectedIndex], isSelected: true);

        UpdateHeaderPreview();

        if (notify)
            ColorSelected?.Invoke(_selectedIndex, _palette[_selectedIndex]);
    }

    public bool IsOpen => _gridPanel.Visible;

    /// <summary>
    /// Collapses the palette grid if expanded and returns D-Pad focus cleanly to its header button.
    /// </summary>
    public bool CloseAndRefocus()
    {
        if (!_gridPanel.Visible)
            return false;

        _gridPanel.Visible = false;
        UpdateHeaderPreview();
        _headerButton.GrabFocus();
        return true;
    }

    private void ToggleExpanded()
    {
        _gridPanel.Visible = !_gridPanel.Visible;
        UpdateHeaderPreview();

        if (_gridPanel.Visible && InputModeManager.IsGamepad && _selectedIndex >= 0 && _selectedIndex < _swatchButtons.Count)
        {
            var targetSwatch = _swatchButtons[_selectedIndex];
            Callable.From(() =>
            {
                if (IsInstanceValid(targetSwatch))
                    targetSwatch.GrabFocus();
            }).CallDeferred();
        }
    }

    private void UpdateHeaderPreview()
    {
        var c = SelectedColor;
        var swatchStyle = new StyleBoxFlat
        {
            BgColor = new Color(c.Rf, c.Gf, c.Bf, 1f),
            BorderColor = new Color(0.85f, 0.85f, 0.9f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3
        };
        _previewSwatch.AddThemeStyleboxOverride("panel", swatchStyle);

        string arrow = _gridPanel.Visible ? "▴" : "▾";
        _headerButton.Text = $"{_title} (#{_selectedIndex + 1})  {arrow}";
    }

    private static void ApplySwatchStyle(Button btn, RgbaColor c, bool isSelected)
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color(c.Rf, c.Gf, c.Bf, 1f),
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            BorderColor = isSelected ? new Color(1f, 0.92f, 0.55f) : new Color(0f, 0f, 0f, 0.35f),
            BorderWidthLeft = isSelected ? 2 : 1,
            BorderWidthRight = isSelected ? 2 : 1,
            BorderWidthTop = isSelected ? 2 : 1,
            BorderWidthBottom = isSelected ? 2 : 1
        };

        var focus = (StyleBoxFlat)style.Duplicate();
        focus.BorderColor = new Color(1f, 1f, 1f);
        focus.BorderWidthLeft = 3;
        focus.BorderWidthRight = 3;
        focus.BorderWidthTop = 3;
        focus.BorderWidthBottom = 3;

        btn.AddThemeStyleboxOverride("normal", style);
        btn.AddThemeStyleboxOverride("hover", style);
        btn.AddThemeStyleboxOverride("pressed", style);
        btn.AddThemeStyleboxOverride("focus", focus);
    }
}
