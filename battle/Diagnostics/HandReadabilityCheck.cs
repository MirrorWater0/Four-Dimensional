using Godot;
using System;
using System.Linq;

// Run tools/HandReadabilityCheck.tscn to verify recycled hand slots without writing player settings.
public partial class HandReadabilityCheck : Control {
    private readonly PackedScene _scene = GD.Load<PackedScene>("res://battle/UIScene/Reward/SkillCard.tscn");

    private SkillCard MakeCard(int fontSize) {
        var card = _scene.Instantiate<SkillCard>();
        int adjustment = UserSettings.ScaleTextFontSize(16) - 16;
        card.Description.AddThemeFontSizeOverride("normal_font_size", fontSize - adjustment);
        AddChild(card);
        card.SetHoverUiEnabled(false);
        card.Button.MouseFilter = MouseFilterEnum.Ignore;
        return card;
    }

    private int CheckCatalog(string locale, int fontSize) {
        TranslationServer.SetLocale(locale);
        var card = MakeCard(fontSize);
        int count = 0, iconCards = 0, overflow = 0, minSize = fontSize;
        foreach (SkillID id in Enum.GetValues<SkillID>().Distinct().Where(Skill.IsSkillRegistered)) {
            var skill = Skill.GetSkill(id);
            skill.SetPreviewStats(4, 3, 3);
            card.SetSkill(skill);
            var label = card.Description;
            bool hasIcons = label.Text.Contains("[img=");
            if (hasIcons) iconCards++;
            if (locale == "en" || skill.IsStatusCard || skill.Description.Contains('「')) {
                if (label.Text != skill.Description)
                    throw new InvalidOperationException($"Unexpected description rewrite: {id}");
            } else if (!UserSettings.UseFormulaCardDescriptions) {
                string text = label.GetParsedText();
                if (id == SkillID.BloodforgedGuard && (!label.Text.Contains("Guard.svg") || !label.Text.Contains("Wound.svg")
                    || !text.Contains("2倍生存加成") || !text.Contains("全队") || !text.Contains("加入手牌")))
                    throw new InvalidOperationException($"Missing guard or wound details: {text}");
                if (id == SkillID.EchoPuncture && (!text.Contains("总伤害") || !text.Contains("2段") || !text.Contains("攻击目标")))
                    throw new InvalidOperationException($"Missing multi-hit details: {text}");
                if (id == SkillID.RequiemBloom && (!text.Contains("自选") || !text.Contains("张手牌")))
                    throw new InvalidOperationException($"Missing discard choice: {text}");
            }
            int height = label.GetContentHeight();
            minSize = Math.Min(minSize, label.GetThemeFontSize("normal_font_size"));
            if (height + label.GetThemeStylebox("normal").GetMinimumSize().Y > label.Size.Y
                || card.NameLabel.Position.Y < 65 || label.Text.Length == 0 && skill.Description?.Length > 0) {
                GD.PrintErr($"{locale}/{fontSize}: {id} height={height} box={label.Size.Y}");
                overflow++;
            }
            count++;
        }
        card.SetSkill(Skill.GetSkill(SkillID.BasicAttack));
        if (card.Description.GetThemeFontSize("normal_font_size") != fontSize || card.Description.OffsetTop != 225)
            throw new InvalidOperationException("Reused card did not recover its short-text layout.");
        card.Free();
        GD.Print($"MEASURE {locale}/{fontSize}: {count}, overflow={overflow}, smallest={minSize}, iconCards={iconCards}");
        return overflow;
    }

    public override async void _Ready() {
        try {
            UserSettings.EnsureLoaded();
            _ = I18n.Tr("ui.hand.on_play");
            string locale = TranslationServer.GetLocale();
            int overflow = 0;
            foreach (string lang in new[] { "zh_CN", "en" })
                foreach (int size in new[] { 14, 16, 19, 22 })
                    overflow += CheckCatalog(lang, size);
            TranslationServer.SetLocale(locale);
            if (DisplayServer.GetName() != "headless") {
                GetWindow().Size = new Vector2I(1920, 1080);
                RenderingServer.SetDefaultClearColor(new Color("10141c"));
                if (GetNodeOrNull<CanvasLayer>("/root/MouseTrail") is { } trail) trail.Visible = false;
                SkillID[] samples = [SkillID.BloodforgedGuard, SkillID.QuietVeil, SkillID.EchoPuncture,
                    SkillID.TerminateLight, SkillID.RequiemBloom, SkillID.NightingaleEnergy, SkillID.HarmonicBarrier,
                    SkillID.ShockWave, SkillID.NightwovenBarrier, SkillID.AfterimageWard, SkillID.ReNewedSpirit,
                    SkillID.TauntingGuard, SkillID.EchonicResonance, SkillID.WoundStatus];
                for (int i = 0; i < samples.Length; i++) {
                    var card = MakeCard(16);
                    card.Position = new Vector2(28 + i % 7 * 266, 40 + i / 7 * 402);
                    var skill = Skill.GetSkill(samples[i]);
                    skill.SetPreviewStats(4, 3, 3);
                    if (Skill.TryGetPlayerCharacterKey(samples[i], out var key) || samples[i] == SkillID.BasicAttack) {
                        string owner = samples[i] == SkillID.BasicAttack ? "Kasiya" : key.ToString();
                        card.PreviewCharacterKey = owner;
                        card.PreviewCharacterName = I18n.Tr($"character.{owner.ToLowerInvariant()}.name", owner);
                    }
                    card.SetSkill(skill);
                }
                for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("res://tmp"));
                using var frame = GetViewport().GetTexture().GetImage();
                using var panel = frame.GetRegion(new Rect2I(0, 0, 1920, 852));
                if (panel.SavePng("res://tmp/hand_readability_check.png") != Error.Ok)
                    throw new InvalidOperationException("Could not save preview.");
            }
            GetTree().Quit(overflow == 0 ? 0 : 1);
        } catch (Exception ex) {
            GD.PrintErr(ex);
            GetTree().Quit(1);
        }
    }
}
