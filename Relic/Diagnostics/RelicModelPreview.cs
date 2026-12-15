using System;
using Godot;

public partial class RelicModelPreview : Control {
    public override void _Ready() {
        var background = new ColorRect { Color = new Color("0d121e") };
        AddChild(background);
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var grid = new GridContainer { Columns = 7 };
        grid.AddThemeConstantOverride("h_separation", 0);
        grid.AddThemeConstantOverride("v_separation", 0);
        AddChild(grid);
        grid.Position = new Vector2(36, 12);
        foreach (var id in Enum.GetValues<RelicID>()) {
            if (id == RelicID.curse) continue;
            var tile = new Control { Name = id.ToString(), CustomMinimumSize = new Vector2(264, 264) };
            grid.AddChild(tile);
            var large = new TextureRect {
                Position = new Vector2(26, 0), Size = new Vector2(212, 212),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            };
            tile.AddChild(large);
            large.Texture = Relic.CreateIconTexture(large, id, 384);
            var label = new Label {
                Text = Relic.GetRelicName(id), HorizontalAlignment = HorizontalAlignment.Center,
                Position = new Vector2(0, 211), Size = new Vector2(264, 34),
            };
            label.AddThemeFontSizeOverride("font_size", 22);
            tile.AddChild(label);
        }
    }
}
