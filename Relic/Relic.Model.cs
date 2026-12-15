using Godot;

public partial class Relic {
    // Render the 64 px dock at 2x, below RelicModel's 160 px thin-line threshold.
    private const int SmallIconPixels = 128;
    private static ShaderMaterial _smallIconResolve;

    // The texture and its render target have the same lifetime, including in the encyclopedia.
    public static Texture2D CreateIconTexture(Control owner, RelicID id, int pixels = 96) {
        string scenePath = $"res://asset/UI/RelicModels/{id}.glb";
        if (ResourceLoader.Exists(scenePath) && GD.Load<PackedScene>(scenePath) is { } scene) {
            var model = scene.Instantiate<Node3D>();
            var surface = model as MeshInstance3D ?? model.GetChildOrNull<MeshInstance3D>(0);
            if (surface != null) {
                var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shader/UI/RelicModel.gdshader") };
                material.SetShaderParameter("phase", (int)id * 1.3f);
                material.SetShaderParameter("form", id switch {
                    RelicID.WeakeningEye => 0,
                    RelicID.VitalityCapsule => 1,
                    RelicID.FusionCore => 2,
                    RelicID.MatrixShield => 3,
                    RelicID.IonizedVoice => 4,
                    _ => 5,
                });
                surface.MaterialOverride = material;
                surface.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                var studio = new SubViewport {
                    TransparentBg = true, OwnWorld3D = true, GuiDisableInput = true,
                    Size = new Vector2I(pixels, pixels),
                    Msaa3D = pixels <= SmallIconPixels ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Msaa2X,
                    RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
                };
                if (owner is TextureRect art) {
                    art.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
                    if (pixels <= SmallIconPixels)
                        art.Material = _smallIconResolve ??= new ShaderMaterial {
                            Shader = GD.Load<Shader>("res://shader/UI/RelicIconResolve.gdshader"),
                        };
                }
                owner.AddChild(studio);
                studio.AddChild(new Camera3D {
                    Position = new Vector3(0, 0, 5), Fov = 48f, Current = true,
                });
                studio.AddChild(model);
                return studio.GetTexture();
            }
            model.Free();
        }
        string path = GetIconTexturePath(id);
        return string.IsNullOrWhiteSpace(path) ? null : GD.Load<Texture2D>(path);
    }
}
