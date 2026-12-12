using System;
using System.Collections.Generic;
using Failsafe.Scripts.Configs;
using UnityEngine;

namespace Failsafe.Scripts.EffectSystem
{
    // Perks earned during a run, independently of the starting engineer build.
    public sealed class AcquiredPlayerPerks : IDisposable
    {
        private readonly GameConfig _config;
        private readonly IEffectApplicationService _effects;
        private readonly CharacterController _player;
        private readonly List<PerkDefinition> _perks = new();

        public IReadOnlyList<PerkDefinition> Perks => _perks.AsReadOnly();

        public AcquiredPlayerPerks(GameConfig config, IEffectApplicationService effects,
            CharacterController player)
        {
            _config = config;
            _effects = effects;
            _player = player;
        }

        public bool TryAdd(PerkDefinition perk)
        {
            if (perk == null || _player == null || _perks.Exists(p => p.Id == perk.Id) ||
                Resolve(perk.Id) != perk || !CanApply(perk))
                return false;

            Apply(perk);
            return true;
        }

        public List<string> CaptureIds()
        {
            return _perks.ConvertAll(perk => perk.Id);
        }

        public void Restore(IReadOnlyList<string> ids)
        {
            var restored = new List<PerkDefinition>();
            var unique = new HashSet<string>(StringComparer.Ordinal);
            if (ids != null)
            {
                foreach (string id in ids)
                {
                    PerkDefinition perk = Resolve(id);
                    if (perk == null || !unique.Add(id) || !CanApply(perk))
                        throw new InvalidOperationException($"Cannot restore acquired perk '{id}'.");
                    restored.Add(perk);
                }
            }

            Clear();
            foreach (PerkDefinition perk in restored)
                Apply(perk);
        }

        public void Dispose() => Clear();

        private PerkDefinition Resolve(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;
            PerkDefinition[] definitions = _config?.EngineerGenerationConfig?.PerkDefinitions;
            return definitions == null ? null : Array.Find(definitions, p => p != null && p.Id == id);
        }

        private bool CanApply(PerkDefinition perk)
        {
            EffectDefinition[] definitions = perk.EffectBundle?.Effects;
            if (_player == null || definitions == null || definitions.Length == 0)
                return false;
            EffectContext context = Context();
            foreach (EffectDefinition definition in definitions)
                if (definition == null || !definition.CanApply(context))
                    return false;
            return true;
        }

        private void Apply(PerkDefinition perk)
        {
            try
            {
                _effects.Apply(perk.EffectBundle, Context());
                _perks.Add(perk);
            }
            catch
            {
                _effects.Remove(perk.EffectBundle, Context());
                throw;
            }
        }

        private void Clear()
        {
            if (_player != null)
                foreach (PerkDefinition perk in _perks)
                    _effects.Remove(perk.EffectBundle, Context());
            _perks.Clear();
        }

        private EffectContext Context() => new EffectContext(_player.gameObject, _player,
            _player.transform.position, Vector3.up, _player.transform.forward);
    }
}
