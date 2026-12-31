using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;
using XivViewer.Godot.Rendering;

namespace XivViewer.Godot.UI;

/// <summary>
/// Offscreen high-resolution 2D compositor for publication-grade Community Exports:
/// - Glamour Card (Eorzea Collection style — 1920x1080 Landscape or 1080x1350 Portrait)
/// - Artist Turnaround Sheet (2560x1440 QHD — 4 aligned views + official #HEX color palette)
/// </summary>
public static class CommunityExportCompositor
{
    private readonly record struct CardPalette(
        Color BgOuter,
        Color BgPanel,
        Color BgItemRow,
        Color BorderMain,
        Color BorderSoft,
        Color TextTitle,
        Color TextPrimary,
        Color TextMuted,
        Color Accent);

    private static CardPalette GetCardPalette(GlamourCardTheme theme) => theme switch
    {
        GlamourCardTheme.ParchmentLight => new CardPalette(
            BgOuter: new Color(0.95f, 0.93f, 0.89f, 1f),
            BgPanel: new Color(0.99f, 0.97f, 0.94f, 0.98f),
            BgItemRow: new Color(0.92f, 0.89f, 0.83f, 0.94f),
            BorderMain: new Color(0.71f, 0.55f, 0.29f, 0.92f),
            BorderSoft: new Color(0.78f, 0.69f, 0.53f, 0.55f),
            TextTitle: new Color(0.36f, 0.24f, 0.10f, 1f),
            TextPrimary: new Color(0.14f, 0.15f, 0.18f, 1f),
            TextMuted: new Color(0.38f, 0.36f, 0.34f, 1f),
            Accent: new Color(0.68f, 0.50f, 0.22f, 1f)),

        GlamourCardTheme.MidnightMinimal => new CardPalette(
            BgOuter: new Color(0.07f, 0.08f, 0.11f, 1f),
            BgPanel: new Color(0.10f, 0.12f, 0.16f, 0.98f),
            BgItemRow: new Color(0.14f, 0.16f, 0.21f, 0.94f),
            BorderMain: new Color(0.42f, 0.68f, 0.92f, 0.72f),
            BorderSoft: new Color(0.32f, 0.42f, 0.56f, 0.42f),
            TextTitle: new Color(0.94f, 0.96f, 1.0f, 1f),
            TextPrimary: new Color(0.92f, 0.94f, 0.97f, 1f),
            TextMuted: new Color(0.64f, 0.69f, 0.77f, 1f),
            Accent: new Color(0.46f, 0.76f, 1.0f, 1f)),

        _ => new CardPalette(
            BgOuter: new Color(0.055f, 0.075f, 0.125f, 1f),
            BgPanel: new Color(0.082f, 0.108f, 0.172f, 0.98f),
            BgItemRow: new Color(0.112f, 0.146f, 0.224f, 0.94f),
            BorderMain: new Color(0.83f, 0.69f, 0.42f, 0.90f),
            BorderSoft: new Color(0.83f, 0.69f, 0.42f, 0.36f),
            TextTitle: new Color(0.95f, 0.85f, 0.62f, 1f),
            TextPrimary: new Color(0.95f, 0.96f, 0.98f, 1f),
            TextMuted: new Color(0.68f, 0.73f, 0.82f, 1f),
            Accent: new Color(0.86f, 0.72f, 0.44f, 1f))
    };

    /// <summary>
    /// Renders a Glamour Card (1920x1080 Landscape or 1080x1350 Portrait) offscreen and returns the lossless RGBA Image.
    /// </summary>
    public static async Task<Image?> RenderGlamourCardAsync(
        Node host,
        Image heroPhoto,
        bool heroIsTransparentCutout,
        GlamourCardSummary summary,
        GlamourCardLayout layout,
        GlamourCardTheme theme,
        CharacterCatalog? catalog)
    {
        Vector2I size = layout == GlamourCardLayout.Landscape16x9
            ? new Vector2I(1920, 1080)
            : new Vector2I(1080, 1350);

        var root = BuildGlamourCardControl(size, heroPhoto, heroIsTransparentCutout, summary, layout, theme, catalog);
        return await RenderControlToImageAsync(host, root, size, transparentBg: false);
    }

    /// <summary>
    /// Renders a 2560x1440 Artist Turnaround Sheet (Front, Side, Back, Face Close-up + #HEX color palette) offscreen.
    /// </summary>
    public static async Task<Image?> RenderTurnaroundSheetAsync(
        Node host,
        Image frontImg,
        Image sideImg,
        Image backImg,
        Image faceImg,
        string? titleOverride,
        string techSpecs,
        IReadOnlyList<CharacterColorSwatch> swatches,
        TurnaroundBgMode bgMode,
        bool showGuides,
        string sideLabel)
    {
        var size = new Vector2I(2560, 1440);
        bool transparent = bgMode == TurnaroundBgMode.Transparent;
        var root = BuildTurnaroundControl(
            size, frontImg, sideImg, backImg, faceImg,
            titleOverride, techSpecs, swatches, bgMode, showGuides, sideLabel);
        return await RenderControlToImageAsync(host, root, size, transparentBg: transparent);
    }

    private static async Task<Image?> RenderControlToImageAsync(Node host, Control root, Vector2I size, bool transparentBg)
    {
        var vp = new SubViewport
        {
            Size = size,
            TransparentBg = transparentBg,
            HandleInputLocally = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always
        };
        // Keep top-left anchors (0,0,0,0) with exact fixed canvas size so Godot never adds Size onto FullRect offsets!
        root.AnchorLeft = 0f;
        root.AnchorTop = 0f;
        root.AnchorRight = 0f;
        root.AnchorBottom = 0f;
        root.Position = Vector2.Zero;
        root.Size = size;
        root.CustomMinimumSize = size;
        root.ClipContents = true;

        vp.AddChild(root);
        host.AddChild(vp);

        try
        {
            // Wait 3 frames so layout, font rasterization, and texture uploads settle completely
            await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return vp.GetTexture().GetImage();
        }
        finally
        {
            vp.QueueFree();
        }
    }

    private static Control BuildGlamourCardControl(
        Vector2I size,
        Image heroPhoto,
        bool heroIsTransparent,
        GlamourCardSummary summary,
        GlamourCardLayout layout,
        GlamourCardTheme theme,
        CharacterCatalog? catalog)
    {
        var pal = GetCardPalette(theme);
        var root = new Control { CustomMinimumSize = size, Size = size };

        // Outer solid backdrop
        var outerBg = new ColorRect { Color = pal.BgOuter };
        root.AddChild(outerBg);
        outerBg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        // Decorative outer frame margin
        var frameMargin = new MarginContainer();
        frameMargin.AddThemeConstantOverride("margin_left", 28);
        frameMargin.AddThemeConstantOverride("margin_right", 28);
        frameMargin.AddThemeConstantOverride("margin_top", 26);
        frameMargin.AddThemeConstantOverride("margin_bottom", 26);
        root.AddChild(frameMargin);
        frameMargin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var framePanel = new PanelContainer { ClipContents = true };
        framePanel.AddThemeStyleboxOverride("panel", MakeBox(pal.BgPanel, pal.BorderMain, 2, 14, 22));
        frameMargin.AddChild(framePanel);

        var heroTex = ImageTexture.CreateFromImage(heroPhoto);

        if (layout == GlamourCardLayout.Landscape16x9)
        {
            var split = new HBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            split.AddThemeConstantOverride("separation", 24);
            framePanel.AddChild(split);

            var photoBox = BuildHeroPhotoPanel(heroTex, heroIsTransparent, pal);
            photoBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            photoBox.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            photoBox.SizeFlagsStretchRatio = 0.48f;
            split.AddChild(photoBox);

            var infoCol = BuildGlamourInfoColumn(summary, pal, catalog, twoColumns: false, compact: false);
            infoCol.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            infoCol.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            infoCol.SizeFlagsStretchRatio = 0.52f;
            split.AddChild(infoCol);
        }
        else
        {
            var split = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            split.AddThemeConstantOverride("separation", 18);
            framePanel.AddChild(split);

            var photoBox = BuildHeroPhotoPanel(heroTex, heroIsTransparent, pal);
            photoBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            photoBox.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            photoBox.SizeFlagsStretchRatio = 0.49f;
            split.AddChild(photoBox);

            var infoCol = BuildGlamourInfoColumn(summary, pal, catalog, twoColumns: true, compact: true);
            infoCol.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            infoCol.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            infoCol.SizeFlagsStretchRatio = 0.51f;
            split.AddChild(infoCol);
        }

        return root;
    }

    private static PanelContainer BuildHeroPhotoPanel(
        ImageTexture heroTex,
        bool isTransparentCutout,
        CardPalette pal)
    {
        var panel = new PanelContainer
        {
            ClipContents = true
        };
        panel.AddThemeStyleboxOverride("panel", MakeBox(
            isTransparentCutout ? pal.BgOuter.Lightened(0.06f) : pal.BgOuter,
            pal.BorderSoft, 1, 10, isTransparentCutout ? 16 : 0));

        var texRect = new TextureRect
        {
            Texture = heroTex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = isTransparentCutout
                ? TextureRect.StretchModeEnum.KeepAspectCentered
                : TextureRect.StretchModeEnum.KeepAspectCovered,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        panel.AddChild(texRect);
        return panel;
    }

    private static VBoxContainer BuildGlamourInfoColumn(
        GlamourCardSummary summary,
        CardPalette pal,
        CharacterCatalog? catalog,
        bool twoColumns,
        bool compact)
    {
        var col = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", compact ? 10 : 12);

        // Header block with gold vertical bar
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 14);
        headerRow.AddChild(new ColorRect
        {
            Color = pal.Accent,
            CustomMinimumSize = new Vector2(5, compact ? 54 : 68)
        });

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 3);
        var titleLbl = new Label
        {
            Text = summary.Title,
            Modulate = pal.TextTitle,
            ClipText = true
        };
        titleLbl.AddThemeFontSizeOverride("font_size", compact ? 28 : 34);
        titleCol.AddChild(titleLbl);

        string subLine = !string.IsNullOrWhiteSpace(summary.CharacterName)
            ? (!string.IsNullOrWhiteSpace(summary.ServerOrFc)
                ? $"{summary.CharacterName}  •  {summary.ServerOrFc}  •  {summary.RaceClanLabel}"
                : $"{summary.CharacterName}  •  {summary.RaceClanLabel}")
            : summary.RaceClanLabel;
        var subLbl = new Label
        {
            Text = subLine,
            Modulate = pal.TextMuted,
            ClipText = true
        };
        subLbl.AddThemeFontSizeOverride("font_size", compact ? 15 : 17);
        titleCol.AddChild(subLbl);
        headerRow.AddChild(titleCol);
        col.AddChild(headerRow);

        // Metadata badges (Lv. XX + Compatible Jobs)
        var badgeRow = new HBoxContainer();
        badgeRow.AddThemeConstantOverride("separation", 10);
        badgeRow.AddChild(MakeBadge($"Lv. {summary.MinLevel}", pal.Accent, pal.BgOuter, compact ? 14 : 15));
        badgeRow.AddChild(MakeBadge(summary.CompatibleJobsLabel, pal.BgItemRow, pal.TextPrimary, compact ? 14 : 15, pal.BorderSoft));
        col.AddChild(badgeRow);

        col.AddChild(new ColorRect { Color = pal.BorderSoft, CustomMinimumSize = new Vector2(0, 1) });

        // Equipment list container
        int itemCount = summary.Items.Count;
        bool tightRows = itemCount > (twoColumns ? 10 : 9);

        Container itemsHost;
        if (twoColumns)
        {
            var grid = new GridContainer
            {
                Columns = 2,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            grid.AddThemeConstantOverride("h_separation", 10);
            grid.AddThemeConstantOverride("v_separation", 8);
            itemsHost = grid;
        }
        else
        {
            var list = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            list.AddThemeConstantOverride("separation", tightRows ? 6 : 9);
            itemsHost = list;
        }
        col.AddChild(itemsHost);

        int maxVisible = twoColumns ? 12 : 12;
        foreach (var entry in summary.Items.Take(maxVisible))
        {
            itemsHost.AddChild(BuildGlamourItemRow(entry, pal, catalog, compact || tightRows));
        }

        // Subtle Footer
        var footerRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var footLeft = new Label
        {
            Text = L.T("exp.card.footer_left"),
            Modulate = pal.TextMuted with { A = 0.78f },
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        footLeft.AddThemeFontSizeOverride("font_size", 13);
        var footRight = new Label
        {
            Text = "XivCharViewer",
            Modulate = pal.Accent with { A = 0.85f }
        };
        footRight.AddThemeFontSizeOverride("font_size", 14);
        footerRow.AddChild(footLeft);
        footerRow.AddChild(footRight);
        col.AddChild(footerRow);

        return col;
    }

    private static PanelContainer BuildGlamourItemRow(
        GlamourCardItemEntry entry,
        CardPalette pal,
        CharacterCatalog? catalog,
        bool compact)
    {
        var rowCard = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rowCard.AddThemeStyleboxOverride("panel", MakeBox(
            pal.BgItemRow,
            entry.IsEmpty ? pal.BorderSoft with { A = 0.22f } : pal.BorderSoft,
            1, 8, compact ? 7 : 10));

        var hbox = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        hbox.AddThemeConstantOverride("separation", 12);
        rowCard.AddChild(hbox);

        int iconDim = compact ? 38 : 48;
        var iconFrame = new PanelContainer { CustomMinimumSize = new Vector2(iconDim, iconDim) };
        iconFrame.AddThemeStyleboxOverride("panel", MakeBox(pal.BgOuter, pal.BorderSoft, 1, 6, 2));
        if (entry.IconId > 0 && catalog is not null)
        {
            var iconTex = TextureBuilder.CreateTexture(catalog.DecodeIcon(entry.IconId));
            if (iconTex is not null)
            {
                iconFrame.AddChild(new TextureRect
                {
                    Texture = iconTex,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    SizeFlagsVertical = Control.SizeFlags.ExpandFill
                });
            }
        }
        hbox.AddChild(iconFrame);

        var textCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        textCol.AddThemeConstantOverride("separation", 2);
        hbox.AddChild(textCol);

        var topLine = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        topLine.AddThemeConstantOverride("separation", 8);

        var slotLbl = new Label
        {
            Text = entry.SlotLabel.ToUpperInvariant(),
            Modulate = pal.Accent
        };
        slotLbl.AddThemeFontSizeOverride("font_size", compact ? 11 : 12);
        topLine.AddChild(slotLbl);

        if (!string.IsNullOrEmpty(entry.ExtraTag))
        {
            var tagLbl = new Label
            {
                Text = $"[{entry.ExtraTag}]",
                Modulate = pal.TextMuted
            };
            tagLbl.AddThemeFontSizeOverride("font_size", compact ? 11 : 12);
            topLine.AddChild(tagLbl);
        }
        textCol.AddChild(topLine);

        var nameLbl = new Label
        {
            Text = entry.ItemName,
            Modulate = entry.IsEmpty ? pal.TextMuted : pal.TextPrimary,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        nameLbl.AddThemeFontSizeOverride("font_size", compact ? 15 : 18);
        textCol.AddChild(nameLbl);

        // Dual dye badges (Channel 1 & Channel 2)
        if (entry.Dye1 is not null || entry.Dye2 is not null)
        {
            var dyeRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            dyeRow.AddThemeConstantOverride("separation", 12);
            if (entry.Dye1 is not null)
                dyeRow.AddChild(MakeDyeChip(entry.Dye1, pal, compact));
            if (entry.Dye2 is not null)
                dyeRow.AddChild(MakeDyeChip(entry.Dye2, pal, compact));
            textCol.AddChild(dyeRow);
        }

        return rowCard;
    }

    private static HBoxContainer MakeDyeChip(StainInfo dye, CardPalette pal, bool compact)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", 5);

        int dotSize = compact ? 13 : 15;
        var dot = new PanelContainer { CustomMinimumSize = new Vector2(dotSize, dotSize), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        dot.AddThemeStyleboxOverride("panel", MakeBox(
            new Color(dye.Color.Rf, dye.Color.Gf, dye.Color.Bf, 1f),
            pal.BorderMain, 1, dotSize / 2, 0));

        var lbl = new Label
        {
            Text = dye.Name,
            Modulate = pal.TextMuted,
            ClipText = true
        };
        lbl.AddThemeFontSizeOverride("font_size", compact ? 12 : 13);
        box.AddChild(dot);
        box.AddChild(lbl);
        return box;
    }

    private static Control BuildTurnaroundControl(
        Vector2I size,
        Image frontImg,
        Image sideImg,
        Image backImg,
        Image faceImg,
        string? titleOverride,
        string techSpecs,
        IReadOnlyList<CharacterColorSwatch> swatches,
        TurnaroundBgMode bgMode,
        bool showGuides,
        string sideLabel)
    {
        bool isLight = bgMode == TurnaroundBgMode.CleanLight;
        bool isTransparent = bgMode == TurnaroundBgMode.Transparent;

        Color bgColor = bgMode switch
        {
            TurnaroundBgMode.CleanLight => new Color(0.92f, 0.93f, 0.95f, 1f),
            TurnaroundBgMode.CleanDark => new Color(0.09f, 0.11f, 0.15f, 1f),
            TurnaroundBgMode.Transparent => new Color(0f, 0f, 0f, 0f),
            _ => new Color(0.56f, 0.59f, 0.63f, 1f) // Neutral artist studio grey
        };
        Color cardBg = isLight
            ? new Color(0.98f, 0.98f, 0.99f, 0.92f)
            : new Color(0.07f, 0.095f, 0.145f, isTransparent ? 0.90f : 0.86f);
        Color textPrimary = isLight ? new Color(0.12f, 0.14f, 0.18f, 1f) : new Color(0.95f, 0.96f, 0.98f, 1f);
        Color textMuted = isLight ? new Color(0.36f, 0.40f, 0.46f, 1f) : new Color(0.72f, 0.77f, 0.86f, 1f);
        Color gold = isLight ? new Color(0.68f, 0.50f, 0.22f, 1f) : new Color(0.86f, 0.72f, 0.44f, 1f);
        Color guideColor = isLight ? new Color(0.20f, 0.25f, 0.35f, 0.22f) : new Color(0.90f, 0.82f, 0.60f, 0.22f);

        var root = new Control { CustomMinimumSize = size, Size = size };
        if (!isTransparent)
        {
            var bg = new ColorRect { Color = bgColor };
            root.AddChild(bg);
            bg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 36);
        margin.AddThemeConstantOverride("margin_right", 36);
        margin.AddThemeConstantOverride("margin_top", 28);
        margin.AddThemeConstantOverride("margin_bottom", 28);
        root.AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var mainCol = new VBoxContainer();
        mainCol.AddThemeConstantOverride("separation", 18);
        margin.AddChild(mainCol);

        // 1. Header bar
        var headerPanel = new PanelContainer();
        headerPanel.AddThemeStyleboxOverride("panel", MakeBox(cardBg, gold with { A = 0.75f }, 2, 10, 14));
        mainCol.AddChild(headerPanel);

        var hdrRow = new HBoxContainer();
        hdrRow.AddThemeConstantOverride("separation", 16);
        headerPanel.AddChild(hdrRow);

        hdrRow.AddChild(new ColorRect { Color = gold, CustomMinimumSize = new Vector2(5, 44) });

        var hdrTitleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        hdrTitleCol.AddThemeConstantOverride("separation", 2);
        var titleLbl = new Label
        {
            Text = string.IsNullOrWhiteSpace(titleOverride) ? L.T("exp.turn.default_title") : titleOverride.Trim(),
            Modulate = gold
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 28);
        var specsLbl = new Label
        {
            Text = techSpecs,
            Modulate = textPrimary
        };
        specsLbl.AddThemeFontSizeOverride("font_size", 16);
        hdrTitleCol.AddChild(titleLbl);
        hdrTitleCol.AddChild(specsLbl);
        hdrRow.AddChild(hdrTitleCol);

        var brandLbl = new Label
        {
            Text = "XivCharViewer  •  Artist Reference",
            Modulate = textMuted,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        brandLbl.AddThemeFontSizeOverride("font_size", 16);
        hdrRow.AddChild(brandLbl);

        // 2. 4-View Center Area (Front, Side, Back aligned + Face Portrait)
        var viewsOverlay = new Control
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        mainCol.AddChild(viewsOverlay);

        var viewsRow = new HBoxContainer();
        viewsRow.AddThemeConstantOverride("separation", 16);
        viewsOverlay.AddChild(viewsRow);
        viewsRow.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        viewsRow.AddChild(MakeViewPanel(frontImg, L.T("exp.turn.view_front"), cardBg, gold, textPrimary, isTransparent, 1.0f));
        viewsRow.AddChild(MakeViewPanel(sideImg, sideLabel, cardBg, gold, textPrimary, isTransparent, 1.0f));
        viewsRow.AddChild(MakeViewPanel(backImg, L.T("exp.turn.view_back"), cardBg, gold, textPrimary, isTransparent, 1.0f));
        viewsRow.AddChild(MakeViewPanel(faceImg, L.T("exp.turn.view_face"), cardBg, gold, textPrimary, isTransparent, 1.15f, coverFit: !isTransparent));

        // Optional subtle proportion guide lines spanning the 3 full-body views
        if (showGuides)
        {
            float[] relYs = [0.12f, 0.24f, 0.44f, 0.68f, 0.90f];
            foreach (float ry in relYs)
            {
                var line = new ColorRect
                {
                    Color = guideColor,
                    AnchorLeft = 0.005f,
                    AnchorRight = 0.72f,
                    AnchorTop = ry,
                    AnchorBottom = ry,
                    OffsetTop = -1,
                    OffsetBottom = 1
                };
                viewsOverlay.AddChild(line);
            }
        }

        // 3. Bottom Official Color Palette Bar (#HEX swatches for easy color picking!)
        var palPanel = new PanelContainer();
        palPanel.AddThemeStyleboxOverride("panel", MakeBox(cardBg, gold with { A = 0.70f }, 2, 10, 14));
        mainCol.AddChild(palPanel);

        var palCol = new VBoxContainer();
        palCol.AddThemeConstantOverride("separation", 10);
        palPanel.AddChild(palCol);

        var palTitle = new Label
        {
            Text = L.T("exp.turn.palette_title"),
            Modulate = gold
        };
        palTitle.AddThemeFontSizeOverride("font_size", 16);
        palCol.AddChild(palTitle);

        var swatchRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        swatchRow.AddThemeConstantOverride("separation", 12);
        palCol.AddChild(swatchRow);

        foreach (var sw in swatches.Take(12))
        {
            var swCard = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            swCard.AddThemeStyleboxOverride("panel", MakeBox(
                isLight ? new Color(0.92f, 0.93f, 0.95f, 1f) : new Color(0.11f, 0.14f, 0.21f, 0.96f),
                gold with { A = 0.42f }, 1, 8, 8));

            var swVbox = new VBoxContainer();
            swVbox.AddThemeConstantOverride("separation", 5);
            swCard.AddChild(swVbox);

            var colorChip = new PanelContainer { CustomMinimumSize = new Vector2(0, 48) };
            colorChip.AddThemeStyleboxOverride("panel", MakeBox(
                new Color(sw.Color.Rf, sw.Color.Gf, sw.Color.Bf, 1f),
                textPrimary with { A = 0.28f }, 1, 6, 0));
            swVbox.AddChild(colorChip);

            var nameLbl = new Label
            {
                Text = sw.Label,
                Modulate = textPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            nameLbl.AddThemeFontSizeOverride("font_size", 13);
            var hexLbl = new Label
            {
                Text = sw.HexCode,
                Modulate = gold,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            hexLbl.AddThemeFontSizeOverride("font_size", 14);

            swVbox.AddChild(nameLbl);
            swVbox.AddChild(hexLbl);
            swatchRow.AddChild(swCard);
        }

        return root;
    }

    private static PanelContainer MakeViewPanel(
        Image img,
        string label,
        Color cardBg,
        Color gold,
        Color textColor,
        bool transparentSheet,
        float stretchRatio,
        bool coverFit = false)
    {
        var panel = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = stretchRatio,
            ClipContents = true
        };
        panel.AddThemeStyleboxOverride("panel", MakeBox(
            transparentSheet ? new Color(0f, 0f, 0f, 0f) : cardBg with { A = 0.35f },
            gold with { A = transparentSheet ? 0.55f : 0.45f }, 1, 10, 8));

        var vbox = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 6);
        panel.AddChild(vbox);

        var texRect = new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(img),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = coverFit
                ? TextureRect.StretchModeEnum.KeepAspectCovered
                : TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        vbox.AddChild(texRect);

        var pill = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        pill.AddThemeStyleboxOverride("panel", MakeBox(cardBg, gold with { A = 0.65f }, 1, 12, 6));
        var lbl = new Label { Text = label, Modulate = textColor };
        lbl.AddThemeFontSizeOverride("font_size", 15);
        pill.AddChild(lbl);
        vbox.AddChild(pill);

        return panel;
    }

    private static PanelContainer MakeBadge(string text, Color bg, Color fg, int fontSize, Color? border = null)
    {
        var p = new PanelContainer();
        p.AddThemeStyleboxOverride("panel", MakeBox(bg, border ?? bg, border.HasValue ? 1 : 0, 14, 6));
        var lbl = new Label { Text = text, Modulate = fg };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        p.AddChild(lbl);
        return p;
    }

    private static StyleBoxFlat MakeBox(Color bg, Color border, int borderW, int radius, int pad) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = borderW,
        BorderWidthRight = borderW,
        BorderWidthTop = borderW,
        BorderWidthBottom = borderW,
        CornerRadiusTopLeft = radius,
        CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius,
        CornerRadiusBottomRight = radius,
        ContentMarginLeft = pad,
        ContentMarginRight = pad,
        ContentMarginTop = pad,
        ContentMarginBottom = pad
    };
}
