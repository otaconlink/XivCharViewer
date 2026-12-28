using Godot;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

/// <summary>
/// Interactive Photo Preview & Canvas Crop Modal (Aether & Gold theme).
/// Shown before exporting photos that include the skybox/background so the user can choose
/// aspect ratio presets (Original, Livre, 16:9, 9:16, 4:5, 1:1, 3:4) and frame the exact canvas crop.
/// </summary>
public sealed partial class PhotoCropDialog : Control
{
    public event Action<Image>? SaveAsRequested;
    public event Action<Image>? QuickSaveRequested;

    private readonly CropPreviewCanvas _canvas;
    private readonly Label _infoLabel;
    private readonly Button _saveAsBtn;
    private readonly HBoxContainer _xboxPromptRow;
    private readonly List<(Button Btn, float? Ratio)> _presetButtons = new();
    private int _selectedPresetIndex;
    private Image? _sourceImage;

    public PhotoCropDialog()
    {
        Visible = false;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        // Dimmed backdrop covering the full studio window
        var dimBg = new ColorRect
        {
            Color = new Color(0.02f, 0.03f, 0.06f, 0.78f),
            MouseFilter = MouseFilterEnum.Stop
        };
        dimBg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(dimBg);

        // Centered modal card
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Pass };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var modal = new PanelContainer
        {
            CustomMinimumSize = new Vector2(920, 650)
        };
        modal.AddThemeStyleboxOverride("panel", XivTheme.CreateInspectorDrawerBox());
        center.AddChild(modal);

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 10);
        modal.AddChild(root);

        // Header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        header.AddChild(new ColorRect { Color = XivTheme.AccentGold, CustomMinimumSize = new Vector2(3, 20) });
        var titleLbl = new Label
        {
            Text = L.T("crop.title"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = XivTheme.TextGold
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 14);
        header.AddChild(titleLbl);

        var closeBtn = new Button { Text = "✕", CustomMinimumSize = new Vector2(30, 26) };
        closeBtn.Pressed += () => Visible = false;
        header.AddChild(closeBtn);
        root.AddChild(header);

        // Aspect Ratio Preset Bar
        var presetRow = new HBoxContainer();
        presetRow.AddThemeConstantOverride("separation", 6);
        var ratioLbl = new Label { Text = L.T("crop.ratio"), Modulate = XivTheme.TextMuted };
        ratioLbl.AddThemeFontSizeOverride("font_size", 12);
        presetRow.AddChild(ratioLbl);

        AddPresetButton(presetRow, L.T("crop.original"), -1f);
        AddPresetButton(presetRow, L.T("crop.free"), null);
        AddPresetButton(presetRow, "16:9", 16f / 9f);
        AddPresetButton(presetRow, "9:16", 9f / 16f);
        AddPresetButton(presetRow, "4:5", 4f / 5f);
        AddPresetButton(presetRow, "3:4", 3f / 4f);
        AddPresetButton(presetRow, "1:1", 1f);
        root.AddChild(presetRow);

        // Interactive Crop Preview Area
        var frame = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.04f, 0.07f, 0.96f),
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
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        });
        root.AddChild(frame);

        _canvas = new CropPreviewCanvas
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _canvas.CropChanged += UpdateInfoLabel;
        frame.AddChild(_canvas);

        // Bottom Bar (live resolution readout + actions)
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);

        _infoLabel = new Label
        {
            Text = L.T("crop.hint"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = XivTheme.TextMuted,
            ClipText = true
        };
        _infoLabel.AddThemeFontSizeOverride("font_size", 12);
        footer.AddChild(_infoLabel);

        var cancelBtn = new Button { Text = L.T("crop.cancel") };
        XivTheme.StylePillActionButton(cancelBtn);
        cancelBtn.Pressed += () => Visible = false;
        footer.AddChild(cancelBtn);

        var quickSaveBtn = new Button
        {
            Text = L.T("photo.quick_save")
        };
        XivTheme.StylePillActionButton(quickSaveBtn);
        quickSaveBtn.Pressed += () =>
        {
            var cropped = BuildCroppedImage();
            Visible = false;
            if (cropped is not null)
                QuickSaveRequested?.Invoke(cropped);
        };
        footer.AddChild(quickSaveBtn);

        _saveAsBtn = new Button
        {
            Text = L.T("photo.export_png")
        };
        XivTheme.StylePillActionButton(_saveAsBtn, highlighted: true);
        _saveAsBtn.Pressed += () =>
        {
            var cropped = BuildCroppedImage();
            Visible = false;
            if (cropped is not null)
                SaveAsRequested?.Invoke(cropped);
        };
        footer.AddChild(_saveAsBtn);

        root.AddChild(footer);

        // Xbox Series glyph strip shown automatically in Gamepad mode
        _xboxPromptRow = new HBoxContainer
        {
            Visible = InputModeManager.IsGamepad,
            Alignment = BoxContainer.AlignmentMode.End
        };
        _xboxPromptRow.AddThemeConstantOverride("separation", 12);
        _xboxPromptRow.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.LS, L.T("gp.move"), 17f));
        _xboxPromptRow.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.RS, L.T("gp.resize"), 17f));
        _xboxPromptRow.AddChild(XboxGlyph.CreateDualPrompt(XboxButtonGlyph.LB, XboxButtonGlyph.RB, L.T("gp.ratio"), 17f));
        _xboxPromptRow.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.A, L.T("gp.select"), 17f));
        _xboxPromptRow.AddChild(XboxGlyph.CreatePrompt(XboxButtonGlyph.B, L.T("crop.cancel"), 17f));
        root.AddChild(_xboxPromptRow);
    }

    public override void _EnterTree()
    {
        InputModeManager.ModeChanged += OnInputModeChanged;
        _xboxPromptRow.Visible = InputModeManager.IsGamepad;
    }

    public override void _ExitTree()
    {
        InputModeManager.ModeChanged -= OnInputModeChanged;
    }

    private void OnInputModeChanged(UiInputMode mode)
    {
        _xboxPromptRow.Visible = mode == UiInputMode.Gamepad;
    }

    public void OpenWithImage(Image capturedImage)
    {
        _sourceImage = capturedImage;
        _canvas.SetImage(capturedImage);
        SelectPreset(0); // Default: Original (Full Canvas)
        UpdateInfoLabel();
        Visible = true;
        if (InputModeManager.IsGamepad)
            Callable.From(() => _saveAsBtn.GrabFocus()).CallDeferred();
    }

    public void CyclePreset(int delta)
    {
        if (_presetButtons.Count == 0) return;
        int next = (_selectedPresetIndex + delta + _presetButtons.Count) % _presetButtons.Count;
        SelectPreset(next);
    }

    public override void _Process(double delta)
    {
        if (!Visible || _sourceImage is null)
            return;

        var pads = Input.GetConnectedJoypads();
        if (pads.Count == 0) return;

        float dt = (float)delta;
        foreach (int dev in pads)
        {
            float lx = Input.GetJoyAxis(dev, JoyAxis.LeftX);
            float ly = Input.GetJoyAxis(dev, JoyAxis.LeftY);
            if (Mathf.Abs(lx) > 0.20f || Mathf.Abs(ly) > 0.20f)
                _canvas.NudgeCropPosition(new Vector2(lx, ly) * dt * 420f);

            float rx = Input.GetJoyAxis(dev, JoyAxis.RightX);
            float ry = Input.GetJoyAxis(dev, JoyAxis.RightY);
            if (Mathf.Abs(rx) > 0.20f || Mathf.Abs(ry) > 0.20f)
                _canvas.NudgeCropSize(new Vector2(rx, ry) * dt * 360f);
        }
    }

    private void AddPresetButton(HBoxContainer row, string label, float? ratio)
    {
        int idx = _presetButtons.Count;
        var btn = new Button { Text = label };
        btn.AddThemeFontSizeOverride("font_size", 11);
        XivTheme.StylePillActionButton(btn, highlighted: idx == 0);
        btn.Pressed += () => SelectPreset(idx);
        row.AddChild(btn);
        _presetButtons.Add((btn, ratio));
    }

    private void SelectPreset(int index)
    {
        _selectedPresetIndex = index;
        for (int i = 0; i < _presetButtons.Count; i++)
            XivTheme.StylePillActionButton(_presetButtons[i].Btn, highlighted: i == index);

        float? ratio = _presetButtons[index].Ratio;
        if (ratio is < 0f)
            _canvas.ResetToFullCanvas();
        else
            _canvas.SetAspectRatio(ratio);

        UpdateInfoLabel();
    }

    private void UpdateInfoLabel()
    {
        if (_sourceImage is null) return;
        var rect = _canvas.GetPixelCropRect();
        _infoLabel.Text = L.F("crop.info", rect.Size.X, rect.Size.Y, _sourceImage.GetWidth(), _sourceImage.GetHeight());
    }

    private Image? BuildCroppedImage()
    {
        if (_sourceImage is null) return null;
        var rect = _canvas.GetPixelCropRect();
        return _sourceImage.GetRegion(rect);
    }

    private sealed partial class CropPreviewCanvas : Control
    {
        public event Action? CropChanged;

        private ImageTexture? _texture;
        private Vector2I _imgSize = new(1, 1);
        private Rect2 _imgDrawRect;

        // Crop box in pixel coordinates of the source image
        private Rect2 _cropPx = new(0, 0, 1, 1);
        private float? _lockedAspect; // width / height, or null for free-form

        private enum DragMode { None, Move, NW, NE, SW, SE }
        private DragMode _dragMode = DragMode.None;
        private Vector2 _dragStartMouse;
        private Rect2 _dragStartCrop;

        private const float HandleRadiusMouse = 16f;
        private const float HandleRadiusTouch = 30f;
        private const float MinCropPx = 64f;
        private int _activeTouchIndex = -1;

        public void NudgeCropPosition(Vector2 deltaPx)
        {
            if (_texture is null) return;
            float nx = Mathf.Clamp(_cropPx.Position.X + deltaPx.X, 0f, _imgSize.X - _cropPx.Size.X);
            float ny = Mathf.Clamp(_cropPx.Position.Y + deltaPx.Y, 0f, _imgSize.Y - _cropPx.Size.Y);
            _cropPx = new Rect2(nx, ny, _cropPx.Size.X, _cropPx.Size.Y);
            QueueRedraw();
            CropChanged?.Invoke();
        }

        public void NudgeCropSize(Vector2 deltaPx)
        {
            if (_texture is null) return;
            _dragStartCrop = _cropPx;
            ApplyCornerResize(DragMode.SE, deltaPx);
            QueueRedraw();
            CropChanged?.Invoke();
        }

        public void SetImage(Image img)
        {
            _imgSize = new Vector2I(Math.Max(1, img.GetWidth()), Math.Max(1, img.GetHeight()));
            _texture = ImageTexture.CreateFromImage(img);
            _lockedAspect = null;
            _cropPx = new Rect2(0, 0, _imgSize.X, _imgSize.Y);
            QueueRedraw();
        }

        public void ResetToFullCanvas()
        {
            _lockedAspect = null;
            _cropPx = new Rect2(0, 0, _imgSize.X, _imgSize.Y);
            QueueRedraw();
            CropChanged?.Invoke();
        }

        public void SetAspectRatio(float? aspect)
        {
            _lockedAspect = aspect;
            if (aspect.HasValue && aspect.Value > 0.01f)
            {
                float target = aspect.Value;
                float imgW = _imgSize.X;
                float imgH = _imgSize.Y;

                float w, h;
                if (imgW / imgH > target)
                {
                    h = imgH * 0.94f;
                    w = h * target;
                }
                else
                {
                    w = imgW * 0.94f;
                    h = w / target;
                }

                // Keep centered on current crop center when switching presets
                var curCenter = _cropPx.GetCenter();
                float x = Mathf.Clamp(curCenter.X - w * 0.5f, 0f, imgW - w);
                float y = Mathf.Clamp(curCenter.Y - h * 0.5f, 0f, imgH - h);
                _cropPx = new Rect2(x, y, w, h);
            }
            QueueRedraw();
            CropChanged?.Invoke();
        }

        public Rect2I GetPixelCropRect()
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(_cropPx.Position.X), 0, Math.Max(0, _imgSize.X - 1));
            int y = Mathf.Clamp(Mathf.RoundToInt(_cropPx.Position.Y), 0, Math.Max(0, _imgSize.Y - 1));
            int w = Mathf.Clamp(Mathf.RoundToInt(_cropPx.Size.X), 1, _imgSize.X - x);
            int h = Mathf.Clamp(Mathf.RoundToInt(_cropPx.Size.Y), 1, _imgSize.Y - y);
            return new Rect2I(x, y, w, h);
        }

        public override void _Draw()
        {
            if (_texture is null || Size.X < 10 || Size.Y < 10)
                return;

            float scale = MathF.Min(Size.X / _imgSize.X, Size.Y / _imgSize.Y);
            float drawW = _imgSize.X * scale;
            float drawH = _imgSize.Y * scale;
            _imgDrawRect = new Rect2((Size.X - drawW) * 0.5f, (Size.Y - drawH) * 0.5f, drawW, drawH);

            DrawTextureRect(_texture, _imgDrawRect, tile: false);

            Rect2 scrCrop = PixelToScreen(_cropPx);
            var dim = new Color(0.02f, 0.03f, 0.06f, 0.62f);

            // 4 dimmed mask regions outside crop box
            DrawRect(new Rect2(_imgDrawRect.Position.X, _imgDrawRect.Position.Y, _imgDrawRect.Size.X, MathF.Max(0, scrCrop.Position.Y - _imgDrawRect.Position.Y)), dim);
            DrawRect(new Rect2(_imgDrawRect.Position.X, scrCrop.End.Y, _imgDrawRect.Size.X, MathF.Max(0, _imgDrawRect.End.Y - scrCrop.End.Y)), dim);
            DrawRect(new Rect2(_imgDrawRect.Position.X, scrCrop.Position.Y, MathF.Max(0, scrCrop.Position.X - _imgDrawRect.Position.X), scrCrop.Size.Y), dim);
            DrawRect(new Rect2(scrCrop.End.X, scrCrop.Position.Y, MathF.Max(0, _imgDrawRect.End.X - scrCrop.End.X), scrCrop.Size.Y), dim);

            // Subtle Rule-of-Thirds composition lines
            var thirdCol = new Color(1f, 1f, 1f, 0.22f);
            for (int i = 1; i <= 2; i++)
            {
                float gx = scrCrop.Position.X + scrCrop.Size.X * (i / 3f);
                float gy = scrCrop.Position.Y + scrCrop.Size.Y * (i / 3f);
                DrawLine(new Vector2(gx, scrCrop.Position.Y), new Vector2(gx, scrCrop.End.Y), thirdCol, 1f);
                DrawLine(new Vector2(scrCrop.Position.X, gy), new Vector2(scrCrop.End.X, gy), thirdCol, 1f);
            }

            // Champagne-gold crop frame border
            DrawRect(scrCrop, XivTheme.AccentGold, filled: false, width: 2f);

            // 4 draggable corner handles
            Vector2[] corners =
            [
                scrCrop.Position,
                new(scrCrop.End.X, scrCrop.Position.Y),
                new(scrCrop.Position.X, scrCrop.End.Y),
                scrCrop.End
            ];
            foreach (var c in corners)
            {
                var hRect = new Rect2(c.X - 5.5f, c.Y - 5.5f, 11f, 11f);
                DrawRect(hRect, XivTheme.AccentGold, filled: true);
                DrawRect(hRect, new Color(0.06f, 0.08f, 0.14f), filled: false, width: 1.5f);
            }
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (_texture is null || _imgDrawRect.Size.X <= 1f) return;

            if (@event is InputEventScreenTouch st)
            {
                if (st.Pressed && _activeTouchIndex == -1)
                {
                    _activeTouchIndex = st.Index;
                    BeginPointerDrag(st.Position, HandleRadiusTouch);
                }
                else if (!st.Pressed && st.Index == _activeTouchIndex)
                {
                    _activeTouchIndex = -1;
                    _dragMode = DragMode.None;
                }
                AcceptEvent();
                return;
            }
            if (@event is InputEventScreenDrag sd && sd.Index == _activeTouchIndex && _dragMode != DragMode.None)
            {
                UpdatePointerDrag(sd.Position);
                AcceptEvent();
                return;
            }

            if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Device != -1)
            {
                if (mb.Pressed)
                    BeginPointerDrag(mb.Position, HandleRadiusMouse);
                else
                    _dragMode = DragMode.None;
                AcceptEvent();
            }
            else if (@event is InputEventMouseMotion mm && mm.Device != -1 && _dragMode != DragMode.None)
            {
                UpdatePointerDrag(mm.Position);
                AcceptEvent();
            }
        }

        private void BeginPointerDrag(Vector2 mp, float handleRadius)
        {
            Rect2 scrCrop = PixelToScreen(_cropPx);
            if (mp.DistanceTo(scrCrop.Position) <= handleRadius) _dragMode = DragMode.NW;
            else if (mp.DistanceTo(new Vector2(scrCrop.End.X, scrCrop.Position.Y)) <= handleRadius) _dragMode = DragMode.NE;
            else if (mp.DistanceTo(new Vector2(scrCrop.Position.X, scrCrop.End.Y)) <= handleRadius) _dragMode = DragMode.SW;
            else if (mp.DistanceTo(scrCrop.End) <= handleRadius) _dragMode = DragMode.SE;
            else if (scrCrop.HasPoint(mp)) _dragMode = DragMode.Move;
            else if (_imgDrawRect.HasPoint(mp))
            {
                var pxClick = ScreenToPixel(mp);
                float nx = Mathf.Clamp(pxClick.X - _cropPx.Size.X * 0.5f, 0f, _imgSize.X - _cropPx.Size.X);
                float ny = Mathf.Clamp(pxClick.Y - _cropPx.Size.Y * 0.5f, 0f, _imgSize.Y - _cropPx.Size.Y);
                _cropPx.Position = new Vector2(nx, ny);
                _dragMode = DragMode.Move;
                QueueRedraw();
                CropChanged?.Invoke();
            }

            _dragStartMouse = mp;
            _dragStartCrop = _cropPx;
        }

        private void UpdatePointerDrag(Vector2 mp)
        {
            Vector2 deltaPx = (mp - _dragStartMouse) * (_imgSize.X / _imgDrawRect.Size.X);
            if (_dragMode == DragMode.Move)
            {
                float nx = Mathf.Clamp(_dragStartCrop.Position.X + deltaPx.X, 0f, _imgSize.X - _dragStartCrop.Size.X);
                float ny = Mathf.Clamp(_dragStartCrop.Position.Y + deltaPx.Y, 0f, _imgSize.Y - _dragStartCrop.Size.Y);
                _cropPx = new Rect2(nx, ny, _dragStartCrop.Size.X, _dragStartCrop.Size.Y);
            }
            else
            {
                ApplyCornerResize(_dragMode, deltaPx);
            }

            QueueRedraw();
            CropChanged?.Invoke();
        }

        private void ApplyCornerResize(DragMode corner, Vector2 deltaPx)
        {
            float left = _dragStartCrop.Position.X;
            float top = _dragStartCrop.Position.Y;
            float right = _dragStartCrop.End.X;
            float bottom = _dragStartCrop.End.Y;

            // Anchor is the opposite corner; clamp moving handle to stay on its valid side
            bool isLeft = corner is DragMode.NW or DragMode.SW;
            bool isTop = corner is DragMode.NW or DragMode.NE;
            float anchorX = isLeft ? right : left;
            float anchorY = isTop ? bottom : top;
            float moveX = (isLeft ? left : right) + deltaPx.X;
            float moveY = (isTop ? top : bottom) + deltaPx.Y;

            moveX = isLeft
                ? Mathf.Clamp(moveX, 0f, MathF.Max(0f, anchorX - MinCropPx))
                : Mathf.Clamp(moveX, MathF.Min(_imgSize.X, anchorX + MinCropPx), _imgSize.X);
            moveY = isTop
                ? Mathf.Clamp(moveY, 0f, MathF.Max(0f, anchorY - MinCropPx))
                : Mathf.Clamp(moveY, MathF.Min(_imgSize.Y, anchorY + MinCropPx), _imgSize.Y);

            float newW = MathF.Max(MinCropPx, isLeft ? anchorX - moveX : moveX - anchorX);
            float newH = MathF.Max(MinCropPx, isTop ? anchorY - moveY : moveY - anchorY);

            if (_lockedAspect.HasValue && _lockedAspect.Value > 0.01f)
            {
                float ratio = _lockedAspect.Value;
                float maxW = corner is DragMode.NW or DragMode.SW ? anchorX : (_imgSize.X - anchorX);
                float maxH = corner is DragMode.NW or DragMode.NE ? anchorY : (_imgSize.Y - anchorY);

                // Drive size from whichever axis fits cleanly inside bounds
                if (newW / newH > ratio)
                    newH = newW / ratio;
                else
                    newW = newH * ratio;

                if (newW > maxW)
                {
                    newW = maxW;
                    newH = newW / ratio;
                }
                if (newH > maxH)
                {
                    newH = maxH;
                    newW = newH * ratio;
                }
                if (newW < MinCropPx || newH < MinCropPx)
                    return;
            }

            float x0 = corner is DragMode.NW or DragMode.SW ? anchorX - newW : anchorX;
            float y0 = corner is DragMode.NW or DragMode.NE ? anchorY - newH : anchorY;
            x0 = Mathf.Clamp(x0, 0f, _imgSize.X - newW);
            y0 = Mathf.Clamp(y0, 0f, _imgSize.Y - newH);

            _cropPx = new Rect2(x0, y0, newW, newH);
        }

        private Rect2 PixelToScreen(Rect2 px)
        {
            float sx = _imgDrawRect.Size.X / _imgSize.X;
            float sy = _imgDrawRect.Size.Y / _imgSize.Y;
            return new Rect2(
                _imgDrawRect.Position.X + px.Position.X * sx,
                _imgDrawRect.Position.Y + px.Position.Y * sy,
                px.Size.X * sx,
                px.Size.Y * sy);
        }

        private Vector2 ScreenToPixel(Vector2 scr)
        {
            return new Vector2(
                (scr.X - _imgDrawRect.Position.X) * (_imgSize.X / _imgDrawRect.Size.X),
                (scr.Y - _imgDrawRect.Position.Y) * (_imgSize.Y / _imgDrawRect.Size.Y));
        }
    }
}
