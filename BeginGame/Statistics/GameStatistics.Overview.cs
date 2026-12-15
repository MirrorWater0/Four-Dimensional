using System;
using System.Linq;
using Godot;

public partial class GameStatistics {
    private const int TrendLimit = 12;
    private static readonly Color Silver = VoyagePalette.Silver;
    private static readonly Color Ink = new("edf3f7");
    private Control Overview => field ??= GetNode<Control>("CenterPanel/Overview");
    private Control Detail => field ??= GetNode<Control>("CenterPanel/Detail");
    private Font DisplayFont => GetNode<Label>("CenterPanel/Sidebar/ArchiveTitle").GetThemeFont("font");
    private Tween _overviewTween;

    private static string OutcomeText(RunHistoryRecord record) => record.Victory
        ? I18n.Tr("ui.common.victory", "胜利") : I18n.Tr("ui.common.defeat", "战败");

    private static Color OutcomeColor(RunHistoryRecord record) => record.Victory ? VoyagePalette.Victory : VoyagePalette.Defeat;

    private Label ArchiveLabel(Control parent, string text, Rect2 bounds, int size, Color color, bool display = false) {
        var label = CreateLabel(text, size, color);
        label.Position = bounds.Position;
        label.Size = bounds.Size;
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        if (display) label.AddThemeFontOverride("font", DisplayFont);
        parent.AddChild(label);
        return label;
    }

    private void BuildOverview() {
        _overviewTween?.Kill();
        ClearChildren(Overview);
        _overviewTween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        var records = GetHistoryRecords();
        int wins = records.Count(item => item.Victory);
        long seconds = records.Sum(item => Math.Max(0L, item.SessionPlaySeconds));
        AddTotal("Runs", 0, 170, I18n.Tr("ui.archive.total", "累计航行"), records.Count, Ink);
        AddTotal("Wins", 190, 160, I18n.Tr("ui.archive.wins", "胜利场次"), wins, Ink);
        AddTotal("Rate", 372, 184, I18n.Tr("ui.archive.rate", "胜率"),
            records.Count == 0 ? 0 : 100d * wins / records.Count, VoyagePalette.Victory,
            value => records.Count == 0 ? "—" : $"{value:0.#}%");
        AddTotal("Time", 575, 310, I18n.Tr("ui.archive.time", "累计时长"), seconds, Ink,
            value => FormatArchiveDuration((long)Math.Round(value)));
        if (records.Count == 0) return;

        ArchiveLabel(Overview, I18n.Tr("ui.archive.trend", "近期航行 · 经过节点"), new Rect2(904, 0, 360, 26), 16, Silver);
        var current = ArchiveLabel(Overview, "", new Rect2(1162, 0, 98, 26), 19, Ink, true);
        current.Name = "CurrentNodes";
        current.HorizontalAlignment = HorizontalAlignment.Right;
        int first = Math.Max(0, records.Count - TrendLimit);
        int peak = Math.Max(1, records.Skip(first).Max(record => record.NodesVisited));
        for (int i = first; i < records.Count; i++) {
            var record = records[i];
            int index = i;
            var button = new Button {
                Name = "Trend_" + i, Flat = true, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                Position = new Vector2(904 + 30 * (i - first), 30), Size = new Vector2(30, 65),
                TooltipText = I18n.Format("ui.archive.entry", "航行 {number}　·　{outcome}　·　{nodes} 个节点",
                    ("number", record.RunIndex.ToString("000")), ("outcome", OutcomeText(record)), ("nodes", record.NodesVisited)),
            };
            button.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            button.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.12f) });
            button.Pressed += () => SelectArchiveRecord(index);
            Overview.AddChild(button);
            float height = Math.Max(3f, 52f * record.NodesVisited / peak);
            var bar = new ColorRect {
                Name = "Bar", Color = OutcomeColor(record), MouseFilter = Control.MouseFilterEnum.Ignore,
                Size = new Vector2(9, height), Position = new Vector2(10, 55 - height),
                PivotOffset = new Vector2(0, height), Scale = new Vector2(1, 0),
            };
            button.AddChild(bar);
            button.AddChild(new ColorRect {
                Name = "Marker", Color = Ink, MouseFilter = Control.MouseFilterEnum.Ignore,
                Size = new Vector2(15, 2), Position = new Vector2(7, 61),
            });
            _overviewTween.TweenProperty(bar, "scale:y", 1f, 0.56).SetDelay(0.18 + (i - first) * 0.05);
        }
    }

    private void AddTotal(string name, int x, int width, string caption, double value, Color color,
        Func<double, string> format = null) {
        format ??= number => number.ToString("0");
        ArchiveLabel(Overview, caption, new Rect2(x, 0, width, 26), 16, Silver);
        var label = ArchiveLabel(Overview, format(0), new Rect2(x, 26, width, 54), name == "Rate" ? 40 : 32, color, true);
        label.Name = name;
        _overviewTween.TweenMethod(Callable.From<double>(current => label.Text = format(current)),
            0d, value, 0.95).SetDelay(0.10 + x * 0.0003);
    }

    private void SelectArchiveRecord(int index) {
        if (_isSwitchingHistoryPage || index == _selectedHistoryIndex) {
            RefreshArchiveSelection();
            return;
        }
        HideTooltip();
        PlayHistoryPageSwitch(index, Math.Sign(index - _selectedHistoryIndex));
    }
}
