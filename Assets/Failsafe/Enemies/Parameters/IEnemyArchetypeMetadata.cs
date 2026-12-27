using UnityEngine;

namespace Failsafe.Enemies
{
    /// <summary>
    /// Minimal archetype metadata required by spawning, save/restore, health scope, and death corpse replacement.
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
