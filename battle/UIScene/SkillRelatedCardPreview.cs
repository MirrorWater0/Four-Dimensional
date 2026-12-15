using System.Collections.Generic;
using Godot;

/// <summary>
/// Miniature related-card previews anchored to the hovered <see cref="SkillCard"/> and laid out together with its keyword panel.
/// </summary>
public partial class SkillRelatedCardPreview : Control
{
    public const float PreviewScale = 0.9f;
    [Export] public float PreviewScaleFactor { get; set; } = PreviewScale;
    [Export] public float PreviewHoverScaleInfluence { get; set; } = 1f;
    private float CardSeparation => _cardColumn.GetThemeConstant("separation");
    [Export] public float HostGap { get; set; } = 14f;
    [Export] public float ViewportMargin { get; set; } = 10f;

    private VBoxContainer _cardColumn;
    private SkillCard _hostCard;
    private Tip _tip;
    private readonly List<SkillCard> _cards = new();
    private readonly Queue<SkillCard> _cardPool = new();
    private string _activePreviewKey = string.Empty;

    public override void _Ready()
    {
        _cardColumn = GetNode<VBoxContainer>("CardColumn");
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;

        SyncLayout();
    }

    public void ShowPreviews(
        IReadOnlyList<SkillID> skillIds,
        Skill sourceSkill,
        SkillCard hostCard,
        Tip tip = null
    )
    {
        _tip = tip;
        string previewKey = BuildPreviewKey(skillIds, sourceSkill, hostCard);
        if (Visible && _hostCard == hostCard && _activePreviewKey == previewKey)
        {
            SyncLayout();
            return;
        }

        _hostCard = hostCard;
        _activePreviewKey = previewKey;
        ReleaseActiveCards();

        if (skillIds == null || skillIds.Count == 0)
        {
            Visible = false;
            return;
        }

        foreach (SkillID skillId in skillIds)
        {
            Skill previewSkill = CreatePreviewSkill(skillId, sourceSkill, hostCard);
            if (previewSkill == null)
                continue;

            SkillCard card = TakePreviewCard();
            if (card == null)
                continue;

            if (card.GetParent() != _cardColumn)
                _cardColumn.AddChild(card);
            else
                _cardColumn.MoveChild(card, _cardColumn.GetChildCount() - 1);
            ConfigurePreviewCard(card, previewSkill, hostCard);
            _cards.Add(card);
        }

        if (_cards.Count == 0)
        {
            Visible = false;
            return;
        }

        FinalizeLayout();
    }

    public void HidePreviews()
    {
        _hostCard = null;
        _tip = null;
        _activePreviewKey = string.Empty;
        ReleaseActiveCards();
        Visible = false;
    }

    private void FinalizeLayout()
    {
        if (_cards.Count == 0)
        {
            Visible = false;
            return;
        }

        Visible = true;
        SyncLayout();
    }

    private void SyncLayout()
    {
        if (_hostCard == null || !GodotObject.IsInstanceValid(_hostCard))
            return;

        Viewport viewport = GetViewport();
        if (viewport == null)
            return;

        Vector2 viewportSize = viewport.GetVisibleRect().Size;
        Rect2 hostRect = GetControlCanvasRect(_hostCard);
        Vector2 available = viewportSize - Vector2.One * (2f * ViewportMargin);
        Vector2 natural = GetNaturalPreviewSize();
        float scale = Mathf.Min(GetPreviewScaleForHost(_hostCard), available.Y / natural.Y);
        float left = hostRect.Position.X - HostGap - ViewportMargin;
        float right = available.X + ViewportMargin - hostRect.End.X - HostGap;
        bool hasTip = GodotObject.IsInstanceValid(_tip) && _tip.Visible;
        Vector2 panel = hasTip ? _tip.PanelSize : Vector2.Zero;
        bool onRight = right >= natural.X * scale;
        bool split = hasTip && (onRight && left >= panel.X
            || left >= natural.X * scale && right >= panel.X);
        if (split)
            onRight = onRight && left >= panel.X;
        else if (hasTip || !onRight)
            onRight = right >= left;

        float room = onRight ? right : left;
        bool stack = hasTip && !split && room < natural.X * scale + HostGap + panel.X;
        if (stack)
            scale = Mathf.Min(scale, (available.Y - panel.Y - HostGap) / natural.Y);
        scale = Mathf.Max(0.1f, Mathf.Min(scale, room / natural.X));
        ApplyPreviewScale(scale);
        Vector2 cards = natural * scale;
        Size = cards;
        float height = stack ? cards.Y + HostGap + panel.Y : Mathf.Max(cards.Y, panel.Y);
        float top = ClampVertical(hostRect.Position.Y, height, viewportSize.Y);
        float SideX(bool rightSide, float width) => rightSide
            ? hostRect.End.X + HostGap : hostRect.Position.X - HostGap - width;
        float x = SideX(onRight, cards.X);
        GlobalPosition = new Vector2(ClampHorizontal(x, cards.X, viewportSize.X), top).Round();
        if (!hasTip)
            return;

        float panelX = split ? SideX(!onRight, panel.X)
            : stack ? SideX(onRight, panel.X)
            : onRight ? x + cards.X + HostGap : x - HostGap - panel.X;
        float panelY = stack ? top + cards.Y + HostGap : top;
        _tip.FollowMouse = false;
        _tip.Position = new Vector2(ClampHorizontal(panelX, panel.X, viewportSize.X),
            ClampVertical(panelY, panel.Y, viewportSize.Y)).Round();
    }

    private static Rect2 GetControlCanvasRect(Control control)
    {
        Transform2D transform = control.GetGlobalTransformWithCanvas();
        Vector2 size = control.Size;
        Vector2 p0 = transform * Vector2.Zero;
        Vector2 p1 = transform * new Vector2(size.X, 0f);
        Vector2 p2 = transform * size;
        Vector2 p3 = transform * new Vector2(0f, size.Y);

        Vector2 min = new(
            Mathf.Min(Mathf.Min(p0.X, p1.X), Mathf.Min(p2.X, p3.X)),
            Mathf.Min(Mathf.Min(p0.Y, p1.Y), Mathf.Min(p2.Y, p3.Y))
        );
        Vector2 max = new(
            Mathf.Max(Mathf.Max(p0.X, p1.X), Mathf.Max(p2.X, p3.X)),
            Mathf.Max(Mathf.Max(p0.Y, p1.Y), Mathf.Max(p2.Y, p3.Y))
        );

        return new Rect2(min, max - min);
    }

    private float GetPreviewScaleForHost(SkillCard hostCard)
    {
        Vector2 baseScale = hostCard.ConfiguredDisplayScale;
        float baseMagnitude = Mathf.Max(0.001f, (Mathf.Abs(baseScale.X) + Mathf.Abs(baseScale.Y)) * 0.5f);
        float currentMagnitude =
            (Mathf.Abs(hostCard.Scale.X) + Mathf.Abs(hostCard.Scale.Y)) * 0.5f;
        float hoverMultiplier = Mathf.Max(0.01f, currentMagnitude / baseMagnitude);
        return PreviewScaleFactor * Mathf.Lerp(1f, hoverMultiplier, PreviewHoverScaleInfluence);
    }

    private void ApplyPreviewScale(float previewScale)
    {
        Vector2 targetScale = Vector2.One * previewScale;
        if (_cardColumn.Scale.DistanceSquaredTo(targetScale) < 0.000001f)
            return;

        _cardColumn.Scale = targetScale;
    }

    private Vector2 GetNaturalPreviewSize()
    {
        float maxWidth = 0f;
        float totalHeight = 0f;
        for (int i = 0; i < _cards.Count; i++)
        {
            Vector2 displaySize = GetCardDisplaySize(_cards[i]);
            maxWidth = Mathf.Max(maxWidth, displaySize.X);
            totalHeight += displaySize.Y;
            if (i > 0)
                totalHeight += CardSeparation;
        }

        Vector2 unscaledSize = new(maxWidth, totalHeight);
        _cardColumn.Size = unscaledSize;
        return unscaledSize;
    }

    private float ClampVertical(float y, float height, float viewportHeight)
    {
        float maxY = viewportHeight - height - ViewportMargin;
        return Mathf.Clamp(y, ViewportMargin, Mathf.Max(ViewportMargin, maxY));
    }

    private float ClampHorizontal(float x, float width, float viewportWidth)
    {
        float maxX = viewportWidth - width - ViewportMargin;
        return Mathf.Clamp(x, ViewportMargin, Mathf.Max(ViewportMargin, maxX));
    }

    private static Vector2 GetCardDisplaySize(SkillCard card) => CardPileOverlayUi.CardBaseSize;

    private static Skill CreatePreviewSkill(SkillID skillId, Skill sourceSkill, SkillCard hostCard)
    {
        Skill previewSkill = Skill.GetSkill(skillId);
        if (previewSkill == null)
            return null;

        previewSkill.OwnerCharater =
            sourceSkill?.OwnerCharater ?? hostCard?.CurrentSkill?.OwnerCharater;
        return previewSkill;
    }

    private static void ConfigurePreviewCard(SkillCard card, Skill previewSkill, SkillCard hostCard)
    {
        if (card == null || !GodotObject.IsInstanceValid(card) || previewSkill == null)
            return;

        card.PreviewCharacterKey = hostCard?.PreviewCharacterKey;
        card.PreviewCharacterName = hostCard?.PreviewCharacterName;
        card.HoverUiEnabled = false;
        card.UseDefaultHoverEffect = false;
        card.AutoPressEffect = false;
        card.MouseFilter = MouseFilterEnum.Ignore;
        card.Scale = Vector2.One;
        card.CustomMinimumSize = CardPileOverlayUi.CardBaseSize;
        card.Size = CardPileOverlayUi.CardBaseSize;

        if (card.Button != null)
            card.Button.MouseFilter = MouseFilterEnum.Ignore;

        card.SetSkill(previewSkill);
        card.Visible = true;
    }

    private SkillCard TakePreviewCard()
    {
        SkillCard card = null;
        while (_cardPool.Count > 0)
        {
            card = _cardPool.Dequeue();
            if (card != null && GodotObject.IsInstanceValid(card))
                break;

            card = null;
        }

        if (card == null)
            card = CardPileOverlayUi.SkillCardScene.Instantiate<SkillCard>();

        return card;
    }

    private void ReleaseActiveCards()
    {
        for (int i = 0; i < _cards.Count; i++)
        {
            SkillCard card = _cards[i];
            if (!GodotObject.IsInstanceValid(card))
                continue;

            card.Visible = false;
            card.SetSkill(null);
            card.PreviewCharacterKey = null;
            card.PreviewCharacterName = null;
            _cardPool.Enqueue(card);
        }

        _cards.Clear();
    }

    private static string BuildPreviewKey(
        IReadOnlyList<SkillID> skillIds,
        Skill sourceSkill,
        SkillCard hostCard
    )
    {
        if (skillIds == null || skillIds.Count == 0)
            return string.Empty;

        ulong ownerId = 0;
        Character owner = sourceSkill?.OwnerCharater ?? hostCard?.CurrentSkill?.OwnerCharater;
        if (owner != null && GodotObject.IsInstanceValid(owner))
            ownerId = owner.GetInstanceId();

        string characterKey = hostCard?.PreviewCharacterKey ?? string.Empty;
        string characterName = hostCard?.PreviewCharacterName ?? string.Empty;
        return $"{ownerId}|{characterKey}|{characterName}|{string.Join(',', skillIds)}";
    }
}
