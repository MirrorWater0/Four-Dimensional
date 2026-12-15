using System;
using Godot;

public partial class MapBattleSuspensionSmoke : Node
{
    public override async void _Ready()
    {
        SetProcess(false);
        bool passed = true;

        PackedScene mapScene = GD.Load<PackedScene>("res://Map/Map.tscn");
        Map map = mapScene?.Instantiate<Map>();
        if (map == null)
        {
            Finish(false, "map instantiate failed");
            return;
        }

        map.Name = "Map";
        var mapEntered = ToSignal(map, Node.SignalName.TreeEntered);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, map);
        await mapEntered;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var battleLayer = new CanvasLayer { Name = "SmokeBattleLayer", Layer = 4 };
        GetTree().Root.AddChild(battleLayer);
        Battle battle = GD.Load<PackedScene>("res://battle/Battle.tscn")?.Instantiate<Battle>();
        if (battle == null)
        {
            map.QueueFree();
            Finish(false, "battle instantiate failed");
            return;
        }

        battle.Name = "Battle";
        battleLayer.AddChild(battle);
        await battle.WhenPresentationReadyAsync();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < 60 && !IsBattleStageActive(battle); i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        bool worldSuspended = map.IsBattleWorldSuspended;
        bool levelProgressSuspended = IsHiddenAndDisabled(map.GetNodeOrNull("LevelProgress"));
        bool mapLabelSuspended = IsHiddenAndDisabled(map.GetNodeOrNull("MapLabel"));
        bool uiSuspended = IsHiddenAndDisabled(map.GetNodeOrNull("UI"));
        bool environmentSuspended =
            map.GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment == null;
        bool resourceStatePreserved = IsPreserved(map.GetNodeOrNull("PlayerResourceState"));
        bool menuLayerPreserved = IsPreserved(map.GetNodeOrNull("MenuLayer"));
        // The HUD still handles Escape for the pause menu; only drag input should be idle.
        bool dragInputIdle = !map.PlayerResourceState.IsProcessingInput();
        bool itemInputIdle = AreItemInputsIdle(map.PlayerResourceState);
        bool stageActive = IsBattleStageActive(battle);
        bool entered =
            worldSuspended
            && levelProgressSuspended
            && mapLabelSuspended
            && uiSuspended
            && environmentSuspended
            && resourceStatePreserved
            && menuLayerPreserved
            && dragInputIdle
            && itemInputIdle
            && stageActive;
        passed &= entered;
        GD.Print(
            "[MapBattleSuspensionSmoke] entered="
                + $"{entered} world={worldSuspended} level={levelProgressSuspended} "
                + $"label={mapLabelSuspended} ui={uiSuspended} environment={environmentSuspended} "
                + $"resources={resourceStatePreserved} menu={menuLayerPreserved} "
                + $"drag_input_idle={dragInputIdle} item_input_idle={itemInputIdle} "
                + $"stage={stageActive}"
        );

        map.EnterMapPeekMode();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool peek =
            map.IsMapPeekModeActive
            && !map.IsBattleWorldSuspended
            && map.PlayerResourceState.IsProcessingUnhandledInput()
            && map.GetNodeOrNull<CanvasItem>("LevelProgress")?.Visible == true
            && map.Camera?.Enabled == true;
        passed &= peek;
        GD.Print($"[MapBattleSuspensionSmoke] peek={peek}");

        GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = false });
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool peekClosed =
            !map.IsMapPeekModeActive
            && map.IsBattleWorldSuspended
            && !map.PlayerResourceState.IsProcessingUnhandledInput()
            && IsHiddenAndDisabled(map.GetNodeOrNull("LevelProgress"));
        passed &= peekClosed;
        GD.Print($"[MapBattleSuspensionSmoke] peek_closed={peekClosed}");

        battleLayer.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool exited =
            !map.IsBattleWorldSuspended
            && map.GetNodeOrNull<CanvasItem>("LevelProgress")?.Visible == true
            && map.GetNodeOrNull("LevelProgress")?.ProcessMode != ProcessModeEnum.Disabled
            && map.GetNodeOrNull<CanvasLayer>("MapLabel")?.Visible == true
            && map.Camera?.Enabled == true
            && map.GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment != null;
        passed &= exited;
        GD.Print($"[MapBattleSuspensionSmoke] exited={exited}");

        map.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Finish(passed, passed ? "ok" : "state assertion failed");
    }

    private static bool IsHiddenAndDisabled(Node node)
    {
        if (node == null || node.ProcessMode != ProcessModeEnum.Disabled)
            return false;
        if (node is CanvasItem canvasItem)
            return !canvasItem.Visible;
        if (node is CanvasLayer canvasLayer)
            return !canvasLayer.Visible;
        return true;
    }

    private static bool IsPreserved(Node node) =>
        node != null && node.ProcessMode != ProcessModeEnum.Disabled;

    private static bool IsBattleStageActive(Battle battle)
    {
        var backdrop = battle?.GetNodeOrNull<TextureRect>("bg/BattleAtmosphere");
        var viewport = battle?.GetNodeOrNull<SubViewport>("bg/SanctumViewport");
        return backdrop?.IsVisibleInTree() == true
            && backdrop.Texture is ViewportTexture
            && viewport != null && viewport.RenderTargetUpdateMode != SubViewport.UpdateMode.Disabled
            && viewport.GetCamera3D() != null;
    }

    private static bool AreItemInputsIdle(PlayerResourceState playerResourceState)
    {
        if (playerResourceState?.ItemContainer == null)
            return false;

        foreach (Node child in playerResourceState.ItemContainer.GetChildren())
        {
            if (child is ItemContainer item && item.IsProcessingInput())
                return false;
        }
        return true;
    }

    private void Finish(bool passed, string detail)
    {
        GD.Print($"[MapBattleSuspensionSmoke] result passed={passed} detail={detail}");
        GetTree().Quit(passed ? 0 : 1);
    }
}
