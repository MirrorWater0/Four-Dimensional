using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Run this scene standalone. Input is scoped to the test viewport, not the desktop.
public partial class StarMapSmoke : Node {
    private static void Check(bool ok, string message) {
        if (!ok) throw new InvalidOperationException(message);
    }

    private async Task Frames(int count) {
        while (count-- > 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private void Mouse(Vector2 p, MouseButton button, bool down) => GetViewport().PushInput(
        new InputEventMouseButton { Position = p, GlobalPosition = p, Pressed = down, ButtonIndex = button }, true);

    private void Move(Vector2 p, Vector2 delta = default) => GetViewport().PushInput(
        new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = delta,
            ButtonMask = delta == Vector2.Zero ? 0 : MouseButtonMask.Left }, true);

    private void CheckLabelOrbit(Vector2 cursor, LevelNode[] nodes) {
        var targets = nodes.Where(n => n.State == LevelNode.LevelState.Unlocked)
            .Select(n => (Node: n, Label: n.GetNode<Label>("EncounterType"))).ToArray();
        static float Opacity(LevelNode node, Label label) => label.Visible ? node.Modulate.A * label.SelfModulate.A : 0f;
        const int steps = 180;
        foreach (var axis in new[] { Vector2.Right, Vector2.Down }) {
            var previous = targets.Select(t => (Scale: t.Node.Scale.X, Alpha: Opacity(t.Node, t.Label))).ToArray();
            for (int step = 0; step < steps; step++) {
                Move(cursor, axis * (Mathf.Tau / steps / .0045f));
                for (int i = 0; i < targets.Length; i++) {
                    var (node, label) = targets[i];
                    float scale = node.Scale.X, alpha = Opacity(node, label);
                    Check(node.Color.A == 1f, "Crossing vertices hid a glyph");
                    // At fixed zoom, larger icons are closer. A passing vertex must not dim their names.
                    Check(scale <= previous[i].Scale || alpha >= previous[i].Alpha - .001f,
                        $"Slot {node.SelfCoordinate.X} moved forward but dimmed: {previous[i].Alpha:F3} -> {alpha:F3} at step {step}");
                    previous[i] = (scale, alpha);
                }
            }
        }
    }

    private static void CheckSymmetry(LevelNode[] nodes, Vector2 center, float spacing = 0f) {
        var chart = (StarMapController)nodes[0].GetParent();
        var points = Enumerable.Range(0, StarMapGeometry.VertexCount).Select(i => chart.VertexPosition(i) - center).ToArray();
        bool Mirrors(Vector2 axis) => points.All(a => points.Any(b => (a * axis).DistanceTo(b) < .1f));
        Check(Mirrors(new Vector2(-1, 1)) || Mirrors(new Vector2(1, -1)), "View did not settle on a symmetry plane");
        if (spacing == 0) return;
        for (int i = 0; i < nodes.Length; i++)
            for (int j = i + 1; j < nodes.Length; j++)
                Check(points[i].DistanceTo(points[j]) > spacing, $"Overlapping slots {i} and {j} at rest");
    }

    private async Task CheckThrow(LevelNode[] nodes, Rect2 area, Vector2 start) {
        // At unit zoom, undo the perspective projection to check for stretching during motion.
        float Strain() => nodes.Max(n => {
            float z = (n.Scale.X - .9f) / .18f;
            Vector2 p = (n.Position + n.Size * .5f - area.GetCenter()) * 2 / Mathf.Min(area.Size.X, area.Size.Y);
            return Mathf.Abs(p.LengthSquared() * Mathf.Pow(1 - StarMapGeometry.Perspective * z, 2) + z * z - 1);
        });
        Move(start);
        Mouse(start, MouseButton.Left, true);
        Vector2 step = new(6, -1);
        for (int i = 1; i <= 30; i++) {
            Move(start + step * i, step);
            await Frames(1);
            Check(Strain() < .0001f, "Dragging distorted the chart");
            if (i % 2 == 0) Snapshot($"drag-{i:D2}");
        }
        Mouse(start + step * 30, MouseButton.Left, false);
        // These two lateral vertices exchange depth monotonically during this short rightward turn.
        float Span() => nodes[GameInfo.FixedRestSlot].Scale.X - nodes[GameInfo.BossSlot].Scale.X;
        float initial = Span(), previous = initial;
        for (int i = 1; i <= 30; i++) {
            await Frames(1);
            Check(Strain() < .0001f, "Inertial rotation distorted the chart");
            float current = Span();
            Check(current >= previous - .0001f, "Throw reversed on release");
            previous = current;
            if (i % 2 == 0) Snapshot($"drag-{i + 30:D2}");
        }
        Check(Span() > initial + .005f, "Missing inertial glide");
        Mouse(start, MouseButton.Right, true);
        Mouse(start, MouseButton.Right, false);
        await Frames(45);
    }

    private void Snapshot(string name) {
        if (OS.GetEnvironment("STAR_MAP_CAPTURE") == "") return;
        using var image = GetViewport().GetTexture().GetImage();
        image.SavePng(OS.GetEnvironment("STAR_MAP_CAPTURE").PathJoin(name + ".png"));
    }

    public override async void _Ready() {
        try {
            GameInfo.InitNewGame();
            GameInfo.PendingStarterBonusChoice = GameInfo.PendingBossRelicChoice = false;
            var faces = StarMapGeometry.Faces;
            Check(faces.Length == 32 && faces.Count(f => f.Slots.Length == 5) == 12 &&
                faces.Count(f => f.Slots.Length == 3) == 20, "Expected an icosidodecahedron");
            foreach (var (face, normal, apothem) in faces) {
                Check(apothem > 0 && face.All(i => Mathf.IsEqualApprox(normal.Dot(StarMapGeometry.Direction(i)), apothem)),
                    "Invalid outward face normal");
                Check(face.Distinct().Count() == face.Length, "Repeated vertex");
                for (int k = 0; k < face.Length; k++)
                    Check(StarMapGeometry.Neighbors(face[k]).Contains(face[(k + 1) % face.Length]), "Disconnected prism face");
            }
            Check(StarMapGeometry.VertexCount == 30 && GameInfo.RegionNodeCount == 24, "Invalid slot counts");
            int[] blanks = Enumerable.Range(GameInfo.RegionNodeCount, StarMapGeometry.VertexCount - GameInfo.RegionNodeCount).ToArray();
            for (int i = 0; i < StarMapGeometry.VertexCount; i++) {
                Check(faces.Count(face => face.Slots.Contains(i)) == 4, "Invalid face incidence");
                int[] links = StarMapGeometry.Neighbors(i);
                Check(links.Length == 4 && links.Distinct().Count() == 4 && links.All(j => StarMapGeometry.Neighbors(j).Contains(i)), "Invalid edges");
                if (StarMapGeometry.IsPlayable(i)) {
                    Check(links.Count(StarMapGeometry.IsPlayable) == 3, "Uneven playable degree");
                    continue;
                }
                Check(GameInfo.PreviewAdjacentReveals(i).Length == 0, "Reveals from a blank vertex");
                Vector3 pole = StarMapGeometry.Direction(i);
                Check(links.All(StarMapGeometry.IsPlayable) && blanks.Count(j => StarMapGeometry.Direction(j).IsEqualApprox(-pole)) == 1 &&
                    blanks.Count(j => Mathf.IsZeroApprox(pole.Dot(StarMapGeometry.Direction(j)))) == 4, "Blanks must form a regular octahedron");
            }
            var reachable = new System.Collections.Generic.HashSet<int> { 0 };
            for (int i = 0; i < GameInfo.RegionNodeCount; i++)
                foreach (int slot in reachable.ToArray()) reachable.UnionWith(StarMapGeometry.PlayableNeighbors(slot));
            Check(reachable.Count == GameInfo.RegionNodeCount && reachable.All(StarMapGeometry.IsPlayable), "Disconnected encounter graph");
            // Exercise a 20-slot save with completed, visible and pending encounters.
            GameInfo.PrepareRegionNodes();
            int previousDifficulty = GameInfo.Difficulty;
            var normalSlot = new Vector2I(2, 0);
            var elite = new Vector2I(1, 0);
            var normalKey = GameInfo.GetLevelNodeRecordKey(GameInfo.CurrentLevel, normalSlot);
            var eliteKey = GameInfo.GetLevelNodeRecordKey(GameInfo.CurrentLevel, elite);
            GameInfo.Difficulty = 5;
            Check(GameInfo.GetRegionLifeGrowth() == (0d, 3d), "Initial growth");
            GameInfo.FirstLevelState[normalSlot] = GameInfo.FirstLevelState[elite] = LevelNode.LevelState.Completed;
            GameInfo.CompletedLevelNodeRecords[eliteKey] = new() { Coordinate = elite, NodeType = LevelNode.LevelType.Elite, CompletionOrder = 2 };
            GameInfo.CompletedLevelNodeRecords[normalKey] = new() { Coordinate = normalSlot, NodeType = LevelNode.LevelType.Normal, CompletionOrder = 1 };
            Check(GameInfo.GetRegionLifeGrowth() == (6.5, 5d), "Normal first");
            GameInfo.CompletedLevelNodeRecords[normalKey].CompletionOrder = 3;
            Check(GameInfo.GetRegionLifeGrowth() == (7.5, 5d), "Elite first");
            GameInfo.Difficulty = 6;
            Check(GameInfo.GetRegionLifeGrowth() == (8.5, 5.5), "Difficulty 6 growth");
            GameInfo.Difficulty = previousDifficulty;
            GameInfo.CompletedLevelNodeRecords.Remove(normalKey);
            GameInfo.CompletedLevelNodeRecords.Remove(eliteKey);
            GameInfo.FirstLevelState.Clear();
            GameInfo.ResetWorldLineState();
            GameInfo.PrepareRegionNodes();
            foreach (var key in GameInfo.FirstLevelState.Keys.Where(k => k.X >= 20).ToArray()) {
                GameInfo.FirstLevelState.Remove(key);
                GameInfo.WorldLineNodeTypes.Remove(key);
            }
            GameInfo.WorldLineMapVersion = 2;
            GameInfo.FirstLevelState[new Vector2I(9, 0)] = LevelNode.LevelState.Completed;
            GameInfo.RegionVisitsUsed = 2;
            GameInfo.PendingVisitSlot = 1;
            var oldStates = GameInfo.FirstLevelState.ToArray();
            var oldTypes = GameInfo.WorldLineNodeTypes.ToArray();
            GameInfo.PrepareRegionNodes();
            Check(GameInfo.FirstLevelState.Count == 24 && GameInfo.WorldLineNodeTypes.Count == 24 &&
                oldStates.All(p => GameInfo.FirstLevelState[p.Key] == p.Value) && oldTypes.All(p => GameInfo.WorldLineNodeTypes[p.Key] == p.Value) &&
                GameInfo.RegionVisitsUsed == 2 && GameInfo.PendingVisitSlot == 1 &&
                Enumerable.Range(20, 4).All(i => GameInfo.FirstLevelState[new Vector2I(i, 0)] == LevelNode.LevelState.Locked), "Region expansion lost progress");
            // The orbit and pointer checks below need a front-facing battle at this camera pose.
            const int frontSlot = 9;
            int frontSeed = -1;
            var layouts = new System.Collections.Generic.HashSet<string>();
            for (int seed = 0; seed < 128; seed++) {
                GameInfo.Seed = seed;
                GameInfo.ResetWorldLineState();
                GameInfo.FirstLevelState.Clear();
                GameInfo.PrepareRegionNodes();
                var types = GameInfo.WorldLineNodeTypes.Values;
                Check(types.Count(t => t == LevelNode.LevelType.Shop) <= 2, $"Too many shops: seed {seed}");
                Check(types.Count(t => t == LevelNode.LevelType.Event) <= types.Count(t => t == LevelNode.LevelType.Normal),
                    $"More events than normal battles: seed {seed}");
                var open = GameInfo.FirstLevelState.Where(x => x.Value == LevelNode.LevelState.Unlocked).Select(x => x.Key).ToList();
                var battles = open.Where(k => GameInfo.WorldLineNodeTypes[k] == LevelNode.LevelType.Normal
                    && GameInfo.PreviewAdjacentReveals(k.X).Length == 3).ToArray();
                Check(open.Count == 5 && open.Count(k => GameInfo.IsFixedRegionSlot(k.X)) == 2 && battles.Length > 0,
                    $"Invalid opening: seed {seed}");
                layouts.Add(string.Join(",", open.Select(k => k.X).Order()));
                if (battles.Any(k => k.X == frontSlot) && GameInfo.PreviewAdjacentReveals(GameInfo.FixedRestSlot).Length == 1)
                    frontSeed = seed;
                Check(GameInfo.ScanStrandedFrontier() == null, "Unexpected scan");
            }
            Check(layouts.Count > 1 && frontSeed >= 0, "Missing varied opening layouts or front-facing test battle");
            GameInfo.Seed = frontSeed;
            GameInfo.ResetWorldLineState();
            GameInfo.FirstLevelState.Clear();
            GameInfo.PrepareRegionNodes();
            var map = GD.Load<PackedScene>("res://Map/Map.tscn").Instantiate<Map>();
            GetTree().Root.CallDeferred(Node.MethodName.AddChild, map);
            await Frames(35);
            var progress = map.GetNode<LevelProgress>("LevelProgress");
            var chart = progress.GetNode<StarMapController>("RoadNodes");
            var nodes = chart.GetChildren().OfType<LevelNode>().OrderBy(n => n.SelfCoordinate.X).ToArray();
            Check(nodes.Length == GameInfo.RegionNodeCount && chart.GetChildCount() == nodes.Length && chart.InputEnabled, "Unexpected empty-slot controls");
            var battle = nodes[frontSlot];
            int source = battle.SelfCoordinate.X;
            int[] preview = GameInfo.PreviewAdjacentReveals(source);
            Move(new Vector2(1400, 810));
            await Frames(10);
            Vector2 center = progress.StarArea.GetCenter();
            var home = nodes.Select(n => n.Position).ToArray();
            var sky = progress.GetNode<ColorRect>("Panel");
            Vector4 SkyPose() => sky.GetInstanceShaderParameter("sky_rotation").AsVector4();
            var initialEye = chart.CameraPosition;
            var initialSky = SkyPose();
            CheckSymmetry(nodes, center, 64f);
            foreach (int blank in blanks) {
                var p = chart.VertexPosition(blank);
                Move(p);
                Check(GetViewport().GuiGetHoveredControl() == chart, "Blank has a hover target");
                Mouse(p, MouseButton.Left, true);
                Mouse(p, MouseButton.Left, false);
                Check(GameInfo.RegionVisitsUsed == 0, "Blank charged a visit");
            }
            Move(new Vector2(1400, 810));
            Snapshot("opening");
            var rows = map.GetNode<VBoxContainer>("MapLabel/RoadProbabilityPanel/Margin/List/Rows")
                .GetChildren().OfType<WorldLineProbabilityRow>().ToArray();
            void CheckBars() {
                foreach (var item in rows) {
                    int total = progress.TotalOfType(item.EncounterType);
                    double fraction = total == 0 ? 0 : (double)progress.RemainingOfType(item.EncounterType) / total;
                    Check(Math.Abs(item.GetNode<ProgressBar>("Bar").Ratio - fraction) < .0001, $"Wrong bar for {item.Name}");
                }
            }
            CheckBars();
            var normalRow = rows.Single(r => r.EncounterType == battle.Type);
            Vector2 IconCenter(WorldLineProbabilityRow item) => item.GetNode<Control>("Icon").GetGlobalRect().GetCenter();
            Move(IconCenter(normalRow));
            await Frames(6);
            Check(chart.IsLegendMatch(source) && chart.CameraPosition.IsEqualApprox(initialEye) && GameInfo.RegionVisitsUsed == 0,
                "Legend hover should mark the battle without moving or charging");
            Check(nodes.Where(n => n.State == LevelNode.LevelState.Locked).All(n => !chart.IsLegendMatch(n.SelfCoordinate.X)),
                "Legend leaked a hidden type");
            Snapshot("legend-opening");
            Move(new Vector2(1400, 810));
            Check(!chart.IsLegendMatch(source), "Legend marker stayed after leaving the row");
            Move(battle.Button.GetGlobalRect().GetCenter());
            await Frames(16);
            Check(GetViewport().GuiGetHoveredControl() == battle.Button, "Button did not receive hover");
            var tip = map.GetNode<NodeHoloTip>("NodeProjection/NodeHoloTip");
            var label = battle.GetNode<Label>("EncounterType");
            Check(tip.Tracks(battle) && label.Visible, "Front node has no tip or label");
            Snapshot("hover");
            Vector2 start = new(810, 420), end = start + new Vector2(620, 40);
            var initialScale = battle.Scale.X;
            Move(start);
            Mouse(start, MouseButton.Left, true);
            CheckLabelOrbit(start, nodes);
            Check(chart.CameraPosition.DistanceTo(initialEye) < .001f && Mathf.Abs(initialSky.Dot(SkyPose())) > .9999f,
                "Full orbits did not restore the camera and sky");
            // Exercise both triangles and pentagons at an oblique angle.
            Vector2 tilt = new(0, -154);
            Move(start + tilt, tilt);
            await Frames(3);
            Snapshot("tilt");
            Move(start, -tilt);
            Vector2 partialDrag = new(300, 0);
            Move(start + partialDrag, partialDrag);
            // A moving node can enter the pointer while the chart still owns the drag.
            battle.EmitSignal(Control.SignalName.MouseEntered);
            Check(chart.IsDragging && !tip.Visible, "Tip opened during drag");
            Vector4 heldSky = SkyPose();
            Check(Mathf.Abs(initialSky.Dot(heldSky)) < .9f && chart.CameraPosition.DistanceTo(initialEye) > 3f,
                "Camera and sky did not orbit the map");
            Check(Mathf.IsEqualApprox(chart.CameraPosition.Length(), initialEye.Length()), "Orbit radius changed");
            float midway = label.SelfModulate.A;
            Check(label.Visible && midway is > 0f and < 1f, "Label did not dim with depth");
            await Frames(16);
            Check(!tip.Visible && Mathf.IsEqualApprox(label.SelfModulate.A, midway), "Opacity drifted while held still");
            Check(heldSky.IsEqualApprox(SkyPose()), "Sky drifted at a fixed camera angle");
            Snapshot("orbit");
            battle.EmitSignal(Control.SignalName.MouseExited);
            Move(start, -partialDrag);
            Check(label.SelfModulate.A > midway, "Label did not brighten on reversal");
            Move(end, end - start);
            Check(!label.Visible, "Far label was still visible");
            Mouse(end, MouseButton.Left, false);
            await Frames(3);
            // Opposite sides can project to the same pixel after a half turn.
            Check(nodes.Select((node, i) => node.Position.DistanceTo(home[i])).Max() > 100 &&
                initialScale - battle.Scale.X > .25f && chart.IsBehind(source), "Drag did not rotate the map to the rear");
            Check(preview.SequenceEqual(GameInfo.PreviewAdjacentReveals(source)), "Rotation changed topology");
            await Frames(22);
            CheckSymmetry(nodes, center, 64f);
            Snapshot("settled");
            var back = battle.Button.GetGlobalRect().GetCenter();
            Move(back);
            await Frames(2);
            Check(!chart.IsDragging && tip.Tracks(battle), "Hover tip did not recover after release");
            Mouse(back, MouseButton.Left, true);
            Mouse(back, MouseButton.Left, false);
            bool fadedIn = false;
            for (int frame = 0; frame < 65; frame++) {
                await Frames(1);
                fadedIn |= label.Visible && label.SelfModulate.A is > 0f and < 1f;
            }
            Check(fadedIn && label.Visible && label.SelfModulate.A == 1f, $"Missing label fade-in: {fadedIn}, alpha={label.SelfModulate.A}, behind={chart.IsBehind(source)}");
            Check(!chart.IsBehind(source) && GameInfo.RegionVisitsUsed == 0, "Back click did not focus for free");
            Move(start);
            var before = nodes[5].Position;
            Mouse(start, MouseButton.WheelDown, true);
            Mouse(start, MouseButton.WheelDown, false);
            await Frames(8);
            Check(before.DistanceTo(nodes[5].Position) > 2, "Wheel did not zoom");
            Check(label.SelfModulate.A is > 0f and < 1f, "Zooming out did not dim the label");
            for (int step = 0; step < 3; step++) {
                Mouse(start, MouseButton.WheelDown, true);
                Mouse(start, MouseButton.WheelDown, false);
            }
            await Frames(16);
            Check(!label.Visible, "Label visible at minimum zoom");
            Snapshot("distant");
            Mouse(start, MouseButton.Right, true);
            Mouse(start, MouseButton.Right, false);
            await Frames(65);
            Check(nodes.Select((n, i) => n.Position.DistanceTo(home[i])).Max() < .1f, "Reset did not restore the initial projection");
            Check(initialEye.IsEqualApprox(chart.CameraPosition) && initialSky.IsEqualApprox(SkyPose()), "Camera and sky reset disagreed");
            await CheckThrow(nodes, progress.StarArea, start);
            var row = map.GetNode<Control>("MapLabel/RoadProbabilityPanel/Margin/List/Rows/Boss");
            var rowPosition = row.GetGlobalRect().GetCenter();
            Move(rowPosition);
            Mouse(rowPosition, MouseButton.Left, true);
            Mouse(rowPosition, MouseButton.Left, false);
            await Frames(60);
            CheckSymmetry(nodes, center, 50f);
            var located = nodes[GameInfo.BossSlot];
            Check(nodes.Where(n => n != located).All(n => n.Position.DistanceTo(located.Position) > 64f),
                "Another encounter overlaps the focused boss");
            Snapshot("located");
            Check(!chart.IsBehind(GameInfo.BossSlot) && (located.Position + located.Size * .5f).DistanceTo(center) < 65f && GameInfo.RegionVisitsUsed == 0,
                "Legend click did not focus the boss for free");
            Move(new Vector2(1400, 810));
            Check(progress.TryPrepareNodeEntry(battle) && GameInfo.RegionVisitsUsed == 1, "Visit cost");
            // Exercise the same completion hook without writing a run checkpoint.
            battle.State = GameInfo.FirstLevelState[battle.SelfCoordinate] = LevelNode.LevelState.Completed;
            battle.ApplyCompletedVisuals();
            progress.OnExplorationNodeCompleted(battle);
            bool Centered(LevelNode node) => !chart.IsBehind(node.SelfCoordinate.X) &&
                (node.Position + node.Size * .5f).DistanceTo(progress.StarArea.GetCenter()) < 1f;
            static float Mark(LevelNode node) => ((ShaderMaterial)node.Material).GetShaderParameter("completed").AsSingle();
            var pausedAt = battle.Position;
            await Frames(3);
            map.EnterMapPeekMode();
            await Frames(6);
            Check(battle.Position.IsEqualApprox(pausedAt), "Return focus consumed while locked or previewing");
            Check(Mark(battle) == 0f, "Completion animation started during preview");
            map.ExitMapPeekMode();
            progress.UnlockAllNodes();
            await Frames(19);
            Check(Mark(battle) is > 0f and < 1f, "Missing completion stroke");
            Snapshot("completion");
            await Frames(7);
            Snapshot("flight");
            await Frames(55);
            CheckSymmetry(nodes, center);
            Snapshot("revealed");
            CheckBars();
            foreach (var item in rows) {
                Move(IconCenter(item));
                await Frames(2);
                Check(nodes.All(n => chart.IsLegendMatch(n.SelfCoordinate.X) ==
                    (n.Type == item.EncounterType && n.State == LevelNode.LevelState.Unlocked)), $"Incorrect matches for {item.Name}");
                if (item == normalRow) Snapshot("legend-progress");
            }
            Move(new Vector2(1400, 810));
            Check(Mark(battle) == 1f && Centered(battle), "Completed battle missing check or focus");
            Check(preview.All(i => StarMapGeometry.Neighbors(source).Contains(i) && nodes[i].State == LevelNode.LevelState.Unlocked), "Wrong reveals");
            Check(GameInfo.PreviewAdjacentReveals(source).Length == 0 && GameInfo.RegionVisitsUsed == 1, "State changed");
            var saved = GameInfo.FirstLevelState.ToArray();
            GameInfo.PrepareRegionNodes();
            Check(saved.SequenceEqual(GameInfo.FirstLevelState), "Region was rerolled");

            var rest = nodes[GameInfo.FixedRestSlot];
            Check(progress.TryPrepareNodeEntry(rest), "Rest visit failed");
            int[] restPreview = GameInfo.PreviewAdjacentReveals(GameInfo.FixedRestSlot);
            Check(restPreview.Length == 1, "Rest should preview one adjacent reveal");
            var restScale = rest.Scale;
            var restModulate = rest.Modulate;
            Color RestTint() => ((ShaderMaterial)rest.Material).GetShaderParameter("ring_color").AsColor();
            var restTint = RestTint();
            rest.State = GameInfo.FirstLevelState[rest.SelfCoordinate] = LevelNode.LevelState.Completed;
            rest.ApplyCompletedVisuals();
            progress.OnExplorationNodeCompleted(rest);
            Check(rest.Scale.IsEqualApprox(restScale) && rest.Modulate.IsEqualApprox(restModulate)
                && RestTint().IsEqualApprox(restTint), "Completion changed the node size or tint at a fixed depth");
            progress.UnlockAllNodes();
            await Frames(19);
            Check(Mark(rest) is > 0f and < 1f && Mark(battle) == 1f, "Rest must animate only its own check");
            Snapshot("rest");
            await Frames(41);
            Check(Centered(rest) && Mark(rest) == 1f, "Rest missing focus or check");
            Check(nodes[restPreview[0]].State == LevelNode.LevelState.Unlocked, "Rest reveal did not match preview");
            Snapshot("rest-complete");

            GameInfo.RegionVisitsUsed = GameInfo.RegionVisitLimit - 1;
            var last = nodes[preview[0]];
            Check(progress.TryPrepareNodeEntry(last), "Last visit failed");
            last.State = GameInfo.FirstLevelState[last.SelfCoordinate] = LevelNode.LevelState.Completed;
            last.ApplyCompletedVisuals();
            progress.OnExplorationNodeCompleted(last);
            progress.UnlockAllNodes();
            await Frames(60);
            var boss = nodes[GameInfo.BossSlot];
            Check(Centered(boss) && progress.CanEnterBoss(), "Last visit did not center the boss");
            Check(Mark(last) == 1f && Mark(boss) == 0f, "Last visit animated the wrong node");
            CheckSymmetry(nodes, center);
            Snapshot("boss");
            chart.FocusSlot(source);
            await Frames(60);
            Check(!Centered(boss), "Exhausted budget forced focus every frame");
            chart.Bind(nodes, progress.StarArea);
            await Frames(60);
            Check(Centered(boss), "Reloading with no visits did not center the boss");
            GameInfo.RegionVisitsUsed = 1;
            foreach (var key in GameInfo.FirstLevelState.Keys.ToArray())
                GameInfo.FirstLevelState[key] = key.X == source ? LevelNode.LevelState.Completed : LevelNode.LevelState.Locked;
            foreach (var (type, count) in new[] {
                (LevelNode.LevelType.Normal, 3), (LevelNode.LevelType.Elite, 3),
                (LevelNode.LevelType.Event, 2), (LevelNode.LevelType.Shop, 1),
                (LevelNode.LevelType.Rest, 1), (LevelNode.LevelType.Treasure, 1) }) {
                GameInfo.WorldLineNodeTypes[battle.SelfCoordinate] = type;
                int[] choice = GameInfo.PreviewAdjacentReveals(source);
                Check(choice.Length == count && choice.Distinct().Count() == count &&
                    choice.All(i => StarMapGeometry.PlayableNeighbors(source).Contains(i)), $"Wrong reveals for {type}");
                Check(choice.SequenceEqual(GameInfo.PreviewAdjacentReveals(source)), "Unstable preview");
            }
            // A battle bordering a blank reveals all three real neighbors, never a substitute elsewhere.
            int edgeSlot = Enumerable.Range(0, GameInfo.RegionNodeCount).First(i =>
                StarMapGeometry.PlayableNeighbors(i).Length == 3 && !StarMapGeometry.Neighbors(i).Contains(source));
            GameInfo.WorldLineNodeTypes[new Vector2I(edgeSlot, 0)] = LevelNode.LevelType.Elite;
            Check(GameInfo.PreviewAdjacentReveals(edgeSlot).Order().SequenceEqual(StarMapGeometry.PlayableNeighbors(edgeSlot)),
                "Battle next to a blank did not reveal exactly its playable neighbors");
            var scan = GameInfo.ScanStrandedFrontier();
            Check(scan?.Source == source && StarMapGeometry.Neighbors(source).Contains(scan.Value.Target), "Non-adjacent scan");
            GameInfo.RegionVisitsUsed = GameInfo.RegionVisitLimit;
            Check(GameInfo.ScanStrandedFrontier() == null, "Scan over budget");
            GD.Print("[StarMapSmoke] PASS");
            GetTree().Quit();
        } catch (Exception e) {
            GD.PrintErr("[StarMapSmoke] " + e);
            GetTree().Quit(1);
        }
    }
}
