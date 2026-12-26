using System;
using System.Collections.Generic;
using Failsafe.Enemies;
using UnityEngine;

namespace Failsafe.GameSceneServices.SpawnSystem
{
    /// <summary>
    /// Данные противника, которые используются системой спауна врагов
    /// </summary>
    public class SpawnCandidate : IEqualityComparer<SpawnCandidate>
    {
        public Guid Id { get; } = Guid.NewGuid();
        /// <summary>
        /// Имя противника
        /// </summary>
        public string Name { get; private set; }
        public string ArchetypeId { get; private set; }
        public GameObject EnemyPrefab { get; private set; }
        public IEnemyArchetypeMetadata ArchetypeMetadata { get; private set; }
        public Enemy_ScriptableObject EnemyConfig => ArchetypeMetadata as Enemy_ScriptableObject;
        /// <summary>
        /// Вес противика, определяет шанс появления
        /// </summary>
        public int Weight { get; private set; }
        /// <summary>
        /// На какой точке может спауниться противник
        /// </summary>
        public SpawnPointType SpawnPointType { get; private set; }

        public SpawnPoint[] SpecificSpawnPoints { get; private set; }

        public SpawnAgent SpawnAgent;

        public SpawnCandidate(
            string name,
            string archetypeId,
            GameObject enemyPrefab,
            IEnemyArchetypeMetadata archetypeMetadata,
            int weight,
            SpawnPointType spawnPointType,
            SpawnPoint[] specificSpawnPoints = null)
        {
            Name = name;
            ArchetypeId = archetypeId;
            EnemyPrefab = enemyPrefab;
            ArchetypeMetadata = archetypeMetadata;
            Weight = weight;
            SpawnPointType = spawnPointType;
            SpecificSpawnPoints = specificSpawnPoints?.Length > 0 ? specificSpawnPoints : null;
        }

        public bool Equals(SpawnCandidate x, SpawnCandidate y)
        {
            if (x == null || y == null) return false;
            return x.GetHashCode() == y.GetHashCode();
        }

        public int GetHashCode(SpawnCandidate obj)
        {
            return Id.GetHashCode();
        }
    }
}
