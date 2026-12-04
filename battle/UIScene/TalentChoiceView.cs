using System;
using Godot;

public static class TalentChoiceView {
    private static readonly PackedScene ConsoleScene = GD.Load<PackedScene>("res://battle/UIScene/Talent/TalentConsole.tscn");

    // The legacy preview host uses the same console as the live HUD and reward flow.
    public static void Populate(Control root, PlayerInfoStructure info, Action<string> purchase) {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
        var console = ConsoleScene.Instantiate<TalentConsole>();
        root.AddChild(console);
        console.PivotOffset = Vector2.Zero;
        void Fit() {
            float scale = Mathf.Min(root.Size.X / console.Size.X, root.Size.Y / console.Size.Y);
            console.Scale = Vector2.One * scale;
            console.Position = (root.Size - console.Size * scale) * 0.5f;
        }
        root.Resized += Fit;
        console.TreeExiting += () => root.Resized -= Fit;
        Fit();
        console.Bind(info, purchase, showClose: false);
    }
}
