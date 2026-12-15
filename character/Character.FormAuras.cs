using System.Collections.Generic;
using Godot;

public partial class Character {
    private Dictionary<Buff.BuffName, FormAuraVfx> _formAuras;

    private void RefreshFormAuras() {
        if (!IsInsideTree() || IsQueuedForDeletion())
            return;

        SyncFormAura(EndActionBuffs, Buff.BuffName.Demon, FormAuraVfx.Style.Demon);
        SyncFormAura(EndActionBuffs, Buff.BuffName.Sanctuary, FormAuraVfx.Style.Sanctuary);
        SyncFormAura(AttackBuffs, Buff.BuffName.Shadow, FormAuraVfx.Style.Shadow);
        SyncFormAura(EndActionBuffs, Buff.BuffName.Void, FormAuraVfx.Style.Void);
        SyncFormAura(SkillBuffs, Buff.BuffName.Echo, FormAuraVfx.Style.Echo);
    }

    private void SyncFormAura<T>(List<T> buffs, Buff.BuffName name, FormAuraVfx.Style style) where T : Buff {
        if (!WarmupMode && State != CharacterState.Dying && buffs != null) {
            foreach (var buff in buffs) {
                if (buff == null || buff.ThisBuffName != name || buff.Stack <= 0)
                    continue;

                _formAuras ??= new();
                if (!_formAuras.TryGetValue(name, out var aura) || !GodotObject.IsInstanceValid(aura))
                    _formAuras[name] = FormAuraVfx.Spawn(this, style);
                return;
            }
        }

        if (_formAuras != null && _formAuras.Remove(name, out var old) && GodotObject.IsInstanceValid(old)) {
            old.Hide();
            old.QueueFree();
        }
    }

    internal void PulseFormAura(Buff.BuffName name) {
        if (_formAuras != null && _formAuras.TryGetValue(name, out var aura) && GodotObject.IsInstanceValid(aura))
            aura.Pulse();
    }
}
