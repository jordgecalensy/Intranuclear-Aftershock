using UnityEngine;

namespace Failsafe.Enemies
{
    /// <summary>
    /// Minimal archetype metadata required by spawning, save/restore, health scope, and death corpse replacement.
    /// Allows both legacy Enemy_ScriptableObject and new modular EnemyArchetypeConfig to interoperate cleanly.
    /// </summary>
    public interface IEnemyArchetypeMetadata
    {
        string PersistenceArchetypeId { get; }
        string EnemyName { get; }
        float MaxHealth { get; }
        GameObject DummyPrefab { get; }
        string ConfigName { get; }
    }
}
