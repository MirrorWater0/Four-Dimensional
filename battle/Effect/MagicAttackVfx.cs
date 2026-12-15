using Godot;

public static class MagicAttackVfx {
    // Keep cosmetic variation independent of the battle's random sequence.
    private static readonly System.Random VisualRandom = new();

    public static void Spawn(PackedScene scene, Node2D parent, Vector2 center, float targetHeight,
        int hitIndex, int hitCount) {
        // A short strike clears the center before the next hit. Only the finisher gets the full bloom.
        bool finisher = hitIndex + 1 >= hitCount;
        if (!finisher)
            center += Vector2.Right.Rotated(hitIndex * 2.40f) * (targetHeight * 0.095f);

        var burst = scene.Instantiate<ColorRect>();
        burst.Size = Vector2.One * targetHeight * (finisher ? 1.60f : 1.12f);
        burst.PivotOffset = burst.Size * 0.5f;
        burst.Position = center - burst.PivotOffset;
        burst.Rotation = VisualRandom.NextSingle() * Mathf.Tau;
        var material = (ShaderMaterial)burst.Material;
        material.SetShaderParameter("variation", VisualRandom.NextSingle() * 64f);
        material.SetShaderParameter("progress", 0f);
        parent.AddChild(burst);
        var tween = burst.CreateTween();
        tween.TweenProperty(material, "shader_parameter/progress", 1f, finisher ? 0.32 : 0.17);
        tween.TweenCallback(Callable.From(burst.QueueFree));
    }
}
