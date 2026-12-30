using System.Linq;
using Failsafe.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class StasisGunPrefabTests
{
    [Test]
    public void InventoryGun_ProvidesItsOwnUsableAndShotSettings()
    {
        var data = AssetDatabase.LoadAssetAtPath<ItemData>(
            "Assets/Failsafe/Entites/Items/StasisGun/Data/Item/StasisGunItemData.asset");
        Assert.That(data.Type, Is.EqualTo(ItemType.StasisGun));
        var item = data.WorldItemPrefab;
        Assert.That(item.ItemData, Is.EqualTo(data));
        var gun = item.GetComponent<StasisGun>();
        Assert.That(gun, Is.Not.Null);
        Assert.That(item.GetComponents<MonoBehaviour>().OfType<IUsable>().Single(), Is.SameAs(gun));
        Assert.That(item.GetComponent<GunStrategyHolder>(), Is.Null);

        var serialized = new SerializedObject(gun);
        var muzzle = (Transform)serialized.FindProperty("_muzzlePoint").objectReferenceValue;
        Assert.That(muzzle.IsChildOf(item.transform), Is.True);
        var config = (StasisGunData)serialized.FindProperty("_config").objectReferenceValue;
        Assert.That(ProjectileSpawner.CanSpawn(config.ProjectilePrefab, config.ProjectileSpeed), Is.True);
        Assert.That(data.DefaultModeEffects, Is.Not.Null);
        Assert.That(data.AlternativeModeEffects, Is.Not.Null);
    }

    [Test]
    public void SpiderStrategy_HasSpawnableProjectile()
    {
        var strategy = AssetDatabase.LoadAssetAtPath<ProjectileStrategy>(
            "Assets/Failsafe/Enemies/Spider_Enemy/New Projectile Strategy.asset");
        var prefab = strategy.projectilePrefab.GetComponent<Projectile>();
        Assert.That(ProjectileSpawner.CanSpawn(prefab, strategy.stats.projectileSpeed), Is.True);
    }
}
