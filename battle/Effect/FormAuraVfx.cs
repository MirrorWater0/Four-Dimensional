using Godot;

/// <summary>A single back layer for each active form, independent of hit effects and the shield.</summary>
public partial class FormAuraVfx : ColorRect {
    internal enum Style { Demon, Sanctuary, Shadow, Void, Echo }

    private static readonly StringName Animation = "animation";
    private ShaderMaterial _shader;
    private float _elapsed;
    private float _pulse = 1f;

    internal static FormAuraVfx Spawn(Character owner, Style style) {
        var shader = new ShaderMaterial { Shader = GD.Load<Shader>("res://shader/Effect/FormAura.gdshader") };
        shader.SetShaderParameter("form", (int)style);
        // Use the unscaled targeting bounds: hover and target-lock tweens shouldn't shake the aura.
        var frame = owner.GetNodeOrNull<Control>("Hoverframe");
        var bounds = frame?.GetRect() ?? new Rect2(-100, -200, 200, 400);
        var size = Vector2.One * bounds.Size.Y * 1.28f;
        var aura = new FormAuraVfx {
            Name = $"{style}Aura",
            Position = bounds.GetCenter() - size * 0.5f,
            Size = size,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = -1,
            Material = shader,
            _shader = shader,
        };
        owner.AddChild(aura);
        return aura;
    }

    internal void Pulse() => _pulse = 1f;

    public override void _Process(double delta) {
        _elapsed += (float)delta;
        _pulse = Mathf.MoveToward(_pulse, 0f, (float)delta * 2.6f);
        _shader.SetShaderParameter(Animation, new Vector2(_elapsed, _pulse * _pulse));
    }
}
