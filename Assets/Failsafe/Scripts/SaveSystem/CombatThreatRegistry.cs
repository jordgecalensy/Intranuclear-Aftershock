using System;
using System.Collections.Generic;

namespace Failsafe.Scripts.SaveSystem
{
    /// <summary>
    /// Any threat source (not necessarily registered in EnemyRuntimeRegistry) that can block run checkpoints.
    /// </summary>
    public interface ICombatThreatSource
    {
        bool IsThreatActive(out string reason);
    }

    /// <summary>
    /// Scene-scoped registry of dynamic combat threat sources evaluated by PlayerRunCheckpointSafetyPolicy.
    /// </summary>
    public sealed class CombatThreatRegistry
    {
        private readonly List<ICombatThreatSource> _sources = new List<ICombatThreatSource>();

        public int Count => _sources.Count;

        public IDisposable Register(ICombatThreatSource source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            if (!_sources.Contains(source))
                _sources.Add(source);

            return new Registration(this, source);
        }

        public bool Unregister(ICombatThreatSource source)
        {
            return source != null && _sources.Remove(source);
        }

        public bool HasActiveThreat(out string reason)
        {
            for (int i = _sources.Count - 1; i >= 0; i--)
            {
                ICombatThreatSource source = _sources[i];
                if (source == null)
                {
                    _sources.RemoveAt(i);
                    continue;
                }

                if (source.IsThreatActive(out reason))
                    return true;
            }

            reason = null;
            return false;
        }

        private sealed class Registration : IDisposable
        {
            private CombatThreatRegistry _registry;
            private ICombatThreatSource _source;

            public Registration(CombatThreatRegistry registry, ICombatThreatSource source)
            {
                _registry = registry;
                _source = source;
            }

            public void Dispose()
            {
                _registry?.Unregister(_source);
                _registry = null;
                _source = null;
            }
        }
    }
}
