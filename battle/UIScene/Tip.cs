using System;
using System.Collections.Generic;
using System.Text;
using Godot;

public partial class Tip : Control
{
    public const string TipLayerName = "TipLayer";
    public const int TipLayerOrder = 200;

    private static readonly Vector2 BackgroundPadding = new Vector2(36f, 28f);
    private const float FadeInDuration = 0.12f;
    private const float DefaultFadeOutDuration = 0.1f;
    private const string BuffIconTagPrefix = "[buff_icon=";
    private const string BuffIconTagSuffix = "]";
    private const float BuffTooltipIconSize = 24f;
    private const float BuffTooltipIconSourceSize = 40f;
    private const float DefaultMinAutoContentWidth = 72f;
    private const float DefaultMaxAutoContentWidth = 420f;

    [Export]
    public bool FollowMouse = true;
    internal Vector2 PanelSize => bg.Size;

    [Export(PropertyHint.Range, "0,1,0.01")]
    public float FadeOutDuration = DefaultFadeOutDuration;

    /// <summary>
    /// Offset in pixels from the anchor point (mouse or manual position).
    /// Negative X/Y means "place to the left/above" (edge-aligned).
    /// </summary>
    [Export]
    public Vector2 AnchorOffset = new Vector2(20f, 20f);

    [Export(PropertyHint.Range, "0,1,0.01")]
    public float AnchorHeightRatio = 0f;

    [Export]
    public float MinContentWidth = 0f;

    [Export]
    public bool FitMinWidthToText = true;

    [Export]
    public float MinAutoContentWidth = DefaultMinAutoContentWidth;

    [Export]
    public float MaxAutoContentWidth = DefaultMaxAutoContentWidth;

    [Export]
    public Vector2 ContentPadding = BackgroundPadding;

    private int _sceneFontSize;
    private int _sceneBoldFontSize;
    private int _sceneItalicsFontSize;
    private int _sceneBoldItalicsFontSize;

    private Vector2 _manualAnchorPosition = Vector2.Zero;
    private bool _layoutDirty = true;
    private bool _positionDirty = true;
    private string _lastText = string.Empty;
    private Tween _fadeTween;
    private readonly List<BuffIconPlacement> _buffIconPlacements = new();
    private readonly List<ColorRect> _buffTooltipIcons = new();

    private readonly struct BuffIconPlacement
    {
        public readonly Buff.BuffName BuffName;
        public readonly int CharacterIndex;

        public BuffIconPlacement(Buff.BuffName buffName, int characterIndex)
        {
            BuffName = buffName;
            CharacterIndex = characterIndex;
        }
    }

    public Panel bg => field ??= GetNode<Panel>("bg");
    private RichTextLabel Heading => field ??= GetNode<RichTextLabel>("Heading");
    private Control BodyWindow => field ??= GetNode<Control>("Window");
    private Control Content => field ??= GetNode<Control>("Window/Content");
    public RichTextLabel Description => field ??= Content.GetNode<RichTextLabel>("Description");
    private ColorRect Rule => field ??= bg.GetNode<ColorRect>("Rule");
    private ColorRect Accent => field ??= bg.GetNode<ColorRect>("Accent");
    private ColorRect ScrollMark => field ??= bg.GetNode<ColorRect>("ScrollMark");
    private bool _hiding;
    private float _overflow, _scrollTime;
    private int _sceneHeadingSize;
    private const float Margin = 12f;
    private const float PairGap = 12f;
    private Tip _pairedTip;
    private const float HeadingInset = 22f;

    public override void _Ready() {
        _sceneFontSize = Description.GetThemeFontSize("normal_font_size");
        _sceneBoldFontSize = Description.GetThemeFontSize("bold_font_size");
        _sceneItalicsFontSize = Description.GetThemeFontSize("italics_font_size");
        _sceneBoldItalicsFontSize = Description.GetThemeFontSize("bold_italics_font_size");
        _sceneHeadingSize = Heading.GetThemeFontSize("normal_font_size");
        EnsureTipLayerOrder();
        Description.Text = Heading.Text = string.Empty;
        Visible = false;
        SetProcess(false);
        GetViewport().SizeChanged += MarkLayoutDirty;
    }

    public override void _ExitTree() {
        GetViewport().SizeChanged -= MarkLayoutDirty;
    }

    public override void _Process(double delta) {
        if (_hiding || !Visible) return;
        if (_layoutDirty) UpdateTooltipLayout();
        if (FollowMouse || _positionDirty) UpdateTooltipPosition();
        if (_overflow <= 0f) return;

        // Keep the heading fixed while long explanations and their icons travel together.
        float travel = _overflow / 36f;
        _scrollTime = (_scrollTime + (float)delta) % (travel + 3.6f);
        float progress = Mathf.Clamp((_scrollTime - 1.8f) / travel, 0f, 1f);
        Content.Position = new Vector2(0, -Mathf.Round(progress * _overflow));
        ScrollMark.Position = new Vector2(bg.Size.X - 5f, BodyWindow.Position.Y
            + (BodyWindow.Size.Y - ScrollMark.Size.Y) * progress).Round();
    }

    public void SetText(string text, bool followMouse = true) {
        ShowTooltip(text, followMouse, Vector2.Zero);
    }

    public void SetAnchorPosition(Vector2 globalPosition) {
        FollowMouse = false;
        _manualAnchorPosition = globalPosition;
        _positionDirty = true;
    }

    public void PreloadText(string text) {
        text ??= string.Empty;
        if (_lastText != text) {
            _lastText = text;
            int split = text.IndexOf('\n');
            string first = split > 0 ? text[..split].TrimEnd() : string.Empty;
            bool hasHeading = split < text.Length - 1 && IsStandaloneHeading(first, text);
            Heading.Text = hasHeading ? first : string.Empty;
            Description.Text = ExtractBuffIconTags(hasHeading ? text[(split + 1)..].TrimStart('\r', '\n') : text);
            RebuildBuffTooltipIcons();
            MarkLayoutDirty();
        }
        if (_layoutDirty) UpdateTooltipLayout();
    }

    private static bool IsStandaloneHeading(string first, string text) {
        if (first.Length == 0 || first.Contains(BuffIconTagPrefix, StringComparison.Ordinal)) return false;

        // A list of skill keywords has no overall heading. Keep the entries at the same level.
        const string outline = "[outline_size=0]";
        const string endOutline = "[/outline_size]";
        if (first.StartsWith(outline, StringComparison.Ordinal) && first.EndsWith(endOutline, StringComparison.Ordinal)) {
            if (text.Contains("\n\n" + outline, StringComparison.Ordinal)) return false;
            first = first[outline.Length..^endOutline.Length];
        }
        if (first.StartsWith("[b]", StringComparison.Ordinal)) return first.EndsWith("[/b]", StringComparison.Ordinal);
        const string endColor = "[/color]";
        return first.StartsWith("[color=", StringComparison.Ordinal) && first.EndsWith(endColor, StringComparison.Ordinal)
            && first.IndexOf(endColor, StringComparison.Ordinal) == first.Length - endColor.Length && first.Length < 80;
    }

    public void RefreshTextSizeFromSettings() {
        MarkLayoutDirty();
        if (Visible) {
            UpdateTooltipLayout();
            UpdateTooltipPosition();
        }
    }

    public void HideTooltip() {
        if (_pairedTip != null) {
            if (IsInstanceValid(_pairedTip)) _pairedTip.SetPartner(null);
            SetPartner(null);
        }
        if (!Visible || _hiding) return;
        _fadeTween?.Kill();
        _hiding = true;
        SetProcess(false);
        if (FadeOutDuration <= 0f || !IsInsideTree()) {
            Hide();
            return;
        }
        _fadeTween = CreateTween();
        _fadeTween.TweenProperty(this, "modulate:a", 0f, FadeOutDuration).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _fadeTween.TweenCallback(Callable.From(Hide));
    }

    public void ShowAtPosition(string text, Vector2 position) {
        ShowTooltip(text, false, position);
    }

    internal void PairWith(Tip other) {
        if (!IsInstanceValid(other) || !other.Visible || !Visible) return;
        other.SetPartner(this);
        SetPartner(other);
        other.UpdateTooltipPosition();
        UpdateTooltipPosition();
    }

    private void SetPartner(Tip partner) {
        if (_pairedTip == partner) return;
        _pairedTip = partner;
        // Only rewrap when the viewport cannot accommodate two full-width panels.
        if (GetViewport().GetVisibleRect().Size.X < 2f * (MaxAutoContentWidth + ContentPadding.X + Margin) + PairGap) {
            MarkLayoutDirty();
            if (partner != null) UpdateTooltipLayout();
        }
    }

    private void ShowTooltip(string text, bool followMouse, Vector2 anchor) {
        PreloadText(text);
        ShowPreloaded(followMouse, anchor);
    }

    public void ShowPreloaded(bool followMouse = true, Vector2? manualAnchorPosition = null) {
        if (string.IsNullOrWhiteSpace(_lastText)) { HideTooltip(); return; }
        EnsureTipLayerOrder();
        FollowMouse = followMouse;
        _manualAnchorPosition = manualAnchorPosition ?? Vector2.Zero;
        if (_layoutDirty) UpdateTooltipLayout();
        UpdateTooltipPosition();
        if (Visible && !_hiding) return;

        _fadeTween?.Kill();
        if (!Visible) {
            Modulate = Colors.White with { A = 0f };
            Accent.Scale = new Vector2(.12f, 1f);
            _scrollTime = 0f;
        }
        _hiding = false;
        Show();
        SetProcess(true);
        _fadeTween = CreateTween().SetParallel().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quart);
        _fadeTween.TweenProperty(this, "modulate:a", 1f, FadeInDuration);
        _fadeTween.TweenProperty(Accent, "scale:x", 1f, .22f);
    }

    private static float NaturalWidth(RichTextLabel label) {
        label.AutowrapMode = TextServer.AutowrapMode.Off;
        float width = label.GetContentWidth();
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return width + 2f;
    }

    private static float FitHeight(RichTextLabel label, float width) {
        label.Size = new Vector2(width, 1f);
        label.Size = new Vector2(width, label.GetContentHeight() + 2f);
        return label.Size.Y;
    }

    private void UpdateTooltipLayout() {
        int headingFont = UserSettings.ScaleTextFontSize(_sceneHeadingSize);
        Heading.AddThemeFontSizeOverride("normal_font_size", headingFont);
        Heading.AddThemeFontSizeOverride("bold_font_size", headingFont);
        Description.AddThemeFontSizeOverride("normal_font_size", UserSettings.ScaleTextFontSize(_sceneFontSize));
        Description.AddThemeFontSizeOverride("bold_font_size", UserSettings.ScaleTextFontSize(_sceneBoldFontSize));
        Description.AddThemeFontSizeOverride("italics_font_size", UserSettings.ScaleTextFontSize(_sceneItalicsFontSize));
        Description.AddThemeFontSizeOverride("bold_italics_font_size", UserSettings.ScaleTextFontSize(_sceneBoldItalicsFontSize));

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        Vector2 inset = (ContentPadding * .5f).Round();
        bool headed = Heading.Text.Length > 0;
        float width = MinContentWidth;
        if (FitMinWidthToText || width <= 0f) {
            float natural = NaturalWidth(Description);
            if (headed) natural = Math.Max(natural, NaturalWidth(Heading) + HeadingInset);
            float autoWidth = Mathf.Clamp(natural, MinAutoContentWidth, Math.Max(MinAutoContentWidth, MaxAutoContentWidth));
            width = Math.Max(width, autoWidth);
        }
        float panelLimit = viewport.X - 2f * Margin;
        if (IsInstanceValid(_pairedTip)) panelLimit = Mathf.Floor((panelLimit - PairGap) * .5f);
        width = Math.Max(1f, Math.Min(Mathf.Ceil(width), panelLimit - ContentPadding.X));
        float top = inset.Y;
        Heading.Visible = Rule.Visible = headed;
        if (headed) {
            Heading.Position = inset + new Vector2(HeadingInset, 0f);
            float height = FitHeight(Heading, Math.Max(1f, width - HeadingInset));
            Rule.Position = new Vector2(inset.X, top + height + 8f);
            Rule.Size = new Vector2(width, 1f);
            Rule.GetNode<Line2D>("Mark").Position = new Vector2(6, -8f - Mathf.Round(height * .5f));
            top = Rule.Position.Y + 11f;
        }
        float bodyHeight = FitHeight(Description, width);
        float available = Math.Max(1f, viewport.Y - 2f * Margin - top - inset.Y);
        BodyWindow.Position = new Vector2(inset.X, top);
        BodyWindow.Size = new Vector2(width, Math.Min(bodyHeight, available));
        Content.Position = Vector2.Zero;
        bg.Size = new Vector2(width + ContentPadding.X, top + BodyWindow.Size.Y + inset.Y);
        _overflow = bodyHeight - BodyWindow.Size.Y;
        _scrollTime = 0f;
        ScrollMark.Visible = _overflow > 0f;
        if (ScrollMark.Visible) {
            ScrollMark.Position = new Vector2(bg.Size.X - 5f, top);
            ScrollMark.Size = new Vector2(2f, BodyWindow.Size.Y * BodyWindow.Size.Y / bodyHeight);
        }
        PositionBuffTooltipIcons();
        _layoutDirty = false;
        _positionDirty = true;
    }

    private void UpdateTooltipPosition() {
        var viewport = GetViewport();
        Vector2 anchor = FollowMouse ? viewport.GetMousePosition() : _manualAnchorPosition;
        Vector2 bounds = viewport.GetVisibleRect().Size;
        Vector2 size = bg.Size;
        Vector2 pos = anchor + AnchorOffset;
        if (AnchorOffset.X < 0) pos.X -= size.X;
        if (AnchorOffset.Y < 0) pos.Y -= size.Y;
        pos.Y -= size.Y * AnchorHeightRatio;
        // Preserve explicit anchors. A pointer-following tip can flip to avoid covering its source.
        if (FollowMouse) {
            if (IsInstanceValid(_pairedTip) && _pairedTip.Visible && _pairedTip.FollowMouse)
                pos.X = PairedPositionX(anchor.X, bounds.X);
            else if (pos.X + size.X > bounds.X - Margin && anchor.X > bounds.X * .5f)
                pos.X = anchor.X - Math.Abs(AnchorOffset.X) - size.X;
            else if (pos.X < Margin && anchor.X < bounds.X * .5f)
                pos.X = anchor.X + Math.Abs(AnchorOffset.X);
            if (pos.Y + size.Y > bounds.Y - Margin && anchor.Y > bounds.Y * .5f)
                pos.Y = anchor.Y - Math.Abs(AnchorOffset.Y) - size.Y;
            else if (pos.Y < Margin && anchor.Y < bounds.Y * .5f)
                pos.Y = anchor.Y + Math.Abs(AnchorOffset.Y);
        }
        pos.X = Mathf.Clamp(pos.X, Margin, Math.Max(Margin, bounds.X - size.X - Margin));
        pos.Y = Mathf.Clamp(pos.Y, Margin, Math.Max(Margin, bounds.Y - size.Y - Margin));
        Position = pos.Round();
        _positionDirty = false;
    }

    private float PairedPositionX(float pointer, float width) {
        // Keep the buff on the left and the character on the right, even when both flip.
        Tip left = AnchorOffset.X < 0 ? this : _pairedTip;
        Tip right = left == this ? _pairedTip : this;
        float leftX = pointer - Math.Abs(left.AnchorOffset.X) - left.PanelSize.X;
        float rightX = pointer + Math.Abs(right.AnchorOffset.X);
        if (leftX >= Margin && rightX + right.PanelSize.X <= width - Margin)
            return this == left ? leftX : rightX;

        float total = left.PanelSize.X + PairGap + right.PanelSize.X;
        float start = pointer < width * .5f ? rightX : leftX + left.PanelSize.X - total;
        start = Mathf.Clamp(start, Margin, Math.Max(Margin, width - Margin - total));
        return this == left ? start : start + left.PanelSize.X + PairGap;
    }

    private string ExtractBuffIconTags(string text)
    {
        _buffIconPlacements.Clear();
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var cleaned = new StringBuilder(text.Length);
        int visibleCharacterIndex = 0;
        for (int i = 0; i < text.Length;)
        {
            if (text.IndexOf(BuffIconTagPrefix, i, StringComparison.Ordinal) == i)
            {
                int nameStart = i + BuffIconTagPrefix.Length;
                int tagEnd = text.IndexOf(BuffIconTagSuffix, nameStart, StringComparison.Ordinal);
                if (tagEnd > nameStart)
                {
                    string nameText = text.Substring(nameStart, tagEnd - nameStart);
                    if (Enum.TryParse(nameText, out Buff.BuffName buffName))
                        _buffIconPlacements.Add(
                            new BuffIconPlacement(buffName, visibleCharacterIndex)
                        );

                    i = tagEnd + BuffIconTagSuffix.Length;
                    continue;
                }
            }

            if (TryReadBbcodeTag(text, i, out int tagLength))
            {
                cleaned.Append(text, i, tagLength);
                i += tagLength;
                continue;
            }

            cleaned.Append(text[i]);
            visibleCharacterIndex++;
            i++;
        }

        return cleaned.ToString();
    }

    private static bool TryReadBbcodeTag(string text, int startIndex, out int tagLength)
    {
        tagLength = 0;
        if (string.IsNullOrEmpty(text) || startIndex < 0 || startIndex >= text.Length)
            return false;
        if (text[startIndex] != '[')
            return false;

        int tagEnd = text.IndexOf(']', startIndex + 1);
        if (tagEnd <= startIndex)
            return false;

        tagLength = tagEnd - startIndex + 1;
        return true;
    }

    private void RebuildBuffTooltipIcons()
    {
        ClearBuffTooltipIcons();
        foreach (var placement in _buffIconPlacements)
        {
            var icon = Buff.CreateBuffTooltipIcon(placement.BuffName);
            if (icon == null)
                continue;

            icon.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            icon.Visible = false;
            icon.ZIndex = 1;
            icon.Size = new Vector2(BuffTooltipIconSourceSize, BuffTooltipIconSourceSize);
            icon.Scale = Vector2.One * (BuffTooltipIconSize / BuffTooltipIconSourceSize);
            Content.AddChild(icon);
            _buffTooltipIcons.Add(icon);
        }
    }

    private void ClearBuffTooltipIcons()
    {
        for (int i = 0; i < _buffTooltipIcons.Count; i++)
        {
            var icon = _buffTooltipIcons[i];
            if (IsUsableBuffTooltipIcon(icon))
            {
                try
                {
                    icon.Visible = false;
                    icon.QueueFree();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        _buffTooltipIcons.Clear();
    }

    private void PositionBuffTooltipIcons()
    {
        if (_buffTooltipIcons.Count == 0 || Description == null)
            return;

        float x = Description.Position.X + 1f;
        int count = Math.Min(_buffTooltipIcons.Count, _buffIconPlacements.Count);
        int totalCharacterCount = Math.Max(Description.GetTotalCharacterCount(), 1);
        int totalLineCount = Math.Max(Description.GetLineCount(), 1);
        for (int i = 0; i < count; i++)
        {
            var icon = _buffTooltipIcons[i];
            if (!IsUsableBuffTooltipIcon(icon))
                continue;

            try
            {
                int characterIndex = Math.Clamp(
                    _buffIconPlacements[i].CharacterIndex,
                    0,
                    totalCharacterCount - 1
                );
                int lineIndex = Math.Clamp(Description.GetCharacterLine(characterIndex), 0, totalLineCount - 1);
                float lineHeight = Math.Max(Description.GetLineHeight(lineIndex), BuffTooltipIconSize);
                float y =
                    Description.Position.Y
                    + Description.GetLineOffset(lineIndex)
                    + (lineHeight - BuffTooltipIconSize) * 0.5f;
                icon.Position = new Vector2(x, y);
                icon.Visible = true;
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private static bool IsUsableBuffTooltipIcon(ColorRect icon)
    {
        try
        {
            return icon != null && GodotObject.IsInstanceValid(icon);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    private void MarkLayoutDirty()
    {
        _layoutDirty = true;
        _positionDirty = true;
    }


    private void EnsureTipLayerOrder()
    {
        if (GetParent() is CanvasLayer layer && layer.Layer < TipLayerOrder)
            layer.Layer = TipLayerOrder;
    }
}
