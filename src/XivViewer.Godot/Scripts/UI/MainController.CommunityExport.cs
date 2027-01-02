using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

public partial class MainController
{
    private bool _cancelCommunityRecording;
    private bool _isCommunityExporting;

    private Control BuildExportTabPage()
    {
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true
        };

        var pad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pad.AddThemeConstantOverride("margin_right", 6);
        pad.AddThemeConstantOverride("margin_top", 2);
        pad.AddThemeConstantOverride("margin_bottom", 8);
        scroll.AddChild(pad);

        _exportPanel = new CommunityExportPanel { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _exportPanel.GenerateGlamourCardRequested += req => _ = GenerateGlamourCardAsync(req);
        _exportPanel.CopyDiscordMarkdownRequested += OnCopyDiscordMarkdown;
        _exportPanel.GenerateTurnaroundRequested += req => _ = GenerateTurnaroundSheetAsync(req);
        _exportPanel.StartRecordingRequested += req => _ = RecordTurntableOrEmoteAsync(req);
        _exportPanel.CancelRecordingRequested += () => _cancelCommunityRecording = true;
        _exportPanel.OpenExportsFolderRequested += () =>
        {
            string dir = GetDefaultPhotosDirectory();
            Directory.CreateDirectory(dir);
            OS.ShellOpen(dir);
        };
        pad.AddChild(_exportPanel);

        return scroll;
    }

    private void OnCopyDiscordMarkdown(GlamourCardRequest req)
    {
        var summary = CommunityExportBuilder.BuildGlamourSummary(
            _state, _equipment, req.Title, req.CharacterName, req.ServerOrFc, req.IncludeEmptyMainSlots);
        string md = CommunityExportBuilder.BuildDiscordMarkdown(summary);
        DisplayServer.ClipboardSet(md);
        _statusLabel.Text = L.T("exp.card.md_copied");
    }

    private void PromptSaveCommunityExportImage(Image img, string prefix)
    {
        _pendingSaveImage = img;
        _pendingSaveTransparent = false;
        string dir = GetDefaultPhotosDirectory();
        Directory.CreateDirectory(dir);
        _savePhotoDialog.CurrentDir = dir;
        _savePhotoDialog.CurrentFile = $"{prefix}_{_state.Clan}_{DateTime.Now:yyyyMMdd_HHmmss}.png";
        _savePhotoDialog.PopupCentered(new Vector2I(720, 480));
    }

    private void QuickSaveCommunityExportImage(Image img, string prefix)
    {
        string dir = GetDefaultPhotosDirectory();
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"{prefix}_{_state.Clan}_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        SaveImageToPath(img, path, transparentBg: false);
    }

    // =========================================================================
    // 1. EXPORTABLE GLAMOUR CARD (EORZEA COLLECTION STYLE)
    // =========================================================================
    private async Task GenerateGlamourCardAsync(GlamourCardRequest req)
    {
        if (_isCommunityExporting || _isCapturing || _subViewport is null)
            return;

        _isCommunityExporting = true;
        _exportPanel.SetBusy(true, L.T("exp.card.generate_btn") + "...", 0.25f);

        try
        {
            bool transparentHero = !req.UseStudioBackground;
            var rawHero = await RenderStudioImageAsync(transparentBg: transparentHero, doubleResolution: true);
            if (rawHero is null)
                return;

            var heroImg = transparentHero
                ? AutoCropTransparentImage(rawHero, paddingPx: 28)
                : rawHero;

            _exportPanel.UpdateProgress(0.65f, L.T("exp.card.preview_title") + "...");

            var summary = CommunityExportBuilder.BuildGlamourSummary(
                _state, _equipment, req.Title, req.CharacterName, req.ServerOrFc, req.IncludeEmptyMainSlots);
            string markdown = CommunityExportBuilder.BuildDiscordMarkdown(summary);

            var cardImg = await CommunityExportCompositor.RenderGlamourCardAsync(
                this, heroImg, transparentHero, summary, req.Layout, req.Theme, _catalog);

            if (cardImg is not null)
            {
                _communityPreviewDialog.OpenPreview(
                    L.T("exp.card.preview_title"),
                    cardImg,
                    "XivGlamourCard",
                    markdownToCopy: markdown);
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = L.F("exp.rec.err", ex.Message);
            GD.PrintErr(ex);
        }
        finally
        {
            _exportPanel.SetBusy(false, L.T("exp.rec.ready"), 0f);
            _isCommunityExporting = false;
        }
    }

    // =========================================================================
    // 2. ARTIST TURNAROUND REFERENCE SHEET (4 ALIGNED VIEWS + #HEX PALETTE)
    // =========================================================================
    private async Task GenerateTurnaroundSheetAsync(TurnaroundSheetRequest req)
    {
        if (_isCommunityExporting || _isCapturing || _subViewport is null || _camera is null)
            return;

        _isCommunityExporting = true;
        _exportPanel.SetBusy(true, L.F("exp.turn.capturing", 1, L.T("exp.turn.view_front")), 0.05f);

        var camSnap = _camera.CaptureSnapshot();
        var origLookMode = _poseController.LookAtMode;
        var origLookFrozen = _poseController.LookAtFrozen;
        var origPost = new StudioPostProcessSettings();
        origPost.CopyFrom(_studioPostSettings);

        var origSize = _subViewport.Size;
        bool origStretch = _subContainer.Stretch;
        bool origTransp = _subViewport.TransparentBg;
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
            // Temporarily neutralize filters/vignette if artist requested true-to-palette color picking
            if (req.NeutralColors)
            {
                var neutral = new StudioPostProcessSettings();
                StudioPostPresets.ApplyPreset(neutral, "natural");
                ApplyStudioPostProcessSettings(neutral);
            }

            // Disable Look-At during turnaround so Side & Back views show clean neutral profile/head posture
            _poseController.SetLookAtMode(LookAtMode.Off);

            // Hide scene background/markers/gizmo/furniture so all 4 views composite cleanly on the artist reference sheet
            foreach (var rig in _gposeLights) rig.Marker.Visible = false;
            if (_poseGizmo is not null) _poseGizmo.Visible = false;
            if (_furnitureRig is not null) _furnitureRig.SetCaptureHidden(true);
            _subContainer.Stretch = false;
            _subViewport.TransparentBg = true;
            _studioEnv.BackgroundMode = global::Godot.Environment.BGMode.ClearColor;
            _studioEnv.BackgroundColor = new Color(0f, 0f, 0f, 0f);
            if (_backdropDome is not null) _backdropDome.Visible = false;
            if (_floorMesh is not null) _floorMesh.Visible = false;
            if (_customBackdropMesh is not null) _customBackdropMesh.Visible = false;
            if (_vignetteLayer is not null) _vignetteLayer.Visible = false;

            float sideYaw = req.SideView == TurnaroundSideView.RightProfile ? Mathf.Pi * 0.5f : -Mathf.Pi * 0.5f;
            string sideLabel = req.SideView == TurnaroundSideView.RightProfile
                ? L.T("exp.turn.side_right").ToUpperInvariant()
                : L.T("exp.turn.side_left").ToUpperInvariant();

            async Task<Image?> CaptureSingleViewAsync(Vector2I vpSize, float yaw, bool faceCloseUp)
            {
                _subViewport.Size = vpSize;
                _camera.SetTurnaroundView(yaw, faceCloseUp);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                return _subViewport.GetTexture().GetImage();
            }

            var bodySize = new Vector2I(900, 1400);
            var faceSize = new Vector2I(960, 1120);

            _exportPanel.UpdateProgress(0.15f, L.F("exp.turn.capturing", 1, L.T("exp.turn.view_front")));
            var frontImg = await CaptureSingleViewAsync(bodySize, 0f, faceCloseUp: false);

            _exportPanel.UpdateProgress(0.35f, L.F("exp.turn.capturing", 2, sideLabel));
            var sideImg = await CaptureSingleViewAsync(bodySize, sideYaw, faceCloseUp: false);

            _exportPanel.UpdateProgress(0.55f, L.F("exp.turn.capturing", 3, L.T("exp.turn.view_back")));
            var backImg = await CaptureSingleViewAsync(bodySize, Mathf.Pi, faceCloseUp: false);

            _exportPanel.UpdateProgress(0.75f, L.F("exp.turn.capturing", 4, L.T("exp.turn.view_face")));
            var faceImg = await CaptureSingleViewAsync(faceSize, 0.08f, faceCloseUp: true);

            if (frontImg is null || sideImg is null || backImg is null || faceImg is null)
                return;

            // Keep identical scale across the 3 full-body views by applying one unified vertical/horizontal crop box!
            var unifiedBodyBox = ComputeUnifiedAlphaCropRect([frontImg, sideImg, backImg], paddingPx: 28);
            if (unifiedBodyBox.HasValue)
            {
                frontImg = frontImg.GetRegion(unifiedBodyBox.Value);
                sideImg = sideImg.GetRegion(unifiedBodyBox.Value);
                backImg = backImg.GetRegion(unifiedBodyBox.Value);
            }
            faceImg = AutoCropTransparentImage(faceImg, paddingPx: 24);

            _exportPanel.UpdateProgress(0.90f, L.T("exp.turn.preview_title") + "...");

            float heightMeters = (_palettes?.ComputeHeightScale(_state.Clan, _state.Gender, _state.Height) ?? 1.0f) * 1.60f;
            string raceClan = CommunityExportBuilder.FormatRaceClan(_state.Clan, _state.Gender);
            string techSpecs = $"{raceClan}  •  {L.T("char.face")} #{_state.FaceId}  •  {L.T("char.hair")} #{_state.HairId}  •  {L.T("char.slider.height")}: {_state.Height}/100 (~{heightMeters:F2}m)";
            var swatches = CommunityExportBuilder.ExtractCharacterSwatches(_state, _equipment);

            var sheetImg = await CommunityExportCompositor.RenderTurnaroundSheetAsync(
                this,
                frontImg, sideImg, backImg, faceImg,
                req.Title,
                techSpecs,
                swatches,
                req.BgMode,
                req.ShowGuides,
                sideLabel);

            if (sheetImg is not null)
            {
                _communityPreviewDialog.OpenPreview(
                    L.T("exp.turn.preview_title"),
                    sheetImg,
                    "XivTurnaround");
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = L.F("exp.rec.err", ex.Message);
            GD.PrintErr(ex);
        }
        finally
        {
            // Restore exact original scene, camera, lighting, filters & Look-At state
            _subViewport.TransparentBg = origTransp;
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
            _subViewport.Size = origSize;
            _subContainer.Stretch = origStretch;
            _camera.RestoreSnapshot(camSnap);
            if (req.NeutralColors)
                ApplyStudioPostProcessSettings(origPost);
            _poseController.SetLookAtMode(origLookMode);
            _poseController.SetLookAtFrozen(origLookFrozen);

            _exportPanel.SetBusy(false, L.T("exp.rec.ready"), 0f);
            _isCommunityExporting = false;
        }
    }

    // =========================================================================
    // 3. 360° TURNTABLE & EMOTE CLIP RECORDER (PURE C# GIF89a / PNG / FFMPEG)
    // =========================================================================
    private async Task RecordTurntableOrEmoteAsync(TurntableRecordRequest req)
    {
        if (_isCommunityExporting || _isCapturing || _subViewport is null || _camera is null)
            return;

        _isCommunityExporting = true;
        _cancelCommunityRecording = false;

        var (targetW, targetH) = CommunityExportBuilder.GetTurntableDimensions(req.Resolution);
        int fps = Math.Clamp(req.Fps, 10, 30);
        float duration = req.Mode == TurntableCaptureMode.Turntable360
            ? Math.Clamp(req.DurationSeconds, 2.0f, 8.0f)
            : _poseController.GetRecordableClipDuration();
        int totalFrames = Math.Clamp((int)MathF.Round(duration * fps), 12, 240);
        float dtStep = 1.0f / fps;

        _exportPanel.SetBusy(true, L.F("exp.rec.capturing", 0, totalFrames), 0f, recording: true);

        var camSnap = _camera.CaptureSnapshot();
        var origSize = _subViewport.Size;
        bool origStretch = _subContainer.Stretch;
        bool origTransp = _subViewport.TransparentBg;
        bool origDomeVis = _backdropDome?.Visible ?? true;
        bool origFloorVis = _floorMesh?.Visible ?? true;
        bool origCustomBgVis = _customBackdropMesh?.Visible ?? false;
        bool origVignetteVis = _vignetteLayer?.Visible ?? false;
        bool origGizmoVis = _poseGizmo?.Visible ?? false;
        bool origFurnVis = _furnitureRig?.Visible ?? false;
        bool[] origMarkerVis = _gposeLights.Select(l => l.Marker.Visible).ToArray();
        var origBgMode = _studioEnv.BackgroundMode;
        var origBgColor = _studioEnv.BackgroundColor;

        bool useTransparent = req.TransparentBackground && req.Format != TurntableOutputFormat.Mp4Video;
        var capturedImages = new List<Image>(totalFrames);

        try
        {
            // Hide 3D light markers and bone gizmo during recording
            foreach (var rig in _gposeLights) rig.Marker.Visible = false;
            if (_poseGizmo is not null) _poseGizmo.Visible = false;

            _subContainer.Stretch = false;
            _subViewport.Size = new Vector2I(targetW, targetH);

            if (useTransparent)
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

            // Center framing cleanly so character sits dead-center in the exported turntable/clip
            _camera.SetImmediateYawAndCenter(camSnap.Yaw, centerFraming: true);

            // Enable deterministic stepping so animations play at exact 1/FPS cadence with zero stutter!
            _poseController.SetExternalTimeStepMode(true);
            if (req.Mode == TurntableCaptureMode.EmoteClip)
                _poseController.ResetClipToStartForRecording();

            float startYaw = camSnap.Yaw;
            float dirSign = req.CounterClockwise ? -1f : 1f;

            for (int f = 0; f < totalFrames; f++)
            {
                if (_cancelCommunityRecording)
                    break;

                if (req.Mode == TurntableCaptureMode.Turntable360)
                {
                    float angle = startYaw + dirSign * (Mathf.Tau * f / totalFrames);
                    _camera.SetImmediateYawAndCenter(angle, centerFraming: true);
                    if (!req.FreezeAnimationDuringTurntable && f > 0)
                        _poseController.StepDeterministic(dtStep);
                }
                else if (f > 0)
                {
                    _poseController.StepDeterministic(dtStep);
                }

                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

                var img = _subViewport.GetTexture().GetImage();
                if (img is not null)
                {
                    if (img.GetFormat() != Image.Format.Rgba8)
                        img.Convert(Image.Format.Rgba8);
                    capturedImages.Add(img);
                }

                float pct = (f + 1f) / totalFrames * 0.72f;
                _exportPanel.UpdateProgress(pct, L.F("exp.rec.capturing", f + 1, totalFrames));
            }

            if (_cancelCommunityRecording || capturedImages.Count == 0)
            {
                _statusLabel.Text = L.T("exp.rec.cancelled");
                return;
            }

            // Apply ONE unified alpha crop rectangle across all frames when transparent so character never jitters!
            if (useTransparent)
            {
                var cropBox = ComputeUnifiedAlphaCropRect(capturedImages, paddingPx: 18);
                if (cropBox.HasValue)
                {
                    for (int i = 0; i < capturedImages.Count; i++)
                        capturedImages[i] = capturedImages[i].GetRegion(cropBox.Value);
                }
            }

            string outRoot = GetDefaultPhotosDirectory();
            Directory.CreateDirectory(outRoot);
            string tag = req.Mode == TurntableCaptureMode.Turntable360 ? "Turntable" : "Emote";
            string stamp = $"{tag}_{_state.Clan}_{DateTime.Now:yyyyMMdd_HHmmss}";

            if (req.Format == TurntableOutputFormat.AnimatedGif)
            {
                string outFile = Path.Combine(outRoot, stamp + ".gif");
                _exportPanel.UpdateProgress(0.76f, L.F("exp.rec.encoding", "GIF", capturedImages.Count));

                var rawFrames = capturedImages
                    .Select(im => new GifFrameRgba(im.GetWidth(), im.GetHeight(), im.GetData()))
                    .ToList();

                await Task.Run(() => GifEncoder.SaveToFile(outFile, rawFrames, fps, useTransparent));

                string msg = L.F("exp.rec.saved", capturedImages.Count, Path.GetFileName(outFile));
                _statusLabel.Text = msg;
                _exportPanel.UpdateProgress(1.0f, msg);
            }
            else if (req.Format == TurntableOutputFormat.PngSequence)
            {
                string seqDir = Path.Combine(outRoot, stamp);
                Directory.CreateDirectory(seqDir);
                _exportPanel.UpdateProgress(0.78f, L.F("exp.rec.encoding", "PNG", capturedImages.Count));

                for (int i = 0; i < capturedImages.Count; i++)
                {
                    capturedImages[i].SavePng(Path.Combine(seqDir, $"frame_{i:D4}.png"));
                    if (i % 8 == 0)
                        _exportPanel.UpdateProgress(0.78f + 0.22f * ((i + 1f) / capturedImages.Count), L.F("exp.rec.encoding", "PNG", capturedImages.Count));
                }

                string msg = L.F("exp.rec.saved", capturedImages.Count, Path.GetFileName(seqDir) + "\\");
                _statusLabel.Text = msg;
                _exportPanel.UpdateProgress(1.0f, msg);
            }
            else
            {
                string? ffmpeg = GifEncoder.FindFfmpegPath();
                if (string.IsNullOrEmpty(ffmpeg))
                {
                    _statusLabel.Text = L.T("exp.rec.ffmpeg_missing");
                    return;
                }

                bool webm = req.Format == TurntableOutputFormat.WebmVideo;
                string ext = webm ? ".webm" : ".mp4";
                string outFile = Path.Combine(outRoot, stamp + ext);
                string tmpDir = Path.Combine(Path.GetTempPath(), $"XivRec_{Guid.NewGuid():N}");
                Directory.CreateDirectory(tmpDir);
                try
                {
                    _exportPanel.UpdateProgress(0.78f, L.F("exp.rec.encoding", webm ? "WebM" : "MP4", capturedImages.Count));
                    for (int i = 0; i < capturedImages.Count; i++)
                        capturedImages[i].SavePng(Path.Combine(tmpDir, $"frame_{i:D4}.png"));

                    var (ok, resMsg) = await GifEncoder.EncodePngSequenceWithFfmpegAsync(ffmpeg, tmpDir, outFile, fps, webm, useTransparent);
                    if (ok)
                    {
                        string msg = L.F("exp.rec.saved", capturedImages.Count, Path.GetFileName(outFile));
                        _statusLabel.Text = msg;
                        _exportPanel.UpdateProgress(1.0f, msg);
                    }
                    else
                    {
                        _statusLabel.Text = L.F("exp.rec.err", resMsg);
                    }
                }
                finally
                {
                    if (Directory.Exists(tmpDir))
                        Directory.Delete(tmpDir, recursive: true);
                }
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = L.F("exp.rec.err", ex.Message);
            GD.PrintErr(ex);
        }
        finally
        {
            _poseController.SetExternalTimeStepMode(false);
            _subViewport.TransparentBg = origTransp;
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
            _subViewport.Size = origSize;
            _subContainer.Stretch = origStretch;
            _camera.RestoreSnapshot(camSnap);

            _exportPanel.SetBusy(false, _statusLabel.Text, 0f, recording: false);
            _isCommunityExporting = false;
            _cancelCommunityRecording = false;
        }
    }

    /// <summary>
    /// Computes the union alpha bounding box across multiple RGBA8 frames so multi-view Turnaround
    /// and transparent Turntable GIFs share one consistent crop rectangle with zero frame-to-frame jitter.
    /// </summary>
    private static Rect2I? ComputeUnifiedAlphaCropRect(IReadOnlyList<Image> frames, int paddingPx)
    {
        if (frames.Count == 0) return null;
        int w = frames[0].GetWidth();
        int h = frames[0].GetHeight();
        if (w <= 0 || h <= 0) return null;

        int minX = w, minY = h, maxX = -1, maxY = -1;
        const byte alphaThreshold = 8;

        foreach (var img in frames)
        {
            if (img.GetWidth() != w || img.GetHeight() != h)
                continue;
            if (img.GetFormat() != Image.Format.Rgba8)
                img.Convert(Image.Format.Rgba8);

            byte[] data = img.GetData();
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
        }

        if (maxX < minX || maxY < minY)
            return null;

        int x0 = Math.Max(0, minX - paddingPx);
        int y0 = Math.Max(0, minY - paddingPx);
        int x1 = Math.Min(w - 1, maxX + paddingPx);
        int y1 = Math.Min(h - 1, maxY + paddingPx);
        return new Rect2I(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }
}
