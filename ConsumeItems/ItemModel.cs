using Godot;
using System.Collections.Generic;

// Each device is a single faceted mesh, shared across HUD, shop and encyclopedia.
internal sealed class ItemModel {
    private enum Finish { Enamel, Crystal, Silver, Onyx, Light }
    private static readonly Dictionary<ItemID, ArrayMesh> Meshes = new();
    private static readonly Shader Facets = GD.Load<Shader>("res://shader/UI/ItemModel.gdshader");
    private static readonly ShaderMaterial Resolve = new() {
        Shader = GD.Load<Shader>("res://shader/UI/RelicIconResolve.gdshader"),
    };

    private static Color Tint(ItemID id) => new(id switch {
        ItemID.Health => "47f5bd",
        ItemID.Guard => "4aafff",
        ItemID.Fury => "ff4166",
        ItemID.Haste => "65eafc",
        ItemID.Vitality => "92ee6a",
        ItemID.Explosion => "ff752e",
        ItemID.ElectromagneticInterference => "c884ff",
        ItemID.SpaceOscillation => "ff81de",
        ItemID.StreamingTransmission => "49deda",
        ItemID.Battery => "ffcb35",
        _ => "ffffff",
    });

    internal static Texture2D CreateTexture(Control owner, ItemID id, int pixels = 128) {
        if (!Meshes.TryGetValue(id, out var mesh)) {
            using var surface = new SurfaceTool();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            new ItemModel(surface).Build(id);
            Meshes[id] = mesh = surface.Commit();
        }
        var studio = new SubViewport {
            Size = new Vector2I(pixels, pixels), OwnWorld3D = true, TransparentBg = true,
            GuiDisableInput = true, Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
        };
        owner.AddChild(studio);
        studio.AddChild(new Camera3D {
            Position = new Vector3(0, 0, 5), Projection = Camera3D.ProjectionType.Orthogonal,
            Size = 4.20f, Current = true,
        });
        var material = new ShaderMaterial { Shader = Facets };
        material.SetShaderParameter("tint", Tint(id));
        material.SetShaderParameter("phase", (int)id * 1.7f);
        studio.AddChild(new MeshInstance3D {
            Mesh = mesh, MaterialOverride = material, Rotation = new Vector3(0, 0, Roll(id)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        if (owner is TextureRect art) {
            art.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
            art.Material = Resolve;
        }
        return studio.GetTexture();
    }

    // Give each device a fixed spin axis in screen space.
    private static float Roll(ItemID id) => id switch {
        ItemID.Health => .16f,
        ItemID.Guard => -.10f,
        ItemID.Fury => -.48f,
        ItemID.Haste => .12f,
        ItemID.Vitality => -.09f,
        ItemID.Explosion => .20f,
        ItemID.ElectromagneticInterference => -.29f,
        ItemID.SpaceOscillation => .38f,
        ItemID.StreamingTransmission => .24f,
        ItemID.Battery => -.31f,
        _ => 0f,
    };

    // Bake component transforms into the shared mesh; no extra nodes or draw calls.
    private Transform3D _frame = Transform3D.Identity;
    private readonly SurfaceTool _surface;
    private ItemModel(SurfaceTool surface) => _surface = surface;

    private void Triangle(Vector3 a, Vector3 b, Vector3 c, Finish finish) {
        a = _frame * a;
        b = _frame * b;
        c = _frame * c;
        Vector3 n = (b - a).Cross(c - a).Normalized();
        _surface.SetNormal(n);
        _surface.SetUV(new Vector2((int)finish, 0));
        _surface.AddVertex(a);
        _surface.AddVertex(b);
        _surface.AddVertex(c);
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Finish finish) {
        Triangle(a, b, c, finish);
        Triangle(a, c, d, finish);
    }

    // Convex plate with a recessed side wall, bright chamfer and cut crown.
    private void Plate(Finish finish, float z, float depth, float crown, params Vector2[] points) {
        Vector2 center = Vector2.Zero;
        float area = 0;
        for (int i = 0; i < points.Length; i++) {
            center += points[i];
            area += points[i].Cross(points[(i + 1) % points.Length]);
        }
        center /= points.Length;
        if (area < 0) System.Array.Reverse(points);
        float lip = Mathf.Min(.085f, depth * .45f);
        var peak = new Vector3(center.X, center.Y, z + crown);
        for (int i = 0; i < points.Length; i++) {
            var p = points[i];
            var q = points[(i + 1) % points.Length];
            var a = new Vector3(p.X, p.Y, z - lip);
            var b = new Vector3(q.X, q.Y, z - lip);
            var c = b.Lerp(peak, .105f) with { Z = z };
            var d = a.Lerp(peak, .105f) with { Z = z };
            Quad(a with { Z = z - depth }, b with { Z = z - depth }, b, a,
                finish == Finish.Silver ? Finish.Onyx : finish);
            Quad(a, b, c, d, finish == Finish.Enamel ? Finish.Crystal : finish);
            Triangle(d, c, peak, finish);
            Triangle(b with { Z = z - depth }, a with { Z = z - depth }, peak with { Z = z - depth }, finish);
        }
    }

    private void Gem(float x, float y, float w, float h, float z, Finish finish = Finish.Crystal) =>
        Plate(finish, z, .25f, .22f, new(x, y + h), new(x + w, y), new(x, y - h), new(x - w, y));

    private void Bar(Vector2 a, Vector2 b, float width, float z, Finish finish) {
        Vector2 side = (b - a).Orthogonal().Normalized() * (width * .5f);
        Plate(finish, z, width * .6f, 0, a - side, b - side, b + side, a + side);
    }

    // Turn a profile around the vertical axis with broad, readable facets.
    private void Band(float y0, float r0, float y1, float r1, Finish finish) {
        const int sides = 12;
        for (int i = 0; i < sides; i++) {
            float a = (i - .5f) * Mathf.Tau / sides, b = (i + .5f) * Mathf.Tau / sides;
            Vector3 left = new(Mathf.Sin(a), 0, Mathf.Cos(a));
            Vector3 right = new(Mathf.Sin(b), 0, Mathf.Cos(b));
            Quad(left * r0 + Vector3.Up * y0, right * r0 + Vector3.Up * y0,
                right * r1 + Vector3.Up * y1, left * r1 + Vector3.Up * y1, finish);
        }
    }

    private void Collar(float y, float radius, float height, Finish finish) {
        Band(y, radius * .85f, y + height * .22f, radius, finish);
        Band(y + height * .22f, radius, y + height * .78f, radius, finish);
        Band(y + height * .78f, radius, y + height, radius * .85f, finish);
        Band(y + height, radius * .85f, y + height, .001f, finish);
    }

    private void Disc(float z, float radius, float depth, float crown, Finish finish) {
        var points = new Vector2[12];
        for (int i = 0; i < points.Length; i++)
            points[i] = Vector2.FromAngle(i * Mathf.Tau / points.Length) * radius;
        Plate(finish, z, depth, crown, points);
    }

    // A solid annular rail. The bevels, inner wall and end caps remain visible edge-on.
    private void Rail(float z, float radius, float width, float depth, Finish finish,
        float start = 0f, float sweep = Mathf.Tau) {
        int steps = Mathf.CeilToInt(24 * sweep / Mathf.Tau);
        float r = width * .5f, h = depth * .5f;
        Vector2[] profile = [new(r, -h), new(r, .48f*h), new(.61f*r, h),
            new(-.61f*r, h), new(-r, .48f*h), new(-r, -h)];
        Vector3 Point(int step, int k) {
            Vector2 xy = Vector2.FromAngle(start + sweep * step / steps) * (radius + profile[k].X);
            return new(xy.X, xy.Y, z + profile[k].Y);
        }
        for (int k = 0; k < profile.Length; k++) {
            int next = (k + 1) % profile.Length;
            Finish face = k == 4 && finish == Finish.Silver ? Finish.Onyx : finish;
            for (int i = 0; i < steps; i++)
                Quad(Point(i,k), Point(i+1,k), Point(i+1,next), Point(i,next), face);
            if (sweep < Mathf.Tau && k > 0 && next > 0) {
                Triangle(Point(0,0), Point(0,k), Point(0,next), finish);
                Triangle(Point(steps,0), Point(steps,next), Point(steps,k), finish);
            }
        }
    }

    private void Build(ItemID id) {
        // The rear is visible for half a turn. Keep the identifying marks legible there too.
        _frame = new(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero);
        BuildRearDetails(id);
        _frame = Transform3D.Identity;
        const Finish metal = Finish.Silver, dark = Finish.Onyx, lit = Finish.Light;
        const Finish body = Finish.Enamel, jewel = Finish.Crystal;
        switch (id) {
            case ItemID.Health:
                Collar(-1.48f, .96f, .32f, dark);
                Collar(-1.34f, 1.04f, .15f, metal);
                Band(-1.19f, .94f, -.74f, 1.19f, jewel);
                Band(-.74f, 1.19f, .46f, 1.19f, body);
                Band(.46f, 1.19f, .92f, .69f, jewel);
                Collar(.83f, .82f, .32f, dark);
                Collar(1.11f, .69f, .22f, jewel);
                Collar(1.29f, .8f, .34f, metal);
                Collar(1.61f, .49f, .09f, dark);
                Collar(1.69f, .34f, .06f, jewel);
                for (int s = -1; s <= 1; s += 2) {
                    _frame = new(new Basis(Vector3.Up, s * 1.08f), Vector3.Zero);
                    Plate(metal, 1.25f, .41f, .02f, new(-.30f, -.86f), new(-.30f, .42f),
                        new(0, .78f), new(.30f, .42f), new(.30f, -.86f));
                    Bar(new(0, -.55f), new(0, .31f), .18f, 1.32f, dark);
                    Bar(new(0, -.44f), new(0, .04f), .10f, 1.34f, jewel);
                }
                _frame = new(Basis.Identity, new(0, -.11f, 0));
                Disc(1.17f, .85f, .34f, .04f, dark);
                Rail(1.19f, .78f, .095f, .14f, jewel);
                Bar(new(0, -.59f), new(0, .59f), .38f, 1.28f, lit);
                Bar(new(-.59f, 0), new(.59f, 0), .38f, 1.29f, lit);
                break;
            case ItemID.Guard:
                Plate(dark, .05f, .64f, .36f, new(0, 1.53f), new(1.42f, 1.02f), new(1.26f, -.58f),
                    new(0, -1.78f), new(-1.26f, -.58f), new(-1.42f, 1.02f));
                for (int s = -1; s <= 1; s += 2) {
                    _frame = new(new Basis(Vector3.Up, s * .37f), new(-.16f*s, 0, 0));
                    Plate(metal, .46f, .46f, .09f, new(.05f*s, 1.68f), new(1.67f*s, 1.11f),
                        new(1.49f*s, -.53f), new(1.11f*s, -.15f), new(.05f*s, 1.12f));
                    Plate(body, .51f, .42f, .15f, new(.04f*s, 1.16f), new(1.29f*s, .74f),
                        new(1.17f*s, -.44f), new(.04f*s, -1.57f));
                    Bar(new(.12f*s, -1.54f), new(1.28f*s, -.45f), .17f, .59f, jewel);
                    Bar(new(.36f*s, 1.34f), new(1.34f*s, .98f), .105f, .59f, dark);
                }
                _frame = new(Basis.Identity, new(0, .09f, 0));
                Disc(.70f, .79f, .49f, .07f, dark);
                Rail(.73f, .69f, .12f, .16f, jewel);
                Gem(0, 0, .48f, .99f, .84f);
                Gem(0, 0, .19f, .46f, 1.06f, lit);
                break;
            case ItemID.Fury:
                Collar(-1.73f, .39f, .38f, dark);
                Collar(-1.45f, .71f, .32f, metal);
                Collar(-1.16f, .64f, .18f, dark);
                Band(-1, .55f, .93f, .55f, jewel);
                Collar(.83f, .72f, .33f, dark);
                Collar(1.13f, .78f, .25f, metal);
                Collar(1.33f, .57f, .32f, jewel);
                Collar(1.64f, .38f, .08f, lit);
                for (int s = -1; s <= 1; s += 2) {
                    Bar(new(.56f*s, -1.12f), new(.56f*s, 1.04f), .26f, .32f, dark);
                    Bar(new(.56f*s, -.86f), new(.56f*s, .68f), .14f, .36f, metal);
                    Bar(new(.46f*s, -.21f), new(0, .19f), .22f, .62f, lit);
                    Bar(new(.46f*s, .27f), new(0, .67f), .22f, .63f, lit);
                }
                Collar(-.84f, .59f, .09f, body);
                Collar(-.63f, .59f, .09f, body);
                break;
            case ItemID.Haste:
                for (int s = -1; s <= 1; s += 2) {
                    _frame = new(new Basis(Vector3.Up, s * .37f), new(-.05f*s, 0, 0));
                    for (int i = 0; i < 3; i++) {
                        float tip = (2.02f - .29f*i) * s, y = 1.37f - .69f*i, z = .02f + .24f*i;
                        Plate(i == 0 ? metal : body, z, .44f, .14f, new(.18f*s, y-.84f),
                            new(tip, y), new(tip-.46f*s, y-.71f), new(.23f*s, y-1.28f));
                        Bar(new(.38f*s, y-1.12f), new(tip-.42f*s, y-.56f), .14f, z+.13f, jewel);
                    }
                }
                _frame = Transform3D.Identity;
                Gem(0, -.27f, .57f, 1.33f, .51f, dark);
                Gem(0, -.15f, .39f, 1.16f, .78f);
                Gem(0, -.03f, .15f, .58f, 1.02f, lit);
                break;
            case ItemID.Vitality:
                Collar(.67f, .71f, .47f, dark);
                Collar(1.11f, .66f, .13f, jewel);
                Plate(dark, .38f, .98f, .19f, new(-1.24f, .92f), new(1.24f, .92f),
                    new(.73f, -1.39f), new(0, -1.61f), new(-.73f, -1.39f));
                for (int s = -1; s <= 1; s += 2) {
                    _frame = new(new Basis(Vector3.Up, s * .34f), new(-.22f*s, 0, 0));
                    Plate(metal, .63f, 1.04f, .16f, new(.78f*s, 1.36f), new(1.59f*s, 1.16f),
                        new(1.9f*s, .24f), new(1.32f*s, .08f), new(.65f*s, .83f));
                    Bar(new(1.18f*s, .88f), new(1.61f*s, .49f), .14f, .8f, dark);
                    Plate(body, .77f, .68f, .21f, new(.08f*s, .53f), new(.9f*s, 1.05f),
                        new(1.43f*s, .21f), new(1.03f*s, -.49f), new(.08f*s, -.73f));
                    for (int i = 0; i < 2; i++) {
                        float y = -.66f - .38f*i;
                        Bar(new(.07f*s, y-.32f), new((.97f-.09f*i)*s, y), .24f, .69f-.09f*i, i == 0 ? jewel : metal);
                    }
                }
                _frame = Transform3D.Identity;
                Gem(0, .04f, .46f, .73f, .97f, dark);
                Gem(0, .04f, .25f, .50f, 1.19f, lit);
                break;
            case ItemID.Explosion:
                Disc(.14f, 1.17f, .82f, .25f, body);
                for (int i = 0; i < 6; i++) {
                    _frame = new(new Basis(Vector3.Back, i * Mathf.Tau / 6), Vector3.Zero);
                    Plate(i % 2 == 0 ? jewel : body, -.09f, .51f, .35f,
                        new(-.45f, .93f), new(0, i%2 == 0 ? 1.92f : 1.68f), new(.45f, .93f));
                    Rail(.36f, 1.06f, .39f, .76f, dark, .08f, .88f);
                    Rail(.75f, 1.06f, .14f, .10f, metal, .16f, .72f);
                }
                _frame = Transform3D.Identity;
                Disc(.63f, .88f, .53f, .36f, jewel);
                Gem(0, 0, .49f, .66f, 1, lit);
                break;
            case ItemID.ElectromagneticInterference:
                for (int i = 0; i < 2; i++) {
                    float a = i * Mathf.Pi;
                    Rail(-.19f, 1.58f, .31f, .52f, metal, a-.93f, 1.86f);
                    Rail(.08f, 1.58f, .15f, .08f, body, a-.71f, 1.42f);
                    Rail(.06f, 1.12f, .20f, .28f, jewel, a-.79f, 1.58f);
                }
                Band(-1.51f, .10f, 0, .67f, body);
                Band(0, .67f, 1.51f, .10f, jewel);
                Collar(-1.24f, .43f, .22f, metal);
                Collar(1.02f, .43f, .22f, metal);
                _frame = new(new Basis(Vector3.Right, Mathf.Pi/2), Vector3.Zero);
                for (int i = -1; i <= 1; i++)
                    Rail(i*.38f, .81f - .10f*Mathf.Abs(i), .14f, .16f, i == 0 ? lit : jewel);
                break;
            case ItemID.SpaceOscillation:
                Band(-1.72f, .01f, -.18f, .89f, body);
                Band(-.18f, .89f, .18f, .89f, dark);
                Band(.18f, .89f, 1.72f, .01f, jewel);
                // A luminous spine follows the crystal faces instead of floating above them.
                Vector3 left = new(-.36f, 0, .86f), right = new(.36f, 0, .86f);
                Vector3 ridge = new(0, 0, 1.02f);
                for (int s = -1; s <= 1; s += 2) {
                    Vector3 tip = new(0, 1.11f*s, .41f);
                    Triangle(left, ridge, tip, lit);
                    Triangle(ridge, right, tip, lit);
                }
                _frame = new(new Basis(Vector3.Right, 1.62f), Vector3.Zero);
                Rail(0, 1.65f, .32f, .22f, metal);
                Rail(0, 1.39f, .09f, .06f, jewel);
                for (int s = -1; s <= 1; s += 2) {
                    _frame = new(Basis.Identity, new(s*1.61f, 0, 0));
                    Disc(.18f, .28f, .47f, .06f, dark);
                    Gem(0, 0, .21f, .37f, .29f);
                }
                break;
            case ItemID.StreamingTransmission:
                for (int i = 0; i < 3; i++) {
                    _frame = new(new Basis(Vector3.Up, 1.4f), new(.86f*i-.86f, 0, 0));
                    float r = 1.34f - i*.19f;
                    Rail(0, r, .29f, .41f, i == 0 ? metal : dark);
                    Rail(.21f, r, .17f, .12f, jewel);
                    Rail(-.14f, r+.14f, .06f, .10f, body);
                }
                _frame = Transform3D.Identity;
                Bar(new(-1.89f, 0), new(1.27f, 0), .29f, .12f, lit);
                for (int s = -1; s <= 1; s += 2) {
                    Bar(new(-1.63f, .55f*s), new(-.32f, .55f*s), .13f, .13f, jewel);
                    Plate(jewel, .36f, .66f, .14f, new(.96f, .82f*s), new(1.93f, 0), new(1.32f, 0), new(.88f, .43f*s));
                }
                break;
            case ItemID.Battery:
                Collar(-1.62f, 1.01f, .33f, dark);
                Collar(-1.39f, 1.06f, .19f, metal);
                Band(-1.23f, .89f, 1.06f, .89f, jewel);
                Collar(.95f, 1.08f, .33f, dark);
                Collar(1.23f, 1.01f, .19f, metal);
                Collar(1.38f, .75f, .12f, dark);
                Collar(1.48f, .54f, .23f, jewel);
                Collar(1.69f, .34f, .05f, lit);
                for (int i = 0; i < 4; i++) {
                    _frame = new(new Basis(Vector3.Up, i * Mathf.Pi/2), Vector3.Zero);
                    Plate(dark, .94f, .37f, .02f, new(-.58f, -.83f), new(-.58f, .72f),
                        new(-.35f, .98f), new(.58f, .98f), new(.58f, -.60f), new(.35f, -.83f));
                    Bar(new(.48f, -.47f), new(.48f, .83f), .095f, .99f, metal);
                    if (i != 0) {
                        for (int k = 0; k < 3; k++)
                            Bar(new(-.31f, k*.39f-.31f), new(.19f, k*.39f-.31f), .22f, .99f, jewel);
                    }
                }
                _frame = Transform3D.Identity;
                Plate(jewel, 1.04f, .14f, .05f, new(-.5f, -.10f), new(.08f, .79f), new(.35f, .79f), new(.03f, -.10f));
                Plate(jewel, 1.05f, .14f, .04f, new(.38f, .16f), new(-.25f, -.69f), new(-.12f, .16f));
                break;
        }
    }

    private void BuildRearDetails(ItemID id) {
        switch (id) {
            case ItemID.Health:
                _frame = _frame.Translated(new(0, -.11f, 0));
                Disc(1.17f, .77f, .31f, .03f, Finish.Onyx);
                Bar(new(0, -.54f), new(0, .54f), .34f, 1.24f, Finish.Light);
                Bar(new(-.54f, 0), new(.54f, 0), .34f, 1.25f, Finish.Light);
                break;
            case ItemID.Guard:
                Rail(.62f, .82f, .15f, .18f, Finish.Silver);
                Gem(0, 0, .52f, 1.01f, .70f);
                Gem(0, 0, .20f, .49f, .93f, Finish.Light);
                break;
            case ItemID.Fury:
                for (int s = -1; s <= 1; s += 2) {
                    Bar(new(.46f*s, -.21f), new(0, .19f), .22f, .62f, Finish.Light);
                    Bar(new(.46f*s, .27f), new(0, .67f), .22f, .63f, Finish.Light);
                }
                break;
            case ItemID.Haste:
                Gem(0, -.27f, .43f, 1.20f, .22f);
                Gem(0, -.14f, .16f, .60f, .45f, Finish.Light);
                break;
            case ItemID.Vitality:
                for (int s = -1; s <= 1; s += 2) {
                    Bar(new(.79f*s, .71f), new(.34f*s, -.84f), .26f, .68f, Finish.Enamel);
                    Bar(new(.08f*s, -.99f), new(.58f*s, -.71f), .15f, .71f, Finish.Crystal);
                }
                Gem(0, .07f, .34f, .64f, .72f);
                break;
            case ItemID.Explosion:
                Rail(.71f, .91f, .28f, .23f, Finish.Onyx);
                Disc(.74f, .74f, .18f, .19f, Finish.Crystal);
                Gem(0, 0, .34f, .49f, .95f, Finish.Light);
                break;
        }
    }
}
