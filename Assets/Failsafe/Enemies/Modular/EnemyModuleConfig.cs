using System;
using System.Collections.Generic;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    /// <summary>
    /// Base class for modular enemy configuration blocks serialized inside EnemyArchetypeConfig.
    /// Must store pure designer settings only — all mutable per-enemy runtime state is created inside Install().
    /// </summary>
    [Serializable]
    public abstract class EnemyModuleConfig
    {
        /// <summary>
        /// Deterministic installation order so designer ordering in the Inspector never breaks dependencies.
        /// Lower numbers install first (0: awareness, 10: sensors, 20: patrol, 30: chase, 40: primary attack, 50: tactical, 60: passive).
        /// </summary>
        public virtual int InstallOrder => 0;

        /// <summary>
        /// Human-readable display name shown in the custom Inspector and validation messages.
        /// </summary>
        public abstract string DisplayName { get; }

        /// <summary>
        /// Installs runtime services, states, and transitions for this enemy instance.
        /// </summary>
        public abstract void Install(EnemyGraphBuilder graph, EnemyContext context);

        /// <summary>
        /// Validates configuration values and optional prefab component requirements in the Editor.
        /// </summary>
        public virtual void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
        }
    }
}
