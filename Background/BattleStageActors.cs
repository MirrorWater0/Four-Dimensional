using System.Collections.Generic;
using Godot;

/// <summary>Projects the existing animated combat art into the sanctum without moving its gameplay nodes.</summary>
public partial class BattleStageActors : Node3D {
    private static readonly Vector2I CaptureSize = new(512, 640);
    private static readonly Vector2 CaptureFoot = new(256, 440);
    private const float CapturePixelsPerCanvasPixel = 1.15f;
    private const uint CourtSurfaceLayer = 2;
    private const uint LiveReflectionLayer = 4;

    private sealed class ActorView {
        public Character Owner;
        public bool CanvasRouted;
        public float LastOpacity = -1f;
        public float LastSelected = -1f;
        public float SelectionAmount;
        public Vector4? LastArcGeometry;
        public Vector2? LastOuterScale;
        public Vector4? LastRingStyle;
        public Vector4? LastWallStyle;
        public Color? LastTint;
        public Color? LastWallTint;
        public Transform3D? LastWallPose;
        public bool? LastVisible;
        public Transform3D? LastPortraitPose;
        public Transform3D? LastContactPose;
        public Transform2D? LastCapturePose;
        public Color? LastCaptureTint;
        public void InvalidateCanvasRoute() => CanvasRouted = false;
        public Node2D Body;
        public Node2D AlternateBody;
        public DamageImmuneShieldVfx Shield;
        public CharacterShadow FlatShadow;
        public bool FlatShadowWasVisible;
        public SubViewport Capture;
        public Rid CaptureParent;
        public MeshInstance3D Portrait;
        public MeshInstance3D Contact;
        public ShaderMaterial ContactMaterial;
        public MeshInstance3D Wall;
        public ShaderMaterial WallMaterial;
    }

    private readonly Dictionary<Character, ActorView> _actors = new();
    private readonly HashSet<Character> _present = new();
    private readonly List<Character> _removed = new();
    private Battle _battle;
    private SubViewport _viewport;
    private TextureRect _backdrop;
    private Camera3D _camera;
    private Shader _portraitShader;
    private Shader _contactShader;
    private Shader _wallShader;
    private QuadMesh _quad;
    private ArrayMesh _wallMesh;

    public override void _Ready() {
        _battle = GetNode<Battle>("../../..");
        if (_battle.WarmupMode) {
            SetProcess(false);
            return;
        }
        _viewport = GetParent<SubViewport>();
        _backdrop = GetNode<TextureRect>("../../BattleAtmosphere");
        _camera = GetNode<Camera3D>("../StageCamera");
        _camera.MakeCurrent();
        _portraitShader = GD.Load<Shader>("res://shader/Effect/BattleStageActor.gdshader");
        _contactShader = GD.Load<Shader>("res://shader/Effect/BattleStageContact.gdshader");
        _wallShader = GD.Load<Shader>("res://shader/Effect/BattleStageIndicatorWall.gdshader");
        _quad = new QuadMesh { Size = Vector2.One };
        _wallMesh = BuildIndicatorWall();
    }

    public override void _Process(double delta) {
        if (_backdrop.Size.X <= 0f || _backdrop.Size.Y <= 0f)
            return;

        Transform2D toBackdrop = _backdrop.GetGlobalTransform().AffineInverse();
        Vector2 toViewport = (Vector2)_viewport.Size / _backdrop.Size;
        _present.Clear();
        Character selectedOwner = _battle.CharacterControl.SelectedCardIndicatorOwner;
        UpdateTeam(_battle.Left, toBackdrop, toViewport, selectedOwner, (float)delta);
        UpdateTeam(_battle.Right, toBackdrop, toViewport, selectedOwner, (float)delta);
        _removed.Clear();
        foreach (var pair in _actors) {
            if (!_present.Contains(pair.Key)) {
                Release(pair.Value);
                _removed.Add(pair.Key);
            }
        }
        foreach (Character character in _removed)
            _actors.Remove(character);
    }

    private void UpdateTeam(Node2D team, Transform2D toBackdrop, Vector2 toViewport,
        Character selectedOwner, float delta) {
        for (int i = 0, count = team.GetChildCount(); i < count; i++) {
            if (team.GetChild(i) is not Character character || !IsInstanceValid(character.Sprite)
                || character.Sprite.GetParent() != character || character.Sprite.TopLevel)
                continue;
            _present.Add(character);
            if (!_actors.TryGetValue(character, out ActorView view) || view.Body != character.Sprite) {
                if (view != null)
                    Release(view);
                view = CreateView(character);
                _actors[character] = view;
            }
            UpdateActor(character, view, team, toBackdrop, toViewport, character == selectedOwner, delta);
        }
    }

    private ActorView CreateView(Character character) {
        var capture = new SubViewport {
            Name = "ArtCapture", Size = CaptureSize, World2D = new World2D(),
            Disable3D = true, GuiDisableInput = true, TransparentBg = true, UseHdr2D = true,
            Msaa2D = Viewport.Msaa.Disabled,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenParentVisible,
        };
        AddChild(capture);
        Rid captureParent = RenderingServer.CanvasItemCreate();
        RenderingServer.CanvasItemSetParent(captureParent, capture.World2D.Canvas);
        var portraitMaterial = new ShaderMaterial { Shader = _portraitShader };
        portraitMaterial.SetShaderParameter("art", capture.GetTexture());
        var stageEnvironment = _camera.Environment ?? _viewport.FindWorld3D()?.Environment;
        float exposure = stageEnvironment?.TonemapExposure ?? 1f;
        portraitMaterial.SetShaderParameter("inverse_stage_exposure", 1f / Mathf.Max(exposure, 0.001f));
        var contactMaterial = new ShaderMaterial { Shader = _contactShader };
        var portrait = MakeQuad("CharacterInWorld", portraitMaterial);
        portrait.Layers |= LiveReflectionLayer;
        var contact = MakeQuad("GroundContact", contactMaterial);
        contact.Layers = CourtSurfaceLayer; // The receiving surface and its contact decals are excluded from the mirror.
        var wallMaterial = new ShaderMaterial { Shader = _wallShader, RenderPriority = 1 };
        var wall = new MeshInstance3D {
            Name = "CardLightScreen", Mesh = _wallMesh, MaterialOverride = wallMaterial,
            Visible = false, Layers = CourtSurfaceLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(wall);
        var flatShadow = character.CharacterShadow;
        // Some units bind their animations to SpineSprite but show the sibling Sprite in battle.
        // Route both through the same capture so switching art never drops out of the mirror.
        var alternateBody = character.GetNodeOrNull<Node2D>(character.Sprite.Name == "Sprite"
            ? "SpineSprite" : "Sprite");
        if (alternateBody == character.Sprite || alternateBody?.TopLevel == true)
            alternateBody = null;
        var view = new ActorView {
            Owner = character, Body = character.Sprite, AlternateBody = alternateBody,
            Capture = capture, CaptureParent = captureParent,
            FlatShadow = flatShadow, FlatShadowWasVisible = flatShadow?.Visible == true,
            Portrait = portrait, Contact = contact, ContactMaterial = contactMaterial,
            Wall = wall, WallMaterial = wallMaterial,
        };
        // Formation changes can take a character out of the tree and back in between two frames.
        // Godot then reattaches both art nodes to the regular canvas. Rebind on the next stage update.
        character.TreeEntered += view.InvalidateCanvasRoute;
        return view;
    }

    private MeshInstance3D MakeQuad(string label, Material material) {
        var mesh = new MeshInstance3D {
            Name = label, Mesh = _quad, MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(mesh);
        return mesh;
    }

    private static ArrayMesh BuildIndicatorWall() {
        const int segments = 64;
        using var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        for (int ring = 0; ring < 2; ring++) {
            int start = ring * (segments + 1) * 2;
            for (int i = 0; i <= segments; i++) {
                float angle = i * Mathf.Tau / segments;
                // Mesh bounds include the wider ring. The shader sets both actual radii.
                var point = new Vector3(Mathf.Cos(angle) * 0.5f, 0f, Mathf.Sin(angle) * 0.5f);
                mesh.SetUV(new Vector2(ring, 0f));
                mesh.AddVertex(point);
                mesh.SetUV(new Vector2(ring, 1f));
                mesh.AddVertex(point + Vector3.Up);
                if (i == 0)
                    continue;
                int a = start + (i - 1) * 2;
                mesh.AddIndex(a);
                mesh.AddIndex(a + 1);
                mesh.AddIndex(a + 2);
                mesh.AddIndex(a + 2);
                mesh.AddIndex(a + 1);
                mesh.AddIndex(a + 3);
            }
        }
        return mesh.Commit();
    }

    private void UpdateActor(Character character, ActorView view, Node2D team,
        Transform2D toBackdrop, Vector2 toViewport, bool cardSelected, float delta) {
        CharacterShadow shadow = view.FlatShadow;
        bool hasShadow = IsInstanceValid(shadow);
        Vector2 localFoot = (hasShadow
            ? shadow.Position + shadow.Size * shadow.RingCenter
            : character.Hoverframe.Position + character.Hoverframe.Size * new Vector2(0.5f, 1f))
            + character.StageFootOffset;
        Transform2D pose = toBackdrop * character.GlobalTransform;
        Vector2 footInBackdrop = pose * localFoot;
        Vector2 footPixel = footInBackdrop * toViewport;
        // Keep the floor beneath the formation when a hit animation temporarily lifts the body.
        Vector2 laneOrigin = toBackdrop * (team.GlobalTransform * new Vector2(character.Position.X, character.OriginalPosition.Y));
        Vector2 groundPixel = new(footPixel.X,
            (laneOrigin.Y + (pose * localFoot - pose.Origin).Y) * toViewport.Y);
        Vector3 eye = _camera.ProjectRayOrigin(groundPixel);
        Vector3 direction = _camera.ProjectRayNormal(groundPixel);
        if (direction.Y >= -0.008f) {
            if (view.CanvasRouted)
                ReleaseCanvas(view);
            view.LastVisible = null;
            view.Capture.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            view.Portrait.Hide();
            view.Contact.Hide();
            view.Wall.Hide();
            return;
        }

        Vector3 ground = eye + direction * (-eye.Y / direction.Y);
        float depth = (ground - _camera.GlobalPosition).Dot(-_camera.GlobalBasis.Z);
        // Project a pixel at the same view depth so the 3D body and 2D target controls coincide.
        Vector3 worldFoot = _camera.ProjectPosition(footPixel, depth);
        Vector3 right = _camera.GlobalBasis.X.Normalized();
        Vector3 up = _camera.GlobalBasis.Y.Normalized();
        float worldPerPixel = (_camera.ProjectPosition(footPixel + Vector2.Right, depth) - worldFoot).Length();
        float sx = worldPerPixel * toViewport.X / CapturePixelsPerCanvasPixel;
        float sy = worldPerPixel * toViewport.Y / CapturePixelsPerCanvasPixel;
        Vector2 captureCenter = (Vector2)CaptureSize * 0.5f;
        var center = worldFoot + right * ((captureCenter.X - CaptureFoot.X) * sx)
            + up * ((CaptureFoot.Y - captureCenter.Y) * sy);
        var portraitPose = new Transform3D(new Basis(right * (CaptureSize.X * sx),
            up * (CaptureSize.Y * sy), right.Cross(up)), center);
        if (view.LastPortraitPose != portraitPose) {
            view.Portrait.GlobalTransform = portraitPose;
            view.LastPortraitPose = portraitPose;
        }
        float spread = Mathf.Clamp(character.Hoverframe.Size.X * pose.X.Length(), 135f, 285f)
            * worldPerPixel * toViewport.X;
        var contactBasis = new Basis(Vector3.Right * spread, Vector3.Forward * (spread * 0.72f), Vector3.Up);
        var contactPose = new Transform3D(contactBasis, ground + Vector3.Up * 0.020f);
        if (view.LastContactPose != contactPose) {
            view.Contact.GlobalTransform = contactPose;
            view.LastContactPose = contactPose;
        }

        Color inheritedTint = Colors.White;
        for (Node n = character; n is CanvasItem canvas; n = n.GetParent())
            inheritedTint *= canvas.Modulate;
        Vector2 captureOrigin = CaptureFoot - (pose * localFoot - pose.Origin) * CapturePixelsPerCanvasPixel;
        var capturePose = new Transform2D(pose.X * CapturePixelsPerCanvasPixel,
            pose.Y * CapturePixelsPerCanvasPixel, captureOrigin);
        if (view.LastCapturePose != capturePose) {
            RenderingServer.CanvasItemSetTransform(view.CaptureParent, capturePose);
            view.LastCapturePose = capturePose;
        }
        if (view.LastCaptureTint != inheritedTint) {
            RenderingServer.CanvasItemSetModulate(view.CaptureParent, inheritedTint);
            view.LastCaptureTint = inheritedTint;
        }
        if (!view.CanvasRouted) {
            BindBody(view.Body, view.CaptureParent);
            BindBody(view.AlternateBody, view.CaptureParent);
        }
        // Immunity can start mid-battle. Both shield halves need the body's canvas for Z sorting.
        if (!view.CanvasRouted || view.Shield != character.DamageImmuneShield) {
            view.Shield = character.DamageImmuneShield;
            BindBody(view.Shield, view.CaptureParent);
        }
        view.CanvasRouted = true;
        float opacity = inheritedTint.A * Mathf.Max(BodyAlpha(view.Body), BodyAlpha(view.AlternateBody));
        bool visible = opacity > 0.005f;
        if (view.LastVisible != visible) {
            view.Portrait.Visible = visible;
            view.Contact.Visible = visible;
            view.Capture.RenderTargetUpdateMode = visible
                ? SubViewport.UpdateMode.WhenParentVisible : SubViewport.UpdateMode.Disabled;
            view.LastVisible = visible;
        }
        if (view.LastOpacity != opacity) {
            view.ContactMaterial.SetShaderParameter("strength", opacity);
            view.LastOpacity = opacity;
        }
        if (hasShadow) {
            if (shadow.Visible) {
                view.FlatShadowWasVisible = true;
                shadow.Hide();
            }
            float wallHeight = shadow.Size.Y * pose.Y.Length() * shadow.WallHeight
                * worldPerPixel * toViewport.Y;
            UpdateIndicator(view, shadow, contactPose.Origin, spread, wallHeight, opacity,
                visible, cardSelected, delta);
        } else {
            view.Wall.Hide();
        }
    }

    private static void UpdateIndicator(ActorView view, CharacterShadow shadow, Vector3 origin,
        float spread, float wallHeight, float opacity, bool visible, bool cardSelected, float delta) {
        float duration = shadow.HoverTweenDuration;
        if (cardSelected)
            view.SelectionAmount = Mathf.Max(view.SelectionAmount, shadow.HoverAmount);
        view.SelectionAmount = duration <= 0f ? (cardSelected ? 1f : 0f)
            : Mathf.MoveToward(view.SelectionAmount, cardSelected ? 1f : 0f, delta / duration);
        float selected = Mathf.Max(shadow.HoverAmount, view.SelectionAmount);
        if (view.LastSelected != selected) {
            view.ContactMaterial.SetShaderParameter("selected", selected);
            view.LastSelected = selected;
        }

        var arcs = new Vector4(shadow.CurrentRingPhase, shadow.RingArcLength,
            shadow.OuterRingPhase, shadow.OuterRingArcLength);
        if (view.LastArcGeometry != arcs) {
            view.ContactMaterial.SetShaderParameter("arcs", arcs);
            view.LastArcGeometry = arcs;
        }
        if (view.LastOuterScale != shadow.OuterRingScale) {
            view.ContactMaterial.SetShaderParameter("outer_scale", shadow.OuterRingScale);
            view.LastOuterScale = shadow.OuterRingScale;
        }
        var ringStyle = new Vector4(view.FlatShadowWasVisible ? shadow.RingAlpha : 0f,
            view.FlatShadowWasVisible ? shadow.OuterRingAlpha : 0f, shadow.RingThickness, shadow.RingGlowWidth);
        if (view.LastRingStyle != ringStyle) {
            view.ContactMaterial.SetShaderParameter("ring_style", ringStyle);
            view.LastRingStyle = ringStyle;
        }
        if (view.LastTint != shadow.FillColor) {
            view.ContactMaterial.SetShaderParameter("edge_tint", shadow.FillColor);
            view.LastTint = shadow.FillColor;
        }

        bool showWall = visible && view.FlatShadowWasVisible && selected > 0.003f && shadow.WallAlpha > 0f;
        if (view.Wall.Visible != showWall)
            view.Wall.Visible = showWall;
        if (!showWall)
            return;

        var wallPose = new Transform3D(new Basis(Vector3.Right * spread,
            Vector3.Up * Mathf.Max(0.001f, wallHeight), Vector3.Back * (spread * 0.72f)), origin);
        if (view.LastWallPose != wallPose) {
            view.Wall.GlobalTransform = wallPose;
            view.LastWallPose = wallPose;
        }
        view.WallMaterial.SetShaderParameter("arcs", arcs);
        view.WallMaterial.SetShaderParameter("outer_scale", shadow.OuterRingScale);
        view.WallMaterial.SetShaderParameter("screen_amount", selected * opacity);
        view.WallMaterial.SetShaderParameter("rise", selected);
        var wallStyle = new Vector4(shadow.WallAlpha, shadow.WallGlow, shadow.WallFadePower,
            shadow.WallEdgeSoftness);
        if (view.LastWallStyle != wallStyle) {
            view.WallMaterial.SetShaderParameter("wall_style", wallStyle);
            view.LastWallStyle = wallStyle;
        }
        Color wallTint = shadow.UseCharacterColorForWall ? shadow.FillColor : shadow.WallColor;
        if (view.LastWallTint != wallTint) {
            view.WallMaterial.SetShaderParameter("wall_tint", wallTint);
            view.LastWallTint = wallTint;
        }
    }

    private static void BindBody(Node2D body, Rid parent) {
        if (!IsInstanceValid(body) || !body.IsInsideTree())
            return;
        Rid item = body.GetCanvasItem();
        RenderingServer.CanvasItemSetParent(item, parent);
        RenderingServer.CanvasItemSetDrawIndex(item, body.GetIndex());
    }

    private static float BodyAlpha(Node2D body) => IsInstanceValid(body) && body.IsVisibleInTree()
        ? body.Modulate.A * body.SelfModulate.A : 0f;

    private static void RestoreBody(Node2D body) {
        if (!IsInstanceValid(body) || !body.IsInsideTree())
            return;
        if (body.GetParent() is CanvasItem owner) {
            Rid item = body.GetCanvasItem();
            RenderingServer.CanvasItemSetParent(item, owner.GetCanvasItem());
            RenderingServer.CanvasItemSetDrawIndex(item, body.GetIndex());
        }
    }

    private static void ReleaseCanvas(ActorView view) {
        view.CanvasRouted = false;
        RestoreBody(view.Body);
        RestoreBody(view.AlternateBody);
        RestoreBody(view.Shield);
        if (view.FlatShadowWasVisible && IsInstanceValid(view.FlatShadow))
            view.FlatShadow.Show();
    }

    private static void ReleaseCaptureParent(ActorView view) {
        if (IsInstanceValid(view.Owner))
            view.Owner.TreeEntered -= view.InvalidateCanvasRoute;
        ReleaseCanvas(view);
        RenderingServer.FreeRid(view.CaptureParent);
    }

    private static void Release(ActorView view) {
        ReleaseCaptureParent(view);
        view.Portrait.QueueFree();
        view.Contact.QueueFree();
        view.Wall.QueueFree();
        view.Capture.QueueFree();
    }

    public override void _ExitTree() {
        foreach (ActorView view in _actors.Values)
            ReleaseCaptureParent(view);
        _actors.Clear();
    }
}
