using Godot;
using System;
using System.Text.RegularExpressions;

public partial class SkillCard {
    private RichTextLabel CardTiming => field ??= GetNode<RichTextLabel>("VisualTransform/SubViewport/TypeBadge/Timing");
    private TextureRect CardShade => field ??= ArtFrame.GetNode<TextureRect>("ArtShadeBottom");
    private StyleBoxFlat OwnerPlate => field ??= (StyleBoxFlat)CharacterName.GetThemeStylebox("normal");
    private string _lastHandText;
    private string _lastHandMarkup;

    private void SetHandBadge(bool numeric) {
        EnergyBadge.GetNode<TextureRect>("Orbit").Visible = numeric;
        EnergyBadge.GetNode<Panel>("CostSurface").Visible = !numeric;
        EnergyCost.OffsetRight = numeric ? 56 : 103;
        CharacterName.OffsetLeft = numeric ? 61 : 116;
        CharacterName.OffsetRight = CharacterName.OffsetLeft + (I18n.IsEnglishLocale() ? 78 : 54);
    }

    private static string HandIcon(string name, int size) =>
        $"[img={size}x{size}]res://asset/UI/CardFrame/{name}.svg[/img]";

    private void UpdateHandHeader(Skill skill) {
        SetHandBadge(skill == null || skill.CanBePlayed);
        bool hasTiming = skill != null && skill.CanBePlayed && !skill.IsStatusCard;
        bool repeat = hasTiming && skill.IsActionCard;
        CardTiming.Text = !hasTiming ? string.Empty : repeat
            ? HandIcon("Repeat", 16) + " " + I18n.Tr("ui.hand.turn_end", "每回合末")
            : HandIcon("Flash", 16) + " " + I18n.Tr("ui.hand.on_play", "打出时");
        TypeLabel.OffsetLeft = !hasTiming ? 0 : I18n.IsEnglishLocale() ? 108 : repeat ? 89 : 75;
        CharacterName.Visible = skill != null && !skill.IsStatusCard;
    }

    private string CardDescriptionText(Skill skill) {
        string original = skill.Description ?? string.Empty;
        if (I18n.IsEnglishLocale() || skill.IsStatusCard) return original;
        if (_lastHandText == original) return _lastHandMarkup;
        _lastHandText = original;
        _lastHandMarkup = FormatHandEffects(original);
        return _lastHandMarkup;
    }

    private static string FormatHandEffects(string original) {
        var lines = original.Split('\n');
        if (lines.Length > 3 || original.Contains('「')) return original;
        string[] plain = Array.ConvertAll(lines, line => HandColorTags().Replace(line, ""));
        if (plain.Length == 3 && HandBlock().Match(plain[0]) is { Success: true } first
            && plain[1] == "令下一位队友" + plain[0]) {
            lines[0] = EffectRow("Guard", "95dbff", first.Groups[1].Value, "格挡", "自身与下一位队友");
            return lines[0] + "\n" + FormatHandLine(plain[2], lines[2]);
        }
        for (int i = 0; i < lines.Length; i++) lines[i] = FormatHandLine(plain[i], lines[i]);
        return string.Join('\n', lines);
    }

    // Only rewrite whole lines with known targets. Conditional scopes and formulas stay intact.
    private static string FormatHandLine(string plain, string source) {
        Match match = HandEffect().Match(plain);
        if (!match.Success) return source;

        string target = match.Groups["target"].Value switch {
            "" => "自身",
            "目标" => "单个敌人",
            "所有目标" => "敌方全体",
            "选定的敌方目标" => "指定敌人",
            "随机1名目标" => "随机敌人",
            "友方全阵" => "全队",
            "选择的己方角色" => "指定友方",
            "生命最少队友" => "生命最低队友",
            "下一位队友" or "上一位队友" or "攻击目标" or "全部召唤物" => match.Groups["target"].Value,
            _ => null
        };
        if (target == null) return source;

        string value = match.Groups["value"].Value;
        string verb = match.Groups["verb"].Value;
        string unit = match.Groups["unit"].Value;
        string hint = match.Groups["hint"].Value;
        if (verb == "造成" && unit == "点伤害") {
            // The damage shown by the skill is already summed across all hits.
            if (!match.Groups["target"].Success) target = "";
            if (target == "全队") target = "己方全体";
            if (target == "单个敌人" && hint.Contains("加成")) target = "单体";
            return EffectRow("Strike", "ffac91", value, hint.EndsWith('段') ? "总伤害" : "伤害", target, hint);
        }
        if (unit == "点格挡" && verb is "获得" or "所有被敌人攻击锁定的角色各获得")
            return EffectRow("Guard", "95dbff", value, "格挡", verb == "获得" ? target : "被敌方攻击锁定", hint);
        if (hint.Length != 0) return source;

        return (verb, unit) switch {
            ("回复", "点生命") => EffectRow("Heal", "8ce9c0", value, "治疗", target),
            ("扣除", "点血量") => EffectRow("LifeLoss", "ff9395", "-" + value, "生命", target),
            ("获得", "点能量") => EffectRow("Energy", "ffe08a", "+" + value, "能量", target),
            ("增加" or "减少", "力量") => EffectRow("Power", "ffac91", (verb == "增加" ? "+" : "-") + value, "力量", target),
            ("增加" or "减少", "生存") => EffectRow("Survival", "80e3db", (verb == "增加" ? "+" : "-") + value, "生存", target),
            ("获得", "层虚弱") => EffectRow("Weaken", "d8afff", value, unit, target),
            ("获得", "层易伤") => EffectRow("Vulnerable", "ffac91", value, unit, target),
            ("获得", "层残影") => EffectRow("Afterimage", "b0bfff", value, unit, target),
            ("获得", "层隐身") => EffectRow("Stealth", "b0bfff", value, unit, target),
            ("获得", "层免疫") => EffectRow("Immunity", "9de2ee", value, unit, target),
            ("获得", "层嘲讽") => EffectRow("Taunt", "ffd095", value, unit, target),
            ("获得", "层额外抽牌") => EffectRow("Draw", "92d8f5", value, unit, target),
            ("抽", "张牌") => EffectRow("Draw", "92d8f5", value, "张牌", "", prefix: "抽 "),
            ("选择", "张手牌丢弃") => EffectRow("Discard", "f0b590", value, "张手牌", "自选", prefix: "弃 "),
            ("向手牌塞入", "张伤口") => EffectRow("Wound", "ff9395", value, unit, "加入手牌"),
            ("向抽牌堆塞入", "张伤口") => EffectRow("Wound", "ff9395", value, unit, "加入抽牌堆"),
            ("向弃牌堆塞入", "张伤口") => EffectRow("Wound", "ff9395", value, unit, "加入弃牌堆"),
            _ => source
        };
    }

    [GeneratedRegex(@"\[/?color(?:=[^\]]+)?\]")]
    private static partial Regex HandColorTags();
    [GeneratedRegex(@"^获得([0-9]+)点格挡\.$")]
    private static partial Regex HandBlock();
    [GeneratedRegex(@"^(?:[使令对](?<target>随机1名目标|[\u4e00-\u9fff]+?))?" +
        @"(?<verb>造成|获得|回复|增加|减少|扣除|抽|选择|向(?:手牌|抽牌堆|弃牌堆)塞入|所有被敌人攻击锁定的角色各获得)" +
        @"(?<value>[0-9]+)(?:\((?<hint>[0-9]+倍(?:生存|力量)加成(?:,[0-9]+段)?|[0-9]+段)\))?(?<unit>[\u4e00-\u9fff]+)\.$")]
    private static partial Regex HandEffect();

    private static string EffectRow(string icon, string color, string value, string effect, string target,
        string hint = "", string prefix = "") {
        string row = $"{HandIcon(icon, 19)} {prefix}[color=#{color}][font_size=22][b]{value}[/b][/font_size][/color] {effect}";
        if (target.Length > 0) row += $"  [color=#c0cad7][font_size=13]{target}[/font_size][/color]";
        if (hint.Length > 0) {
            string gap = target.Length + hint.Length + value.Length + effect.Length > 12 ? "\n      " : "  ";
            row += $"{gap}[color=#{color}][font_size=13]{hint}[/font_size][/color]";
        }
        return row;
    }

    private void FitHandDescription() {
        // Leave the title, timing and separator together; borrow height from the art before shrinking.
        const int bodyTop = 225, bodyBottom = 348, maxLift = 76;
        int required = Description.GetContentHeight() + Mathf.CeilToInt(Description.GetThemeStylebox("normal").GetMinimumSize().Y);
        int lift = Math.Clamp(required - (bodyBottom - bodyTop), 0, maxLift);
        Description.OffsetTop = bodyTop - lift;
        TopAccent.Position = new Vector2(19, 218 - lift);
        CardTiming.GetParent<Control>().Position = new Vector2(18, 186 - lift);
        NameLabel.Position = new Vector2(19, 151 - lift);
        int artHeight = 174 - lift;
        ArtFrame.OffsetBottom = 10 + artHeight;
        SkillPicture.OffsetBottom = artHeight;
        CardShade.OffsetBottom = artHeight;
        if (AutoAdjustDescriptionTextSize && required > bodyBottom - bodyTop + maxLift) AdjustDescriptionFont();
    }
}
