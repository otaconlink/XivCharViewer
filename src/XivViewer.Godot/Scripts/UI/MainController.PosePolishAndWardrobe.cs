using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.UI;

public partial class MainController
{
    private void OnStudioFurnitureChanged(StudioFurnitureKind kind, StudioFurnitureSettings settings)
    {
        _furnitureRig?.ApplySettings(kind, settings, _lastHeightScale);
        UpdateLiveFurnitureAlignment();
    }

    private void UpdateLiveFurnitureAlignment()
    {
        if (_furnitureRig is null || _characterRoot is null)
            return;

        bool hideForEmote = (_poseController?.IsPlayingCustomEmote ?? false) &&
                            (_poseEmotePanel?.FurnitureSettings.AutoShowForStance ?? true);
        Vector3[]? settledBones = null;
        _poseController?.TryGetSettledFurnitureBonePositions(out settledBones);
        _furnitureRig.SyncToLiveCharacter(_lastSkeleton3D, _lastSkeleton, _characterRoot, hideForEmote, settledBones);
    }

    private void TriggerPoseUndoShortcut()
    {
        if (_poseController?.UndoManualPose() == true)
        {
            _poseEmotePanel?.RefreshPoseEditorAfterExternalChange();
            _statusLabel.Text = L.T("anim.pose.undone");
        }
    }

    private void TriggerPoseRedoShortcut()
    {
        if (_poseController?.RedoManualPose() == true)
        {
            _poseEmotePanel?.RefreshPoseEditorAfterExternalChange();
            _statusLabel.Text = L.T("anim.pose.redone");
        }
    }

    private async Task SaveCurrentLookToWardrobeAsync(string name, string? overwritePath)
    {
        if (_isCapturing || _subViewport is null)
            return;

        bool wasWardrobeOpen = _wardrobeDialog is { Visible: true };
        try
        {
            var look = new WardrobeLookPreset
            {
                Name = name,
                RaceSummary = CommunityExportBuilder.FormatRaceClan(_state.Clan, _state.Gender),
                Character = WardrobeCharacterDto.FromState(_state),
                Equipment = WardrobeEquipmentDto.FromState(_state),
                Pose = _poseEmotePanel?.ExportWardrobePoseDto() ?? new WardrobePoseDto(),
                Studio = new StudioGposePreset
                {
                    Name = name,
                    SkyboxMode = _skyMode,
                    LookAtMode = _poseController?.LookAtMode ?? LookAtMode.Off,
                    LookAtTarget = _poseController?.LookAtTarget ?? LookAtTarget.Camera
                }
            };
            look.Studio.Camera.CopyFrom(_studioCamSettings);
            look.Studio.Lighting.CopyFrom(_studioLightingSettings);
            look.Studio.PostProcess.CopyFrom(_studioPostSettings);
            look.Studio.Backdrop.CopyFrom(_studioBackdropSettings);

            // Capture crisp 360x440 studio thumbnail cleanly (hiding gizmos & light markers!)
            if (wasWardrobeOpen) _wardrobeDialog.Visible = false;
            var shot = await RenderStudioImageAsync(transparentBg: false, doubleResolution: false);
            byte[]? thumbPng = null;
            if (shot is not null && !shot.IsEmpty())
            {
                var thumb = BuildCenteredThumbnail(shot, 360, 440);
                thumbPng = thumb.SavePngToBuffer();
            }

            WardrobeService.SaveLook(look, thumbPng, overwriteJsonPath: overwritePath);
            _wardrobeDialog?.RefreshLooks();
            if (wasWardrobeOpen && _wardrobeDialog is not null) _wardrobeDialog.Visible = true;
            _statusLabel.Text = L.F(overwritePath is null ? "ward.saved" : "ward.updated", look.Name);
        }
        catch (Exception ex)
        {
            if (wasWardrobeOpen && _wardrobeDialog is not null) _wardrobeDialog.Visible = true;
            _statusLabel.Text = $"Wardrobe error: {ex.Message}";
            GD.PrintErr(ex);
        }
    }

    private void OnLoadLookFromWardrobe(string jsonPath, WardrobeLoadScope scope)
    {
        var look = WardrobeService.LoadLook(jsonPath);
        if (look is null)
            return;

        bool reframe = false;

        if (scope.HasFlag(WardrobeLoadScope.Appearance))
        {
            var prevClan = _state.Clan;
            var prevGender = _state.Gender;
            look.Character.ApplyToState(_state, _palettes);
            SyncCharacterUiFromState();
            if (prevClan != _state.Clan || prevGender != _state.Gender)
            {
                reframe = true;
                if (!scope.HasFlag(WardrobeLoadScope.Equipment))
                    _glamourPanel.OnCharacterRaceOrGenderChanged();
            }
        }

        if (scope.HasFlag(WardrobeLoadScope.Equipment))
        {
            look.Equipment.ApplyToState(_state, _equipment);
            _glamourPanel.RefreshFromState();
        }

        if (scope.HasFlag(WardrobeLoadScope.Appearance) || scope.HasFlag(WardrobeLoadScope.Equipment))
        {
            RefreshCatalogAndPalettes();
            RebuildCharacter(reframeCamera: reframe);
        }

        if (scope.HasFlag(WardrobeLoadScope.Pose))
        {
            _poseEmotePanel?.ApplyWardrobePoseDto(look.Pose);
        }

        if (scope.HasFlag(WardrobeLoadScope.Studio))
        {
            var preset = look.Studio;
            _studioCamSettings.CopyFrom(preset.Camera);
            _studioLightingSettings.CopyFrom(preset.Lighting);
            _studioPostSettings.CopyFrom(preset.PostProcess);
            _studioBackdropSettings.CopyFrom(preset.Backdrop);

            if (_skyboxOption is not null && IsInstanceValid(_skyboxOption))
                _skyboxOption.Select(Math.Clamp(preset.SkyboxMode, 0, 9));
            ApplyStudioSkybox(preset.SkyboxMode);

            OnLookAtModeChanged(preset.LookAtMode);
            OnLookAtTargetChanged(preset.LookAtTarget);
            ApplyStudioCameraSettings(_studioCamSettings);
            ApplyStudioLightingSettings(_studioLightingSettings);
            ApplyStudioPostProcessSettings(_studioPostSettings);

            if (!string.IsNullOrWhiteSpace(_studioBackdropSettings.ImagePath) &&
                File.Exists(_studioBackdropSettings.ImagePath))
            {
                LoadCustomBackdropImage(_studioBackdropSettings.ImagePath);
            }
            else
            {
                ClearCustomBackdropImage();
            }
            SyncStudioUiFromState();
        }

        _statusLabel.Text = L.F("ward.loaded", look.Name);
    }

    private void OnDuplicateWardrobeLook(string jsonPath)
    {
        var dup = WardrobeService.DuplicateLook(jsonPath);
        if (dup is not null)
        {
            _wardrobeDialog?.RefreshLooks();
            _statusLabel.Text = L.F("ward.saved", dup.Name);
        }
    }

    private void OnDeleteWardrobeLook(string jsonPath)
    {
        string display = Path.GetFileNameWithoutExtension(jsonPath);
        if (WardrobeService.DeleteLook(jsonPath))
        {
            _wardrobeDialog?.RefreshLooks();
            _statusLabel.Text = L.F("ward.deleted", display);
        }
    }

    private static Image BuildCenteredThumbnail(Image src, int targetW, int targetH)
    {
        int w = src.GetWidth();
        int h = src.GetHeight();
        float targetAspect = targetW / (float)targetH;
        float srcAspect = w / (float)Math.Max(1, h);

        int cropW = w;
        int cropH = h;
        if (srcAspect > targetAspect)
            cropW = Math.Clamp((int)MathF.Round(h * targetAspect), 16, w);
        else
            cropH = Math.Clamp((int)MathF.Round(w / targetAspect), 16, h);

        // Shift crop gently left when inspector was open (character is framed slightly left of viewport center)
        int x0 = Math.Clamp((int)MathF.Round((w - cropW) * 0.36f), 0, Math.Max(0, w - cropW));
        int y0 = Math.Clamp((h - cropH) / 2, 0, Math.Max(0, h - cropH));

        var cropped = src.GetRegion(new Rect2I(x0, y0, cropW, cropH));
        cropped.Resize(targetW, targetH, Image.Interpolation.Lanczos);
        return cropped;
    }
}
