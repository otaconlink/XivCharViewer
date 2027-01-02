using Godot;
using XivViewer.Core.Models;

namespace XivViewer.Godot.Rendering;

/// <summary>
/// Procedural PBR studio furniture props (stools, benches, armchairs, editorial cubes,
/// studio daybeds, classic beds, and floor cushions) dynamically fitted to the live 3D skeleton
/// so FFXIV Sit (Chair), Sit (Ground), and Lie Down poses rest cleanly on the furniture
/// with zero leg/body clipping across every race and /cpose variant.
/// </summary>
public sealed partial class StudioFurnitureRig : Node3D
{
    private readonly Node3D _propRoot;
    private readonly StandardMaterial3D _fabricMat;
    private readonly StandardMaterial3D _woodMat;
    private readonly StandardMaterial3D _goldMat;
    private readonly StandardMaterial3D _linenMat;
    private readonly StandardMaterial3D _cubeMat;

    private StudioFurnitureKind _requestedKind = StudioFurnitureKind.None;
    private StudioFurnitureKind _builtKind = StudioFurnitureKind.None;
    private float _builtSeatHeight = -1f;
    private float _characterHeightScale = 1.0f;
    private StudioFurnitureSettings _settings = new();
    private bool _temporarilyHiddenByCapture;

    public StudioFurnitureKind ActiveKind => _builtKind;

    public static bool IsBedOrFloorProp(StudioFurnitureKind kind) =>
        kind is StudioFurnitureKind.StudioDaybed or StudioFurnitureKind.EorzeanBed or StudioFurnitureKind.FloorCushion;

    public StudioFurnitureRig()
    {
        Name = "StudioFurnitureRig";
        _propRoot = new Node3D { Name = "FurniturePropRoot" };
        AddChild(_propRoot);

        _fabricMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.17f, 0.22f, 0.34f, 1f),
            Roughness = 0.80f,
            Metallic = 0.02f
        };
        _woodMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.25f, 0.17f, 0.12f, 1f),
            Roughness = 0.50f,
            Metallic = 0.04f
        };
        _goldMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.82f, 0.68f, 0.39f, 1f),
            Roughness = 0.28f,
            Metallic = 0.86f
        };
        _linenMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.91f, 0.89f, 0.84f, 1f),
            Roughness = 0.88f,
            Metallic = 0.0f
        };
        _cubeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.28f, 0.32f, 0.40f, 1f),
            Roughness = 0.62f,
            Metallic = 0.03f
        };
    }

    public void SetCaptureHidden(bool hidden)
    {
        _temporarilyHiddenByCapture = hidden;
        if (hidden)
            Visible = false;
    }

    public void ApplySettings(StudioFurnitureKind kind, StudioFurnitureSettings settings, float characterHeightScale)
    {
        _settings.CopyFrom(settings);
        _requestedKind = kind;
        _characterHeightScale = Mathf.Clamp(characterHeightScale, 0.65f, 1.40f);

        var (r, g, b) = StudioLightMath.ParseHexRgb(_settings.FabricColorHex);
        var fabCol = new Color(r, g, b, 1f);
        _fabricMat.AlbedoColor = fabCol;
        _cubeMat.AlbedoColor = fabCol.Lerp(new Color(0.85f, 0.86f, 0.88f, 1f), 0.18f);

        if (kind == StudioFurnitureKind.None)
        {
            Visible = false;
            _builtKind = StudioFurnitureKind.None;
            return;
        }

        float fallbackSeatH = Mathf.Clamp(0.50f * _characterHeightScale, 0.24f, 0.68f);
        if (_builtKind != kind || _builtSeatHeight < 0f)
            RebuildMesh(kind, fallbackSeatH);

        Visible = !_temporarilyHiddenByCapture;
    }

    /// <summary>
    /// Fits the furniture height, horizontal position, and (for beds/cushions) character elevation
    /// to the settled end-of-animation bone pose (or live Skeleton3D when static) so chairs and beds
    /// sit rock-solid in their final resting spot instead of moving during sit-down / lie-down transitions.
    /// </summary>
    public void SyncToLiveCharacter(
        Skeleton3D? skel3D,
        XivSkeleton? xivSkel,
        Node3D? characterRoot,
        bool hideBecauseEmotePlaying,
        Vector3[]? settledBoneModelPositions = null)
    {
        if (characterRoot is null || !GodotObject.IsInstanceValid(characterRoot))
            return;

        if (_requestedKind == StudioFurnitureKind.None || hideBecauseEmotePlaying)
        {
            Visible = false;
            if (characterRoot.Position.LengthSquared() > 1e-6f)
                characterRoot.Position = Vector3.Zero;
            return;
        }

        Visible = !_temporarilyHiddenByCapture;

        if (skel3D is null || !GodotObject.IsInstanceValid(skel3D) || xivSkel is null)
        {
            _propRoot.Position = new Vector3(0f, _settings.HeightOffset, _settings.DepthOffset);
            return;
        }

        float scale = Mathf.Clamp(characterRoot.Scale.Y, 0.65f, 1.40f);
        _characterHeightScale = scale;

        Vector3 BoneLocalWorld(string boneName, out bool found)
        {
            int idx = xivSkel.FindBone(boneName);
            if (idx < 0)
            {
                found = false;
                return Vector3.Zero;
            }
            found = true;
            // Measure in un-lifted character world coordinates (Scale applied, root offset excluded!).
            // Use settled end-of-animation bone positions when available so furniture never slides/bobs during transitions.
            Vector3 modelPos = (settledBoneModelPositions is not null && idx < settledBoneModelPositions.Length)
                ? settledBoneModelPositions[idx]
                : skel3D.GetBoneGlobalPose(idx).Origin;
            return modelPos * scale;
        }

        if (IsBedOrFloorProp(_requestedKind))
        {
            // Beds & Floor Cushions: keep bed planted solidly on the studio floor (Y=0) and lift the character
            // cleanly onto the mattress/cushion surface so arms, hips, legs, and tail never sink into the bed!
            if (_builtKind != _requestedKind)
                RebuildMesh(_requestedKind, 0.50f * scale);

            float surfaceTopY = _requestedKind switch
            {
                StudioFurnitureKind.StudioDaybed => 0.115f,
                StudioFurnitureKind.EorzeanBed => 0.285f,
                StudioFurnitureKind.FloorCushion => 0.068f,
                _ => 0.10f
            };

            // Measure lowest body bone in un-lifted character space across torso, head, arms, legs, feet
            string[] contactBones =
            [
                "j_kao", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kosi",
                "j_ude_a_l", "j_ude_a_r", "j_ude_b_l", "j_ude_b_r", "j_te_l", "j_te_r",
                "j_asi_a_l", "j_asi_a_r", "j_asi_b_l", "j_asi_b_r", "j_asi_c_l", "j_asi_c_r"
            ];
            float minBoneY = float.MaxValue;
            float sumX = 0f;
            int cntX = 0;
            foreach (string bn in contactBones)
            {
                var p = BoneLocalWorld(bn, out bool ok);
                if (!ok) continue;
                if (p.Y < minBoneY) minBoneY = p.Y;
                sumX += p.X;
                cntX++;
            }

            // Account for soft-tissue radius (~0.058m * scale) around the lowest bone center
            float bodyBottomY = minBoneY < float.MaxValue
                ? MathF.Max(0f, minBoneY - 0.058f * scale)
                : 0f;

            // Keep the bed planted solidly on the studio floor (Y=0) and lift the character cleanly onto the mattress!
            // User's HeightOffset slider fine-tunes character elevation relative to the mattress surface.
            float liftY = MathF.Max(0f, (surfaceTopY + _settings.HeightOffset) - bodyBottomY);
            characterRoot.Position = new Vector3(0f, liftY, 0f);

            // Center bed horizontally under the lying body and align pillow behind the head!
            var head = BoneLocalWorld("j_kao", out bool hasHead);
            var pelvis = BoneLocalWorld("j_kosi", out bool hasPelvis);
            var footL = BoneLocalWorld("j_asi_c_l", out bool hasFL);
            var footR = BoneLocalWorld("j_asi_c_r", out bool hasFR);

            float centerX = cntX > 0 ? sumX / cntX : 0f;
            float propZ = 0f;
            if (_requestedKind == StudioFurnitureKind.FloorCushion)
            {
                propZ = hasPelvis ? pelvis.Z : 0f;
            }
            else if (hasHead)
            {
                // Place pillow (built at local Z = -0.68m) right beneath/behind the character's head
                // while keeping the whole body comfortably inside the 2.15m mattress length.
                float targetFromHead = head.Z + 0.62f;
                if (hasFL && hasFR)
                {
                    float feetZ = (footL.Z + footR.Z) * 0.5f;
                    float bodyMidZ = (head.Z + feetZ) * 0.5f;
                    // Blend slightly toward body midpoint so feet also stay well inside the mattress
                    propZ = Mathf.Lerp(targetFromHead, bodyMidZ, 0.35f);
                }
                else
                {
                    propZ = targetFromHead;
                }
            }

            _propRoot.Position = new Vector3(centerX, 0f, propZ + _settings.DepthOffset);
        }
        else
        {
            // Chair Props (Stool / Bench / Armchair / Cube):
            // Keep character feet firmly on the studio floor (Y = 0) and fit the chair seat's exact
            // height and Z position directly underneath the seated hips/thighs and strictly behind the calves!
            if (characterRoot.Position.LengthSquared() > 1e-6f)
                characterRoot.Position = Vector3.Zero;

            var hipL = BoneLocalWorld("j_asi_a_l", out bool hasHL);
            var hipR = BoneLocalWorld("j_asi_a_r", out bool hasHR);
            var kneeL = BoneLocalWorld("j_asi_b_l", out bool hasKL);
            var kneeR = BoneLocalWorld("j_asi_b_r", out bool hasKR);
            var ankleL = BoneLocalWorld("j_asi_c_l", out bool hasAL);
            var ankleR = BoneLocalWorld("j_asi_c_r", out bool hasAR);
            var pelvis = BoneLocalWorld("j_kosi", out bool hasPelvis);

            float seatH = Mathf.Clamp(0.50f * scale, 0.22f, 0.72f);
            float seatX = 0f;
            float seatZ = -0.30f;

            if (hasHL && hasHR)
            {
                Vector3 hipMid = (hipL + hipR) * 0.5f;
                seatX = hipMid.X;

                // Underside of seated thigh sits ~0.088m * scale below the hip-to-knee femur line
                float refThighY = (hasKL && hasKR)
                    ? (MathF.Min(hipL.Y, hipR.Y) * 0.74f + MathF.Min(kneeL.Y, kneeR.Y) * 0.26f)
                    : MathF.Min(hipL.Y, hipR.Y);
                seatH = Mathf.Clamp(refThighY - 0.088f * scale, 0.18f, 0.76f);

                // Place seat center under hips/upper thighs while guaranteeing the front edge clears shins/calves!
                float seatHalfDepth = _requestedKind switch
                {
                    StudioFurnitureKind.StudioStool => 0.195f,
                    StudioFurnitureKind.ClassicBench => 0.195f,
                    StudioFurnitureKind.VelvetArmchair => 0.225f,
                    StudioFurnitureKind.PhotoCube => 0.215f,
                    _ => 0.20f
                };

                float desiredZ = hipMid.Z + 0.03f;
                if (hasKL && hasKR)
                {
                    float backOfCalfZ = MathF.Min(kneeL.Z, kneeR.Z) - 0.075f * scale;
                    if (hasAL && hasAR)
                    {
                        float shinZ = MathF.Min(ankleL.Z, ankleR.Z) - 0.06f * scale;
                        backOfCalfZ = MathF.Min(backOfCalfZ, MathF.Max(hipMid.Z + 0.12f, shinZ));
                    }
                    desiredZ = MathF.Min(desiredZ, backOfCalfZ - seatHalfDepth);
                }
                seatZ = desiredZ;
            }
            else if (hasPelvis)
            {
                seatX = pelvis.X;
                seatH = Mathf.Clamp(pelvis.Y - 0.11f * scale, 0.18f, 0.76f);
                seatZ = pelvis.Z;
            }

            float targetSeatH = Mathf.Clamp(seatH + _settings.HeightOffset, 0.14f, 0.90f);
            if (_builtKind != _requestedKind || Mathf.Abs(_builtSeatHeight - targetSeatH) > 0.015f)
                RebuildMesh(_requestedKind, targetSeatH);

            _propRoot.Position = new Vector3(seatX, 0f, seatZ + _settings.DepthOffset);
        }
    }

    private void RebuildMesh(StudioFurnitureKind kind, float seatH)
    {
        foreach (Node child in _propRoot.GetChildren())
            child.QueueFree();

        _builtKind = kind;
        _builtSeatHeight = seatH;

        switch (kind)
        {
            case StudioFurnitureKind.StudioStool:
                BuildStudioStool(seatH);
                break;
            case StudioFurnitureKind.ClassicBench:
                BuildClassicBench(seatH);
                break;
            case StudioFurnitureKind.VelvetArmchair:
                BuildVelvetArmchair(seatH);
                break;
            case StudioFurnitureKind.PhotoCube:
                BuildPhotoCube(seatH);
                break;
            case StudioFurnitureKind.StudioDaybed:
                BuildStudioDaybed();
                break;
            case StudioFurnitureKind.EorzeanBed:
                BuildEorzeanBed();
                break;
            case StudioFurnitureKind.FloorCushion:
                BuildFloorCushion();
                break;
        }
    }

    private void BuildStudioStool(float seatH)
    {
        float cushionH = 0.062f;
        float legH = MathF.Max(0.08f, seatH - cushionH);

        // Round velvet cushion centered at local (0, seatH, 0)
        AddPart(new CylinderMesh { TopRadius = 0.195f, BottomRadius = 0.188f, Height = cushionH, RadialSegments = 28 },
            _fabricMat, new Vector3(0f, seatH - cushionH * 0.5f, 0f));
        // Subtle champagne gold rim underneath cushion
        AddPart(new CylinderMesh { TopRadius = 0.194f, BottomRadius = 0.194f, Height = 0.015f, RadialSegments = 28 },
            _goldMat, new Vector3(0f, seatH - cushionH - 0.0075f, 0f));

        // 4 gently splayed tapered wooden legs
        for (int i = 0; i < 4; i++)
        {
            float ang = Mathf.Pi * 0.25f + i * Mathf.Pi * 0.5f;
            float topR = 0.125f;
            float botR = 0.165f;
            var top = new Vector3(Mathf.Cos(ang) * topR, legH, Mathf.Sin(ang) * topR);
            var bot = new Vector3(Mathf.Cos(ang) * botR, 0f, Mathf.Sin(ang) * botR);
            AddStrut(top, bot, 0.018f, 0.013f, _woodMat);
        }

        // Gold footrest ring
        float ringY = legH * 0.34f;
        AddPart(new TorusMesh { InnerRadius = 0.135f, OuterRadius = 0.150f, Rings = 28, RingSegments = 10 },
            _goldMat, new Vector3(0f, ringY, 0f));
    }

    private void BuildClassicBench(float seatH)
    {
        float cushionH = 0.058f;
        float frameH = 0.042f;
        float legH = MathF.Max(0.06f, seatH - cushionH - frameH);

        // Plush top cushion centered at local Z = 0
        AddPart(new BoxMesh { Size = new Vector3(0.90f, cushionH, 0.39f) },
            _fabricMat, new Vector3(0f, seatH - cushionH * 0.5f, 0f));
        // Wood base apron
        AddPart(new BoxMesh { Size = new Vector3(0.94f, frameH, 0.42f) },
            _woodMat, new Vector3(0f, seatH - cushionH - frameH * 0.5f, 0f));
        // Gold decorative trim rail
        AddPart(new BoxMesh { Size = new Vector3(0.95f, 0.012f, 0.43f) },
            _goldMat, new Vector3(0f, seatH - cushionH - frameH + 0.006f, 0f));

        // 4 sturdy bench legs
        foreach (float x in new[] { -0.40f, 0.40f })
        {
            foreach (float z in new[] { -0.15f, 0.15f })
            {
                AddPart(new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.019f, Height = legH, RadialSegments = 14 },
                    _woodMat, new Vector3(x, legH * 0.5f, z));
                AddPart(new CylinderMesh { TopRadius = 0.021f, BottomRadius = 0.019f, Height = 0.030f, RadialSegments = 14 },
                    _goldMat, new Vector3(x, 0.015f, z));
            }
        }
    }

    private void BuildVelvetArmchair(float seatH)
    {
        float cushionH = 0.075f;
        float frameH = 0.055f;
        float legH = MathF.Max(0.06f, seatH - cushionH - frameH);

        // Seat cushion & base centered at local Z = 0
        AddPart(new BoxMesh { Size = new Vector3(0.56f, cushionH, 0.45f) },
            _fabricMat, new Vector3(0f, seatH - cushionH * 0.5f, 0f));
        AddPart(new BoxMesh { Size = new Vector3(0.60f, frameH, 0.48f) },
            _woodMat, new Vector3(0f, seatH - cushionH - frameH * 0.5f, 0f));

        // High sculpted backrest placed cleanly behind character spine so hair/cape/tail have generous clearance
        float backH = 0.60f * _characterHeightScale;
        AddPart(new BoxMesh { Size = new Vector3(0.58f, backH, 0.08f) },
            _fabricMat, new Vector3(0f, seatH + backH * 0.5f - 0.03f, -0.245f));
        AddPart(new BoxMesh { Size = new Vector3(0.62f, backH + 0.04f, 0.04f) },
            _woodMat, new Vector3(0f, seatH + backH * 0.5f - 0.03f, -0.29f));
        AddPart(new BoxMesh { Size = new Vector3(0.63f, 0.024f, 0.055f) },
            _goldMat, new Vector3(0f, seatH + backH - 0.01f, -0.275f));

        // Armrests (wide enough to never clip seated hips/arms)
        float armH = 0.19f * _characterHeightScale;
        foreach (float sx in new[] { -0.31f, 0.31f })
        {
            AddPart(new BoxMesh { Size = new Vector3(0.065f, armH, 0.42f) },
                _fabricMat, new Vector3(sx, seatH + armH * 0.5f - 0.02f, -0.02f));
            AddPart(new BoxMesh { Size = new Vector3(0.074f, 0.016f, 0.44f) },
                _goldMat, new Vector3(sx, seatH + armH - 0.015f, -0.02f));
        }

        // 4 legs
        foreach (float x in new[] { -0.24f, 0.24f })
        {
            foreach (float z in new[] { -0.18f, 0.18f })
            {
                AddPart(new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.018f, Height = legH, RadialSegments = 14 },
                    _woodMat, new Vector3(x, legH * 0.5f, z));
            }
        }
    }

    private void BuildPhotoCube(float seatH)
    {
        AddPart(new BoxMesh { Size = new Vector3(0.43f, seatH, 0.43f) },
            _cubeMat, new Vector3(0f, seatH * 0.5f, 0f));
        AddPart(new BoxMesh { Size = new Vector3(0.438f, 0.012f, 0.438f) },
            _goldMat, new Vector3(0f, seatH - 0.008f, 0f));
    }

    private void BuildStudioDaybed()
    {
        // Modern studio daybed with top surface at Y = 0.115m
        float baseH = 0.035f;
        float matH = 0.080f;
        float topY = baseH + matH;
        AddPart(new BoxMesh { Size = new Vector3(1.18f, baseH, 2.20f) },
            _woodMat, new Vector3(0f, baseH * 0.5f, 0f));
        AddPart(new BoxMesh { Size = new Vector3(1.12f, matH, 2.12f) },
            _linenMat, new Vector3(0f, baseH + matH * 0.5f, 0f));

        // Folded accent throw blanket near the foot (+Z)
        AddPart(new BoxMesh { Size = new Vector3(1.14f, 0.018f, 0.52f) },
            _fabricMat, new Vector3(0f, topY + 0.004f, 0.76f));

        // Soft bolster pillow positioned cleanly behind head (-Z)
        var pillow = AddPart(new CapsuleMesh { Radius = 0.070f, Height = 0.72f, RadialSegments = 18, Rings = 8 },
            _fabricMat, new Vector3(0f, topY + 0.040f, -0.82f));
        pillow.RotationDegrees = new Vector3(0f, 0f, 90f);
    }

    private void BuildEorzeanBed()
    {
        // Elevated classic wooden & gold bed with mattress top at Y = 0.285m
        float legH = 0.12f;
        float frameH = 0.055f;
        float matH = 0.110f;
        float topY = legH + frameH + matH; // 0.285m

        // 4 legs & headboard posts
        foreach (float px in new[] { -0.68f, 0.68f })
        {
            // Foot posts
            AddPart(new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.024f, Height = legH + frameH + 0.08f, RadialSegments = 14 },
                _woodMat, new Vector3(px, (legH + frameH + 0.08f) * 0.5f, 1.06f));
            AddPart(new SphereMesh { Radius = 0.040f, Height = 0.080f, RadialSegments = 14, Rings = 8 },
                _goldMat, new Vector3(px, legH + frameH + 0.10f, 1.06f));

            // Tall headboard posts
            AddPart(new CylinderMesh { TopRadius = 0.034f, BottomRadius = 0.028f, Height = 0.94f, RadialSegments = 14 },
                _woodMat, new Vector3(px, 0.47f, -1.06f));
            AddPart(new SphereMesh { Radius = 0.048f, Height = 0.096f, RadialSegments = 14, Rings = 8 },
                _goldMat, new Vector3(px, 0.96f, -1.06f));
        }

        // Bed frame + mattress
        AddPart(new BoxMesh { Size = new Vector3(1.38f, frameH, 2.18f) },
            _woodMat, new Vector3(0f, legH + frameH * 0.5f, 0f));
        AddPart(new BoxMesh { Size = new Vector3(1.39f, 0.014f, 2.19f) },
            _goldMat, new Vector3(0f, legH + frameH - 0.008f, 0f));
        AddPart(new BoxMesh { Size = new Vector3(1.28f, matH, 2.08f) },
            _linenMat, new Vector3(0f, legH + frameH + matH * 0.5f, 0f));

        // Plush duvet runner near feet
        AddPart(new BoxMesh { Size = new Vector3(1.30f, 0.020f, 0.80f) },
            _fabricMat, new Vector3(0f, topY + 0.005f, 0.62f));
        AddPart(new BoxMesh { Size = new Vector3(1.31f, 0.012f, 0.04f) },
            _goldMat, new Vector3(0f, topY + 0.014f, 0.22f));

        // Ornate headboard
        AddPart(new BoxMesh { Size = new Vector3(1.38f, 0.72f, 0.07f) },
            _woodMat, new Vector3(0f, 0.50f, -1.06f));
        AddPart(new BoxMesh { Size = new Vector3(1.20f, 0.50f, 0.04f) },
            _fabricMat, new Vector3(0f, 0.53f, -1.02f));
        AddPart(new BoxMesh { Size = new Vector3(1.40f, 0.028f, 0.085f) },
            _goldMat, new Vector3(0f, 0.86f, -1.06f));

        // Two plush pillows behind head
        foreach (float px in new[] { -0.31f, 0.31f })
        {
            AddPart(new BoxMesh { Size = new Vector3(0.50f, 0.085f, 0.28f) },
                _linenMat, new Vector3(px, topY + 0.040f, -0.84f));
        }
    }

    private void BuildFloorCushion()
    {
        // Circular studio rug + plush floor cushion (top surface at Y = 0.068m)
        AddPart(new CylinderMesh { TopRadius = 0.84f, BottomRadius = 0.86f, Height = 0.010f, RadialSegments = 40 },
            _linenMat, new Vector3(0f, 0.005f, 0f));
        AddPart(new TorusMesh { InnerRadius = 0.78f, OuterRadius = 0.81f, Rings = 40, RingSegments = 8 },
            _goldMat, new Vector3(0f, 0.011f, 0f));

        AddPart(new CylinderMesh { TopRadius = 0.34f, BottomRadius = 0.36f, Height = 0.058f, RadialSegments = 28 },
            _fabricMat, new Vector3(0f, 0.039f, 0f));
    }

    private MeshInstance3D AddPart(Mesh mesh, Material mat, Vector3 localPos)
    {
        var mi = new MeshInstance3D
        {
            Mesh = mesh,
            Position = localPos,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        mi.SetSurfaceOverrideMaterial(0, mat);
        _propRoot.AddChild(mi);
        return mi;
    }

    private void AddStrut(Vector3 from, Vector3 to, float rTop, float rBot, Material mat)
    {
        Vector3 diff = to - from;
        float len = diff.Length();
        if (len < 0.001f) return;

        var mi = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = rTop, BottomRadius = rBot, Height = len, RadialSegments = 12 },
            Position = (from + to) * 0.5f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        mi.SetSurfaceOverrideMaterial(0, mat);

        Vector3 dir = diff.Normalized();
        Vector3 up = Vector3.Up;
        if (Mathf.Abs(dir.Dot(up)) < 0.999f)
        {
            Vector3 axis = up.Cross(dir).Normalized();
            float angle = Mathf.Acos(Mathf.Clamp(up.Dot(dir), -1f, 1f));
            mi.Basis = new Basis(axis, angle);
        }
        _propRoot.AddChild(mi);
    }
}
