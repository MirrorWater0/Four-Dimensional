using System;
using Godot;

public partial class CharacterControl
{
    private static void ConfigurePileButton(Button button, string text)
    {
        button.Text = string.Empty;
        button.TooltipText = text;
    }

    private static Label EnsurePileButtonCountLabel(Button button)
    {
        return button?.GetNodeOrNull<Label>(PileButtonCountLabelName);
    }

    private static void SetPileButtonCount(Button button, int count)
    {
        Label label = EnsurePileButtonCountLabel(button);
        if (label == null)
            return;

        label.Text = Math.Max(0, count).ToString();
        Color modulate = button.Disabled
            ? button.GetThemeColor("pile_count_disabled")
            : button.GetThemeColor("pile_count_enabled");
        label.Modulate = modulate;
        ColorRect background = button.GetNodeOrNull<ColorRect>(PileButtonCountBackgroundName);
        if (background != null)
        {
            background.Modulate = modulate;
            background.Visible = true;
        }
        label.Visible = true;
    }

    private static void SyncPileButtonVisualState(Button button) => GetPileButtonIcon(button)?.RefreshState();

    private static void PulsePileButtonReceive(Button button) => GetPileButtonIcon(button)?.Pulse();

    private static BattlePileIcon GetPileButtonIcon(Button button) => button?.GetNodeOrNull<BattlePileIcon>("PileIcon");

    private static Vector2 GetPileButtonVisualCenter(Button button)
    {
        Control icon = GetPileButtonIcon(button);
        if (
            icon != null
            && GodotObject.IsInstanceValid(icon)
            && icon.IsInsideTree()
            && icon.GetGlobalRect().Size.LengthSquared() > 1f
        )
        {
            return icon.GetGlobalRect().GetCenter();
        }

        return button.GetGlobalRect().GetCenter();
    }

    private Button GetPileButtonForKind(BattlePileKind kind)
    {
        return kind switch
        {
            BattlePileKind.Draw => _drawPileButton,
            BattlePileKind.Discard => _discardPileButton,
            BattlePileKind.Exhausted => _exhaustedPileButton,
            _ => null,
        };
    }

    private void UpdatePileButtons()
    {
        int drawCount = 0;
        int discardCount = 0;
        int exhaustedCount = 0;
        PlayerCharacter displayPlayer = GetHandDisplayPlayer();
        bool canReadPile =
            displayPlayer != null
            && BattleNode != null
            && GodotObject.IsInstanceValid(BattleNode);
        bool canOpenPile =
            canReadPile
            && _activePlayer == displayPlayer
            && (!IsPileLockedByCardResolution() || CanReadPileWhileCardSelectionIsHidden())
            && !IsManualTargetSelectionPending();

        if (canReadPile)
        {
            drawCount = BattleNode.GetDrawBattleCardPile(displayPlayer).Length;
            discardCount = BattleNode.GetDiscardBattleCardPile(displayPlayer).Length;
            exhaustedCount = BattleNode.GetExhaustedBattleCardPile(displayPlayer).Length;
        }

        if (_drawPileButton != null)
        {
            _drawPileButton.Text = string.Empty;
            _drawPileButton.TooltipText = $"抽牌堆 {drawCount}";
            _drawPileButton.Disabled = !canOpenPile;
            SetPileButtonCount(_drawPileButton, drawCount);
            SyncPileButtonVisualState(_drawPileButton);
        }

        if (_discardPileButton != null)
        {
            _discardPileButton.Text = string.Empty;
            _discardPileButton.TooltipText = $"弃牌堆 {discardCount}";
            _discardPileButton.Disabled = !canOpenPile;
            SetPileButtonCount(_discardPileButton, discardCount);
            SyncPileButtonVisualState(_discardPileButton);
        }

        if (_exhaustedPileButton != null)
        {
            _exhaustedPileButton.Text = string.Empty;
            _exhaustedPileButton.TooltipText = $"消耗牌堆 {exhaustedCount}";
            _exhaustedPileButton.Disabled = !canOpenPile;
            SetPileButtonCount(_exhaustedPileButton, exhaustedCount);
            SyncPileButtonVisualState(_exhaustedPileButton);
        }
    }

    private void OnDrawPilePressed()
    {
        ShowCurrentPlayerPile(BattlePileKind.Draw);
    }

    private void OnDiscardPilePressed()
    {
        ShowCurrentPlayerPile(BattlePileKind.Discard);
    }

    private void OnExhaustedPilePressed()
    {
        ShowCurrentPlayerPile(BattlePileKind.Exhausted);
    }

}
