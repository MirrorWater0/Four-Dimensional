using System;
using System.Collections.Generic;

public partial class Battle {
    private sealed class CharacterRandomStreams {
        public int Seed { get; }
        public Random Intention { get; }
        public Random Target { get; }
        public Random Effect { get; }

        public CharacterRandomStreams(Battle battle, int seed) {
            Seed = seed;
            Intention = battle.CreateGameplayStream(HashSeed(seed, unchecked((int)0x13572468)));
            Target = battle.CreateGameplayStream(HashSeed(seed, unchecked((int)0x3F29A6B1)));
            Effect = battle.CreateGameplayStream(HashSeed(seed, unchecked((int)0x71C5D903)));
        }
    }

    // Only gameplay RNG is recorded. Visual variation (particles, trails, audio) stays live.
    private readonly Dictionary<int,int> _rollOffsets = new();
    internal Random CreateGameplayStream(int seed) => _record == null && _playback == null
        ? new Random(seed) : new GameplayRandom(this, seed);
    private bool AllRecordedRollsConsumed() {
        foreach (var (key, rolls) in _playback.Rolls)
            if (_rollOffsets.GetValueOrDefault(key) != rolls.Count) return false;
        return true;
    }
    private sealed class GameplayRandom(Battle battle, int seed) : Random {
        private readonly Random _source = new(seed);
        private double Roll(char kind, int min = 0, int max = 0) {
            if (battle._playback != null) {
                int index = battle._rollOffsets.GetValueOrDefault(seed);
                if (!battle._playback.Rolls.TryGetValue(seed, out var rolls) || index >= rolls.Count ||
                    rolls[index] is not {} roll || roll.Kind != kind || roll.Min != min || roll.Max != max) {
                    battle.StopReplay("回放中止：战斗随机选择与原局不一致");
                    throw new InvalidOperationException("随机记录不匹配");
                }
                battle._rollOffsets[seed] = index + 1;
                return roll.Value;
            }
            double value = kind switch {
                'n' => _source.Next(), 'm' => _source.Next(max), 'r' => _source.Next(min, max),
                'f' => _source.NextSingle(), _ => _source.NextDouble()
            };
            if (battle._record is {} data) {
                if (!data.Rolls.TryGetValue(seed, out var rolls)) data.Rolls[seed] = rolls = new();
                rolls.Add(new(kind, min, max, value));
            }
            return value;
        }
        public override int Next() => (int)Roll('n');
        public override int Next(int maxValue) => (int)Roll('m', max: maxValue);
        public override int Next(int minValue, int maxValue) => (int)Roll('r', minValue, maxValue);
        public override double NextDouble() => Roll('d');
        public override float NextSingle() => (float)Roll('f');
    }

    private readonly Dictionary<Character, CharacterRandomStreams> _characterRandomStreams = new();
    private readonly Dictionary<string, int> _characterRandomSpawnCounts = new();
    private Random _playerSummonPositionRandom;
    private Random _enemySummonPositionRandom;

    public Random GetEnemyIntentionRandom(EnemyCharacter enemy) => GetCharacterRandomStreams(enemy).Intention;

    public Random GetTargetRandom(Character character) => GetCharacterRandomStreams(character).Target;

    public Random GetEffectRandom(Character character) => GetCharacterRandomStreams(character).Effect;

    private CharacterRandomStreams GetCharacterRandomStreams(Character character) {
        ArgumentNullException.ThrowIfNull(character);
        if (_characterRandomStreams.TryGetValue(character, out var streams))
            return streams;

        // Capture identity at spawn; later movement and other actors' random draws cannot change it.
        string key = character is PlayerCharacter player
            ? $"player:{player.CharacterIndex}"
            : $"{(character.IsPlayer ? "player" : "enemy")}:{character.GetType().FullName}:{character.PositionIndex}";
        if (character is SummonCharacter { Summoner: { } summoner })
            key = $"summon:{GetCharacterRandomStreams(summoner).Seed}:{key}";

        int spawnIndex = _characterRandomSpawnCounts.GetValueOrDefault(key);
        _characterRandomSpawnCounts[key] = spawnIndex + 1;
        streams = new CharacterRandomStreams(this, HashSeed(GetBattleBaseSeed(), StableStringHash(key), spawnIndex));
        _characterRandomStreams[character] = streams;
        return streams;
    }

    private Random GetSummonPositionRandom(bool isPlayer) {
        if (isPlayer)
            return _playerSummonPositionRandom ??= CreateBattleRandom(unchecked((int)0x26D8B451));

        return _enemySummonPositionRandom ??= CreateBattleRandom(unchecked((int)0x694F0C27));
    }

    private void InitializeBattleRandomStreams() {
        _characterRandomStreams.Clear();
        _characterRandomSpawnCounts.Clear();
        _playerSummonPositionRandom = null;
        _enemySummonPositionRandom = null;
    }
}
