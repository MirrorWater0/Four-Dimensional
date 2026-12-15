using System.Linq;
using Godot;

/// <summary>F6: single hit, triple hit, then simultaneous impacts. No damage or battle state.</summary>
public partial class MagicAttackPreview : Node2D {
    public override void _Ready() {
        var echo = GetNode<Echo>("Party/Echo");
        var war = GetNode<Character>("Enemies/War");
        var evil = GetNode<Character>("Enemies/Evil");
        echo.IsPlayer = true;
        foreach (var actor in new Character[] { echo, war, evil }) {
            foreach (var child in actor.GetChildren().OfType<Control>())
                child.Visible = child is CharacterShadow;
            actor.CharacterShadow.ApplyCharacterColor(actor == echo
                ? CharacterPlateColors.EchoColor : new Color(0.81f, 0.31f, 0.32f));
        }

        if (OS.GetCmdlineUserArgs().Contains("--check-magic-attack")) {
            CheckAttackRouting();
            return;
        }

        var attack = new BasicAttack { OwnerCharater = echo };
        var loop = CreateTween().SetLoops();
        loop.TweenInterval(1.05);
        AddImpacts(loop, attack, [war], 1);
        loop.TweenInterval(0.82);
        AddImpacts(loop, attack, [evil], 3);
        loop.TweenInterval(0.82);
        AddImpacts(loop, attack, [war, evil], 1);
    }

    private static void AddImpacts(Tween loop, Skill attack, Character[] targets, int hits) {
        var sequence = new SwordSlashSequence(hits);
        for (int i = 0; i < hits; i++) {
            int index = i;
            loop.TweenInterval(i == 0 ? 0.30 : 0.10);
            loop.TweenCallback(Callable.From(() => {
                Skill.PlayAttackSound(attack.OwnerCharater);
                foreach (var target in targets)
                    attack.SpawnAttackHitEffect(target, sequence, index);
            }));
        }
    }

    private async void CheckAttackRouting() {
        var tree = GetTree();
        await ToSignal(tree.CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
        var echo = GetNode<Echo>("Party/Echo");
        var target = GetNode<Character>("Enemies/War");
        var skill = new BasicAttack { OwnerCharater = echo };
        var magicPlayer = AudioManager.Instance.GetNode<AudioStreamPlayer>("MagicAttackPlayer");
        var slashPlayer = AudioManager.Instance.GetNode<AudioStreamPlayer>("AttackPlayer");
        var attack = skill.AttackAnimation(target);
        bool impactOnly = !echo.GetParent().GetChildren().OfType<ColorRect>().Any()
            && !target.GetParent().GetChildren().OfType<ColorRect>().Any();
        await attack;
        bool magicSound = magicPlayer.Playing && !slashPlayer.Playing;
        bool burst = target.GetParent().GetChildren().OfType<ColorRect>()
            .Any(node => node.SceneFilePath == echo.MagicAttackEffect.ResourcePath);
        skill.OwnerCharater = target;
        await skill.AttackAnimation(echo);
        bool slashSound = slashPlayer.Playing;
        bool slash = echo.GetParent().GetChildren().OfType<SwordSlashVfx>().Any();
        await ToSignal(tree.CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        bool cleaned = !target.GetParent().GetChildren().OfType<ColorRect>().Any()
            && !echo.GetParent().GetChildren().Any(node => node is ColorRect or SwordSlashVfx);
        GD.Print($"[MagicAttackPreview] impact only={impactOnly}, Echo burst={burst}, default slash={slash}, cleanup={cleaned}");
        GD.Print($"[MagicAttackPreview] Echo sound={magicSound}, default slash sound={slashSound}");
        QueueFree();
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        tree.Quit(impactOnly && burst && magicSound && slash && slashSound && cleaned ? 0 : 1);
    }
}
