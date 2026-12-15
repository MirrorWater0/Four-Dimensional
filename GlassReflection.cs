using Godot;

// Shared silver reflection on the title tesseract and the exploration map.
internal static class GlassReflection {
    internal static GradientTexture1D CreateTexture() {
        // A large softbox with a narrow silver rim, reflected across the panes.
        return new GradientTexture1D {
            Width = 256,
            Gradient = new Gradient {
                Offsets = new[] { 0f, 0.30f, 0.42f, 0.49f, 0.52f, 0.536f, 0.56f, 0.71f, 1f },
                Colors = new[] {
                    new Color("4e657407"), new Color("7488950c"), new Color("a0bcc64c"),
                    new Color("bfc4d68c"), new Color("e4ddd1af"), new Color("f4f1dac5"),
                    new Color("b9ced474"), new Color("697c890e"), new Color("53677906")
                }
            }
        };
    }

    internal static Vector2 GetUv(Vector3 point, Vector3 normal, Vector3 eye) {
        Vector3 ray = (point - eye).Normalized();
        Vector3 reflected = ray - 2f * ray.Dot(normal) * normal;
        // The nearby strip light has finite width; different points on the
        // same plane see different sections of its diffuser.
        float u = 0.5f + reflected.Dot(new Vector3(-0.42f, -0.80f, 0.40f)) * 0.45f
            + point.Dot(new Vector3(0.22f, -0.19f, 0.08f));
        return new Vector2(Mathf.Clamp(u, 0f, 1f), 0.5f);
    }
}
