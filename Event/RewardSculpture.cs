using Godot;

public partial class RewardSculpture : TextureRect
{
    private Node3D _mount;
    private Node3D _orbit;
    private Godot.Environment _glow;
    private bool _isRareCard;
    private bool _isCardPair;
    private float _angle;
    private float _focus;
    public bool Focused { get; set; }
    private Vector2 _tilt;
    private float _unfold = 1f;
    public Vector2 Tilt { get; set; }

    public void SetUnfold(float progress) => _unfold = progress;

    public void Build(EventOption option, RelicID? relic, Color accent)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ExpandMode = ExpandModeEnum.IgnoreSize;
        TextureFilter = TextureFilterEnum.Linear;
        if (relic is RelicID id)
        {
            StretchMode = StretchModeEnum.KeepAspectCentered;
            Texture = Relic.CreateIconTexture(this, id, OS.HasFeature("mobile") ? 512 : 768);
            return;
        }

        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shader/UI/RewardResolve.gdshader") };
        // Supersample the sculpture only. Hover scales the presentation, not the render target.
        bool mobile = OS.HasFeature("mobile");
        var studio = new SubViewport
        {
            TransparentBg = true, OwnWorld3D = true, GuiDisableInput = true,
            Size = (Vector2I)(Size * (mobile ? 1.5f : 2f)),
            Msaa3D = mobile ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
        };
        AddChild(studio);
        Texture = studio.GetTexture();
        _glow = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            GlowEnabled = true,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            GlowHdrThreshold = 1.1f,
            GlowHdrScale = 1.2f,
            GlowIntensity = .48f,
        };
        studio.AddChild(new Camera3D
        {
            Environment = _glow,
            Position = new Vector3(0, 0, 5), Projection = Camera3D.ProjectionType.Orthogonal,
            Size = option.StarterBonusOption switch
            {
                StarterBonusOption.RandomRareSkill => 3.48f,
                StarterBonusOption.TransformTwoCards => 3.36f,
                StarterBonusOption.RandomRelic => 3.62f,
                _ => 3.18f,
            }, Current = true,
        });
        string modelName = option.StarterBonusOption.ToString();
        _mount = GD.Load<PackedScene>($"res://asset/UI/RewardSculptures/{modelName}.glb").Instantiate<Node3D>();
        studio.AddChild(_mount);
        _angle = (int)option.StarterBonusOption;
        if (option.StarterBonusOption == StarterBonusOption.RandomRelic)
        {
            var silver = new ShaderMaterial { Shader = GD.Load<Shader>("res://shader/UI/RewardSilver.gdshader") };
            silver.SetShaderParameter("accent", accent);
            _mount.GetNode<MeshInstance3D>("Core").MaterialOverride = silver;
            return;
        }
        _orbit = _mount.GetNode<Node3D>("Orbit");
        _isRareCard = option.StarterBonusOption == StarterBonusOption.RandomRareSkill;
        _isCardPair = option.StarterBonusOption == StarterBonusOption.TransformTwoCards;
        var optical = new ShaderMaterial { Shader = GD.Load<Shader>("res://shader/UI/RewardCrystal.gdshader") };
        optical.SetShaderParameter("crystal_color", accent);
        optical.SetShaderParameter("phase", _angle);
        optical.SetShaderParameter("starter", true);
        var filament = (ShaderMaterial)optical.Duplicate();
        filament.SetShaderParameter("filament", true);
        var pane = (ShaderMaterial)optical.Duplicate();
        pane.SetShaderParameter("pane", true);
        pane.RenderPriority = -1;
        var inlay = (ShaderMaterial)optical.Duplicate();
        inlay.SetShaderParameter("inlay", true);
        inlay.RenderPriority = 1;
        foreach (var child in _mount.FindChildren("*", "MeshInstance3D", true, false))
        {
            var specimen = (MeshInstance3D)child;
            for (int i = 0; i < specimen.Mesh.GetSurfaceCount(); i++)
                specimen.SetSurfaceOverrideMaterial(i, specimen.Mesh.SurfaceGetMaterial(i)?.ResourceName switch
                {
                    "Projection trace" => filament,
                    "Projection pane" => pane,
                    "Projection inlay" => inlay,
                    _ => optical,
                });
        }
    }

    public override void _Process(double delta)
    {
        if (_mount == null || !IsVisibleInTree())
            return;
        _angle += (float)delta * 0.56f;
        float response = 1f - Mathf.Exp(-10f * (float)delta);
        float nextFocus = Mathf.Lerp(_focus, Focused ? 1f : 0f, response);
        if (_glow != null && !Mathf.IsEqualApprox(_focus, nextFocus))
            _glow.GlowIntensity = .48f + .34f * nextFocus;
        _focus = nextFocus;
        _tilt = _tilt.Lerp(Focused ? Tilt : Vector2.Zero, response);
        _mount.Rotation = new Vector3(0.12f * Mathf.Cos(_angle), 0.31f * Mathf.Sin(_angle), -0.045f)
            * (1f - 0.86f * _focus) + new Vector3(-.21f * _tilt.Y, .33f * _tilt.X + (1f - _unfold) * 1.16f, 0f);
        _mount.Position = Vector3.Up * (0.036f * Mathf.Sin(_angle * 1.3f));
        if (_orbit == null)
        {
            _mount.RotateZ(.17f * Mathf.Sin(_angle * .73f) + .1f * _focus);
        }
        else if (_isRareCard)
        {
            _orbit.Position = Vector3.Back * (.018f * Mathf.Sin(_angle * 1.4f));
        }
        else if (_isCardPair)
        {
            _orbit.Rotation = new Vector3(.06f * Mathf.Sin(_angle), .14f * Mathf.Cos(_angle),
                .08f * Mathf.Sin(_angle));
            _orbit.Position = new Vector3(.05f * Mathf.Cos(_angle), .07f * Mathf.Sin(_angle), 0);
        }
        else
        {
            _orbit.Rotation = new Vector3(0.23f * Mathf.Sin(_angle * 0.83f),
                -0.38f * Mathf.Sin(_angle * 1.05f), 0.16f * Mathf.Cos(_angle * 0.91f));
        }
    }
}
