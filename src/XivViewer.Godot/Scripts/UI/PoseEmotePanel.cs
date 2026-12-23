using Godot;
using XivViewer.Core.Decoders;
using XivViewer.Core.Models;
using XivViewer.Core.Services;
using XivViewer.Godot.Rendering;

namespace XivViewer.Godot.UI;

/// <summary>
/// MVP 3 Tab ("Poses / Emotes"):
/// - Search & play 250+ official FFXIV in-game Emotes (.pap) with Play/Pause, Loop, Scrubber & Speed.
/// - Manual Bone Pose Editor with X/Y/Z rotation sliders, curated friendly bone names, and Save/Load Pose JSON.
/// </summary>
public sealed partial class PoseEmotePanel : VBoxContainer
{
    private EmoteCatalog? _emotes;
    private CharacterCatalog? _icons;
    private HavokSplineDecoder? _splineDecoder;
    private PoseController? _poseController;
    private XivSkeleton? _currentSkeleton;
    private int _currentRaceCode = 801;
    private int _currentFaceSkelId = 2;

    private Label _summaryLabel = null!;
    private LineEdit _emoteSearchEdit = null!;
    private VBoxContainer _emoteListBox = null!;
    private Label _playingLabel = null!;
    private Button _playPauseBtn = null!;
    private HSlider _timelineSlider = null!;
    private Label _timeLabel = null!;
    private bool _suppressTimeline;

    // Facial Expression Controls
    private OptionButton _expressionSelector = null!;
    private CheckBox _autoBlinkCheck = null!;
    private IReadOnlyList<FacialExpressionInfo> _expressions = [];

    // Manual Pose Editor widgets
    private OptionButton _boneSelector = null!;
    private CheckBox _showAllBonesCheck = null!;
    private HSlider _rotXSlider = null!;
    private HSlider _rotYSlider = null!;
    private HSlider _rotZSlider = null!;
    private Label _rotXVal = null!;
    private Label _rotYVal = null!;
    private Label _rotZVal = null!;
    private Label _poseStatusLabel = null!;
    private FileDialog _loadPoseDialog = null!;
    private bool _suppressSliders;

    private static readonly Dictionary<uint, ImageTexture?> _emoteIconCache = new();

    private static readonly (string BoneName, string LabelPt)[] CuratedBones =
    [
        ("j_kao", "Cabeça (j_kao)"),
        ("j_kubi", "Pescoço (j_kubi)"),
        ("j_f_ago", "Mandíbula / Boca (j_f_ago)"),
        ("j_f_eye_l", "Olho Esq. (j_f_eye_l)"),
        ("j_f_eye_r", "Olho Dir. (j_f_eye_r)"),
        ("j_sebo_c", "Tórax / Peito (j_sebo_c)"),
        ("j_sebo_b", "Coluna Média (j_sebo_b)"),
        ("j_sebo_a", "Cintura / Coluna Inf. (j_sebo_a)"),
        ("j_kosi", "Quadril / Pelve (j_kosi)"),
        ("n_hara", "Corpo Inteiro / Raiz (n_hara)"),
        ("j_sako_l", "Clavícula Esq. (j_sako_l)"),
        ("j_ude_a_l", "Braço Esq. (j_ude_a_l)"),
        ("j_ude_b_l", "Antebraço Esq. (j_ude_b_l)"),
        ("j_te_l", "Mão Esq. (j_te_l)"),
        ("j_sako_r", "Clavícula Dir. (j_sako_r)"),
        ("j_ude_a_r", "Braço Dir. (j_ude_a_r)"),
        ("j_ude_b_r", "Antebraço Dir. (j_ude_b_r)"),
        ("j_te_r", "Mão Dir. (j_te_r)"),
        ("j_asi_a_l", "Coxa Esq. (j_asi_a_l)"),
        ("j_asi_b_l", "Joelho Esq. (j_asi_b_l)"),
        ("j_asi_c_l", "Tornozelo Esq. (j_asi_c_l)"),
        ("j_asi_a_r", "Coxa Dir. (j_asi_a_r)"),
        ("j_asi_b_r", "Joelho Dir. (j_asi_b_r)"),
        ("j_asi_c_r", "Tornozelo Dir. (j_asi_c_r)"),
        ("j_sippo_a", "Cauda Base (j_sippo_a)"),
        ("j_sippo_b", "Cauda Meio 1 (j_sippo_b)"),
        ("j_sippo_c", "Cauda Meio 2 (j_sippo_c)"),
        ("j_sippo_d", "Cauda Ponta (j_sippo_d)"),
        ("j_mimi_l", "Orelha Esq. (j_mimi_l)"),
        ("j_mimi_r", "Orelha Dir. (j_mimi_r)")
    ];

    public PoseEmotePanel()
    {
        AddThemeConstantOverride("separation", 10);
        BuildUI();
    }

    public void Initialize(
        EmoteCatalog emotes,
        CharacterCatalog icons,
        HavokSplineDecoder splineDecoder,
        PoseController poseController)
    {
        _emotes = emotes;
        _icons = icons;
        _splineDecoder = splineDecoder;
        _poseController = poseController;

        _poseController.PlaybackTimeUpdated += OnPlaybackTimeUpdated;
        _emotes.EnsureLoaded();
        _expressions = _emotes.GetFacialExpressions();
        PopulateExpressionDropdown();
        _summaryLabel.Text = $"{_emotes.TotalCount} emotes • {_expressions.Count} expressões faciais (.pap)";
        RefreshEmoteList();
    }

    public void UpdateSkeleton(XivSkeleton? skeleton, int raceCode)
    {
        _currentSkeleton = skeleton;
        _currentRaceCode = raceCode;
        _currentFaceSkelId = skeleton?.FaceSkeletonId > 0 ? skeleton.FaceSkeletonId : 2;
        RefreshBoneDropdown();
        ApplySelectedFacialExpression();
    }

    private void BuildUI()
    {
        _summaryLabel = new Label
        {
            Text = "Carregando emotes e esqueleto...",
            Modulate = new Color(0.65f, 0.85f, 0.72f)
        };
        _summaryLabel.AddThemeFontSizeOverride("font_size", 11);
        AddChild(_summaryLabel);

        // === SECTION 1: EMOTE PLAYER ===
        AddChild(MakeHeader("Emotes do Jogo (.pap)"));

        _emoteSearchEdit = new LineEdit
        {
            PlaceholderText = "Buscar emote (ex: Dance, Cheer, Bow, Wave)...",
            ClearButtonEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _emoteSearchEdit.TextChanged += _ => RefreshEmoteList();
        AddChild(_emoteSearchEdit);

        var emoteBoxPanel = new PanelContainer();
        emoteBoxPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f),
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        });
        AddChild(emoteBoxPanel);

        var emoteScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 185),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        emoteBoxPanel.AddChild(emoteScroll);

        _emoteListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _emoteListBox.AddThemeConstantOverride("separation", 3);
        emoteScroll.AddChild(_emoteListBox);

        // Playback Controls
        _playingLabel = new Label
        {
            Text = "Nenhum emote ativo (Pose Base)",
            Modulate = new Color(0.92f, 0.84f, 0.56f)
        };
        _playingLabel.AddThemeFontSizeOverride("font_size", 12);
        AddChild(_playingLabel);

        var playRow = new HBoxContainer();
        playRow.AddThemeConstantOverride("separation", 6);
        _playPauseBtn = new Button { Text = "⏸ Pausar", SizeFlagsHorizontal = SizeFlags.ExpandFill, Disabled = true };
        _playPauseBtn.Pressed += () =>
        {
            _poseController?.TogglePlayPause();
            UpdatePlayPauseLabel();
        };
        var stopBtn = new Button { Text = "⏹ Parar", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        stopBtn.Pressed += () =>
        {
            _poseController?.StopAnimation();
            _playingLabel.Text = "Nenhum emote ativo (Pose Base)";
            _playPauseBtn.Disabled = true;
            UpdatePlayPauseLabel();
        };
        var loopCheck = new CheckBox { Text = "Loop", ButtonPressed = true };
        loopCheck.Toggled += on => { if (_poseController is not null) _poseController.Loop = on; };
        playRow.AddChild(_playPauseBtn);
        playRow.AddChild(stopBtn);
        playRow.AddChild(loopCheck);
        AddChild(playRow);

        var scrubRow = new HBoxContainer();
        scrubRow.AddThemeConstantOverride("separation", 6);
        _timelineSlider = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.01,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _timelineSlider.ValueChanged += val =>
        {
            if (_suppressTimeline) return;
            _poseController?.Seek((float)val);
        };
        _timeLabel = new Label { Text = "0.00s", CustomMinimumSize = new Vector2(78, 0), HorizontalAlignment = HorizontalAlignment.Right };
        _timeLabel.AddThemeFontSizeOverride("font_size", 11);
        scrubRow.AddChild(_timelineSlider);
        scrubRow.AddChild(_timeLabel);
        AddChild(scrubRow);

        var speedRow = new HBoxContainer();
        speedRow.AddThemeConstantOverride("separation", 6);
        var speedTitle = new Label { Text = "Velocidade:", Modulate = new Color(0.8f, 0.84f, 0.92f) };
        speedTitle.AddThemeFontSizeOverride("font_size", 12);
        speedRow.AddChild(speedTitle);
        var speedSlider = new HSlider { MinValue = 0.1, MaxValue = 2.0, Step = 0.1, Value = 1.0, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var speedLbl = new Label { Text = "1.0x", CustomMinimumSize = new Vector2(36, 0), HorizontalAlignment = HorizontalAlignment.Right };
        speedLbl.AddThemeFontSizeOverride("font_size", 12);
        speedSlider.ValueChanged += v =>
        {
            speedLbl.Text = $"{v:F1}x";
            if (_poseController is not null) _poseController.PlaybackSpeed = (float)v;
        };
        speedRow.AddChild(speedSlider);
        speedRow.AddChild(speedLbl);
        AddChild(speedRow);

        AddChild(new HSeparator());

        // === SECTION 1.5: FACIAL EXPRESSIONS ===
        AddChild(MakeHeader("Expressão Facial"));

        _expressionSelector = new OptionButton
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _expressionSelector.ItemSelected += _ => ApplySelectedFacialExpression();
        AddChild(_expressionSelector);

        _autoBlinkCheck = new CheckBox
        {
            Text = "Piscar olhos automaticamente",
            ButtonPressed = true,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _autoBlinkCheck.Toggled += on =>
        {
            if (_poseController is not null) _poseController.AutoBlink = on;
        };
        AddChild(_autoBlinkCheck);

        AddChild(new HSeparator());

        // === SECTION 2: MANUAL POSE EDITOR ===
        AddChild(MakeHeader("Editor de Poses Manual (Ossos 3D)"));

        _boneSelector = new OptionButton
        {
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _boneSelector.ItemSelected += _ => SyncSlidersToSelectedBone();
        AddChild(_boneSelector);

        _showAllBonesCheck = new CheckBox
        {
            Text = "Mostrar todos os ossos (100+)",
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _showAllBonesCheck.Toggled += _ => RefreshBoneDropdown();
        AddChild(_showAllBonesCheck);

        (_rotXSlider, _rotXVal) = AddAxisRow("Rot. X", new Color(0.95f, 0.50f, 0.50f));
        (_rotYSlider, _rotYVal) = AddAxisRow("Rot. Y", new Color(0.55f, 0.92f, 0.58f));
        (_rotZSlider, _rotZVal) = AddAxisRow("Rot. Z", new Color(0.55f, 0.76f, 0.98f));

        var boneBtnRow = new HBoxContainer();
        boneBtnRow.AddThemeConstantOverride("separation", 6);
        var resetBoneBtn = new Button { Text = "Zerar Osso", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        resetBoneBtn.Pressed += () =>
        {
            var bone = GetSelectedBoneName();
            if (bone is null) return;
            _poseController?.SetManualBoneEuler(bone, Vector3.Zero);
            SyncSlidersToSelectedBone();
        };
        var resetAllPoseBtn = new Button { Text = "Resetar Toda Pose", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        resetAllPoseBtn.Pressed += () =>
        {
            _poseController?.ResetManualPose();
            SyncSlidersToSelectedBone();
        };
        boneBtnRow.AddChild(resetBoneBtn);
        boneBtnRow.AddChild(resetAllPoseBtn);
        AddChild(boneBtnRow);

        // Save / Load Pose JSON (%AppData%\XivCharViewer\Poses)
        var ioRow = new HBoxContainer();
        ioRow.AddThemeConstantOverride("separation", 6);
        var savePoseBtn = new Button { Text = "Salvar Pose (.json)", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        savePoseBtn.Pressed += () =>
        {
            if (_poseController is null) return;
            var saved = _poseController.SavePoseJson($"Pose_{DateTime.Now:HHmmss}");
            _poseStatusLabel.Text = $"Salvo em: {Path.GetFileName(saved)} (%AppData%\\XivCharViewer\\Poses)";
        };
        var loadPoseBtn = new Button { Text = "Carregar Pose...", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        loadPoseBtn.Pressed += () =>
        {
            string dir = Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
                "XivCharViewer",
                "Poses");
            Directory.CreateDirectory(dir);
            _loadPoseDialog.CurrentDir = dir;
            _loadPoseDialog.PopupCentered(new Vector2I(640, 420));
        };
        ioRow.AddChild(savePoseBtn);
        ioRow.AddChild(loadPoseBtn);
        AddChild(ioRow);

        _poseStatusLabel = new Label
        {
            Text = "Dica: você pode pausar um emote e ajustar os ossos manualmente!",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.72f, 0.78f, 0.88f)
        };
        _poseStatusLabel.AddThemeFontSizeOverride("font_size", 11);
        AddChild(_poseStatusLabel);

        _loadPoseDialog = new FileDialog
        {
            Title = "Carregar Pose (.json)",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Filters = ["*.json ; Poses JSON"],
            UseNativeDialog = true
        };
        _loadPoseDialog.FileSelected += path =>
        {
            _poseController?.LoadPoseJson(path);
            SyncSlidersToSelectedBone();
            _poseStatusLabel.Text = $"Pose carregada: {Path.GetFileName(path)}";
        };
        AddChild(_loadPoseDialog);
    }

    private (HSlider Slider, Label ValueLabel) AddAxisRow(string label, Color tint)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var lbl = new Label { Text = label, CustomMinimumSize = new Vector2(46, 0), Modulate = tint };
        lbl.AddThemeFontSizeOverride("font_size", 11);
        var slider = new HSlider
        {
            MinValue = -180,
            MaxValue = 180,
            Step = 1,
            Value = 0,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        var valLbl = new Label { Text = "0°", CustomMinimumSize = new Vector2(40, 0), HorizontalAlignment = HorizontalAlignment.Right };
        valLbl.AddThemeFontSizeOverride("font_size", 11);

        slider.ValueChanged += _ => OnRotationSliderChanged();
        row.AddChild(lbl);
        row.AddChild(slider);
        row.AddChild(valLbl);
        AddChild(row);
        return (slider, valLbl);
    }

    private void RefreshEmoteList()
    {
        if (_emotes is null) return;

        foreach (Node child in _emoteListBox.GetChildren())
            child.QueueFree();

        var results = _emotes.SearchEmotes(_emoteSearchEdit.Text, maxResults: 80);
        foreach (var emote in results)
        {
            var captured = emote;
            var btn = new Button
            {
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 32),
                ExpandIcon = true,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                Text = captured.Name,
                TooltipText = $"{captured.Name} ({captured.TimelineKey})"
            };
            btn.AddThemeFontSizeOverride("font_size", 12);

            var iconTex = GetOrLoadIcon(captured.IconId);
            if (iconTex is not null)
                btn.Icon = iconTex;

            btn.Pressed += () => PlayEmote(captured);
            _emoteListBox.AddChild(btn);
        }
    }

    private void PlayEmote(EmoteInfo emote)
    {
        if (_emotes is null || _splineDecoder is null || _poseController is null)
            return;

        try
        {
            var papPath = _emotes.ResolvePapForRace(_currentRaceCode, emote.TimelineKey) ?? emote.PapPath;
            var anim = _splineDecoder.DecodePap(papPath, emote.Name);
            if (anim is null)
            {
                _playingLabel.Text = $"Não foi possível decodificar: {emote.Name}";
                return;
            }

            // Decode linked facial animation referenced in the emote's TMB timeline (cfxf_*)
            DecodedAnimation? linkedFacial = null;
            foreach (var clipName in anim.LinkedFacialClips)
            {
                linkedFacial = _splineDecoder.DecodeFacialClip(_currentRaceCode, _currentFaceSkelId, clipName);
                if (linkedFacial is not null)
                    break;
            }
            // Fallback: try matching by the emote's timeline short name (e.g. emote/bow -> cfxf_bow)
            if (linkedFacial is null && !string.IsNullOrEmpty(emote.TimelineKey))
            {
                string shortKey = emote.TimelineKey.Contains('/')
                    ? emote.TimelineKey[(emote.TimelineKey.LastIndexOf('/') + 1)..]
                    : emote.TimelineKey;
                linkedFacial = _splineDecoder.DecodeFacialClip(_currentRaceCode, _currentFaceSkelId, shortKey);
            }

            _poseController.PlayAnimation(anim, linkedFacial);
            string faceTag = linkedFacial is not null ? $" + rosto ({linkedFacial.Name})" : "";
            _playingLabel.Text = $"▶ {emote.Name} ({anim.Duration:F2}s{faceTag})";
            _playPauseBtn.Disabled = false;
            UpdatePlayPauseLabel();
        }
        catch (Exception ex)
        {
            _playingLabel.Text = $"Erro ao carregar emote: {ex.Message}";
            GD.PrintErr(ex);
        }
    }

    private void OnPlaybackTimeUpdated(float current, float duration)
    {
        _suppressTimeline = true;
        _timelineSlider.MaxValue = MathF.Max(0.01f, duration);
        _timelineSlider.Value = current;
        _timeLabel.Text = $"{current:F2}s / {duration:F2}s";
        _suppressTimeline = false;
        UpdatePlayPauseLabel();
    }

    private void UpdatePlayPauseLabel()
    {
        if (_poseController is null) return;
        _playPauseBtn.Text = _poseController.IsPlaying ? "⏸ Pausar" : "▶ Play";
    }

    private void PopulateExpressionDropdown()
    {
        _expressionSelector.Clear();
        _expressionSelector.AddItem("Automática (segue o Emote)", 0);
        _expressionSelector.SetItemMetadata(0, "__AUTO__");

        _expressionSelector.AddItem("Neutra (Sem expressão)", 1);
        _expressionSelector.SetItemMetadata(1, "__NONE__");

        for (int i = 0; i < _expressions.Count; i++)
        {
            var expr = _expressions[i];
            int idx = _expressionSelector.ItemCount;
            _expressionSelector.AddItem(expr.Name, idx);
            _expressionSelector.SetItemMetadata(idx, expr.ClipKey);
        }

        _expressionSelector.Select(0);
    }

    private void ApplySelectedFacialExpression()
    {
        if (_poseController is null || _splineDecoder is null || _expressionSelector.ItemCount == 0)
            return;

        int sel = _expressionSelector.Selected;
        if (sel < 0 || sel >= _expressionSelector.ItemCount)
            return;

        string key = _expressionSelector.GetItemMetadata(sel).AsString();
        if (key == "__AUTO__")
        {
            _poseController.SetManualFacialExpression(null);
            return;
        }

        if (key == "__NONE__")
        {
            // Empty additive animation suppresses the emote's auto facial clip without changing rest pose
            _poseController.SetManualFacialExpression(new DecodedAnimation
            {
                Name = "Neutral",
                Duration = 0.033f,
                NumFrames = 1,
                SourceRaceCode = _currentRaceCode,
                IsAdditive = true
            });
            return;
        }

        var exprName = _expressionSelector.GetItemText(sel);
        var decoded = _splineDecoder.DecodeFacialClip(_currentRaceCode, _currentFaceSkelId, key, exprName);
        _poseController.SetManualFacialExpression(decoded);
    }

    private void RefreshBoneDropdown()
    {
        _boneSelector.Clear();
        if (_currentSkeleton is null)
            return;

        if (!_showAllBonesCheck.ButtonPressed)
        {
            foreach (var (boneName, labelPt) in CuratedBones)
            {
                int idx = _currentSkeleton.FindBone(boneName);
                if (idx >= 0)
                {
                    _boneSelector.AddItem(labelPt, idx);
                    _boneSelector.SetItemMetadata(_boneSelector.ItemCount - 1, boneName);
                }
            }
        }
        else
        {
            foreach (var b in _currentSkeleton.Bones)
            {
                _boneSelector.AddItem($"{b.Name} (#{b.Index})", b.Index);
                _boneSelector.SetItemMetadata(_boneSelector.ItemCount - 1, b.Name);
            }
        }

        if (_boneSelector.ItemCount > 0)
        {
            _boneSelector.Select(0);
            SyncSlidersToSelectedBone();
        }
    }

    private string? GetSelectedBoneName()
    {
        int sel = _boneSelector.Selected;
        if (sel < 0 || sel >= _boneSelector.ItemCount)
            return null;
        return _boneSelector.GetItemMetadata(sel).AsString();
    }

    private void SyncSlidersToSelectedBone()
    {
        var bone = GetSelectedBoneName();
        var euler = (bone is not null && _poseController is not null)
            ? _poseController.GetManualBoneEuler(bone)
            : Vector3.Zero;

        _suppressSliders = true;
        _rotXSlider.Value = euler.X;
        _rotYSlider.Value = euler.Y;
        _rotZSlider.Value = euler.Z;
        _rotXVal.Text = $"{euler.X:F0}°";
        _rotYVal.Text = $"{euler.Y:F0}°";
        _rotZVal.Text = $"{euler.Z:F0}°";
        _suppressSliders = false;
    }

    private void OnRotationSliderChanged()
    {
        if (_suppressSliders) return;
        var bone = GetSelectedBoneName();
        if (bone is null) return;

        var euler = new Vector3((float)_rotXSlider.Value, (float)_rotYSlider.Value, (float)_rotZSlider.Value);
        _rotXVal.Text = $"{euler.X:F0}°";
        _rotYVal.Text = $"{euler.Y:F0}°";
        _rotZVal.Text = $"{euler.Z:F0}°";
        _poseController?.SetManualBoneEuler(bone, euler);
    }

    private ImageTexture? GetOrLoadIcon(uint iconId)
    {
        if (iconId == 0 || _icons is null)
            return null;

        if (_emoteIconCache.TryGetValue(iconId, out var cached))
            return cached;

        var decoded = _icons.DecodeIcon(iconId);
        var tex = TextureBuilder.CreateTexture(decoded);
        _emoteIconCache[iconId] = tex;
        return tex;
    }

    private static Label MakeHeader(string text)
    {
        var lbl = new Label { Text = text, Modulate = new Color(0.90f, 0.92f, 0.98f) };
        lbl.AddThemeFontSizeOverride("font_size", 13);
        return lbl;
    }
}
