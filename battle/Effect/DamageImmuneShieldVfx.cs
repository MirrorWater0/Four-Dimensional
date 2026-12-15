using Godot;

/// <summary>Three rotating shield panels drawn behind and in front of the character.</summary>
public partial class DamageImmuneShieldVfx : Node2D
{
    private const string ScenePath = "res://battle/Effect/DamageImmuneShieldVfx.tscn";
    private const float FadeInSeconds = 0.22f;
    private const float FadeOutSeconds = 0.28f;
    private const float ImpactSeconds = 0.55f;
    private static PackedScene _scene;

    [Export(PropertyHint.Range, "-3,3,0.01")]
    public float RotationSpeed { get; set; } = 0.41f;

    private Character _character;
    private ColorRect _backSurface;
    private ColorRect _frontSurface;
    private ShaderMaterial _backMaterial;
    private ShaderMaterial _frontMaterial;
    private bool _active = true;
    private float _presence;
    private float _elapsed;
    private float _impactAge = ImpactSeconds;

    private ColorRect BackSurface => _backSurface ??= GetNode<ColorRect>("Back");
    private ColorRect FrontSurface => _frontSurface ??= GetNode<ColorRect>("Front");

    public static DamageImmuneShieldVfx Spawn(Character character)
    {
        if (!GodotObject.IsInstanceValid(character) || !character.IsInsideTree())
            return null;

        _scene ??= GD.Load<PackedScene>(ScenePath);
        var effect = _scene?.Instantiate<DamageImmuneShieldVfx>();
        if (effect == null)
            return null;

        effect._character = character;
        character.AddChild(effect);
        return effect;
    }

    public override void _Ready()
    {
        // Both materials are local to this scene instance.
        _backMaterial = (ShaderMaterial)BackSurface.Material;
        _frontMaterial = (ShaderMaterial)FrontSurface.Material;
        RefreshBounds();
        ApplyShaderState();
    }

    public void SetActive(bool active, bool immediate = false)
    {
        _active = active;
        if (immediate)
        {
            _presence = active ? 1f : 0f;
            _impactAge = ImpactSeconds;
            Visible = active;
            ApplyShaderState();
            SetProcess(active);
            return;
        }

        if (active || _presence > 0f || _impactAge < ImpactSeconds)
        {
            Visible = true;
            SetProcess(true);
        }
    }

    public void PlayImpact(Character attacker = null)
    {
        RefreshBounds();
        Vector2 direction = new(_character?.IsPlayer == false ? -1f : 1f, 0f);
        if (GodotObject.IsInstanceValid(attacker) && attacker.IsInsideTree())
        {
            Vector2 localSource = GetGlobalTransformWithCanvas().AffineInverse()
                * attacker.GetVisualCenterGlobalPosition();
            if (localSource.LengthSquared() > 0.001f)
                direction = localSource.Normalized();
        }

        _backMaterial.SetShaderParameter("impact_direction", direction);
        _frontMaterial.SetShaderParameter("impact_direction", direction);
        _impactAge = 0f;
        _presence = Mathf.Max(_presence, 0.75f);
        Visible = true;
        ApplyShaderState();
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        float step = (float)delta;
        _elapsed += step;
        _impactAge = Mathf.Min(_impactAge + step, ImpactSeconds);

        // Keep the final consumed layer visible long enough to read the impact.
        float target = _active || _impactAge < 0.12f ? 1f : 0f;
        float fadeSeconds = target > _presence ? FadeInSeconds : FadeOutSeconds;
        _presence = Mathf.MoveToward(_presence, target, step / fadeSeconds);
        RefreshBounds();
        ApplyShaderState();
        if (!_active && _presence <= 0f)
        {
            _impactAge = ImpactSeconds;
            Visible = false;
            SetProcess(false);
        }
    }

    private void RefreshBounds()
    {
        if (!GodotObject.IsInstanceValid(_character))
            return;

        Control frame = _character.GetNodeOrNull<Control>("Hoverframe");
        if (frame == null || frame.Size.X <= 0f || frame.Size.Y <= 0f)
            return;

        // Follow the targeting bounds, independent of sprite squash, recoil, or Spine scale.
        Transform2D transform = frame.GetTransform() * new Transform2D(0f, frame.Size * 0.5f);
        if (!Transform.IsEqualApprox(transform))
            Transform = transform;
        Vector2 size = frame.Size + new Vector2(100f, 0f);
        if (BackSurface.Size.IsEqualApprox(size))
            return;

        BackSurface.Position = -size * 0.5f;
        BackSurface.Size = size;
        FrontSurface.Position = BackSurface.Position;
        FrontSurface.Size = size;
        _backMaterial.SetShaderParameter("canvas_size", size);
        _frontMaterial.SetShaderParameter("canvas_size", size);
    }

    private void ApplyShaderState()
    {
        if (_frontMaterial == null || _backMaterial == null)
            return;

        float phase = _elapsed * RotationSpeed;
        _backMaterial.SetShaderParameter("phase", phase);
        _frontMaterial.SetShaderParameter("phase", phase);
        _backMaterial.SetShaderParameter("presence", _presence);
        _frontMaterial.SetShaderParameter("presence", _presence);
        float impactProgress = _impactAge / ImpactSeconds;
        _backMaterial.SetShaderParameter("impact_progress", impactProgress);
        _frontMaterial.SetShaderParameter("impact_progress", impactProgress);
    }
}
