using System.Collections.Generic;
using FMODUnity;
using UnityEngine;

public class EarthquakeEnvironmentZone : MonoBehaviour
{
    [SerializeField] private string _carryObjectsLayerName = "CarryObjects";
    [SerializeField] private string _destructibleLayerName = "DestructableByEarthquake";

    private readonly List<Rigidbody> _carryObjects = new();
    private readonly List<GameObject> _destructibleObjects = new();
    private readonly Collider[] _overlapResults = new Collider[256];

    private Collider[] _zoneColliders;
    private StudioEventEmitter _earthquakeEmitter;

    private int _carryLayer;
    private int _destructibleLayer;
    private int _scanMask;
    private int _activeEarthquakeCount;

    public IReadOnlyList<Rigidbody> CarryObjects => _carryObjects;
    public IReadOnlyList<GameObject> DestructibleObjects => _destructibleObjects;

    private void Awake()
    {
        _carryLayer = LayerMask.NameToLayer(_carryObjectsLayerName);
        _destructibleLayer = LayerMask.NameToLayer(_destructibleLayerName);
        _scanMask = (1 << _carryLayer) | (1 << _destructibleLayer);
        _zoneColliders = GetComponents<Collider>();
        _earthquakeEmitter = GetComponent<StudioEventEmitter>();
    }

    private void RegisterObject(Collider other)
    {
        Rigidbody body = other.attachedRigidbody;
        int layer = other.gameObject.layer;
        int bodyLayer = body != null ? body.gameObject.layer : layer;

        if (body != null && (layer == _carryLayer || bodyLayer == _carryLayer) &&
            !_carryObjects.Contains(body))
            _carryObjects.Add(body);

        if (layer == _destructibleLayer || bodyLayer == _destructibleLayer)
        {
            GameObject target = body != null ? body.gameObject : other.gameObject;
            if (!_destructibleObjects.Contains(target))
                _destructibleObjects.Add(target);
        }
    }

    public void CleanupNulls()
    {
        for (int i = _carryObjects.Count - 1; i >= 0; i--)
        {
            if (_carryObjects[i] == null)
                _carryObjects.RemoveAt(i);
        }

        for (int i = _destructibleObjects.Count - 1; i >= 0; i--)
        {
            if (_destructibleObjects[i] == null)
                _destructibleObjects.RemoveAt(i);
        }
    }

    public void RefreshObjects()
    {
        // The effect requests a fresh snapshot only when it needs one.
        _carryObjects.Clear();
        _destructibleObjects.Clear();

        if (_zoneColliders == null || _zoneColliders.Length == 0)
            return;

        for (int i = 0; i < _zoneColliders.Length; i++)
        {
            Collider zoneCollider = _zoneColliders[i];
            if (zoneCollider == null || !zoneCollider.enabled)
                continue;

            Bounds bounds = zoneCollider.bounds;
            int hitCount = Physics.OverlapBoxNonAlloc(
                bounds.center,
                bounds.extents,
                _overlapResults,
                Quaternion.identity,
                _scanMask,
                QueryTriggerInteraction.Collide);

            for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
            {
                Collider hit = _overlapResults[hitIndex];
                _overlapResults[hitIndex] = null;
                if (hit == null || hit.transform.IsChildOf(transform))
                    continue;

                RegisterObject(hit);
            }
        }
    }

    public void BeginEarthquakeAudio()
    {
        _activeEarthquakeCount++;

        if (_activeEarthquakeCount > 1)
            return;

        if (_earthquakeEmitter == null)
        {
            //Debug.LogWarning($"[EarthquakeEnvironmentZone] StudioEventEmitter not found on zone '{name}'.");
            return;
        }

        _earthquakeEmitter.Play();
        //Debug.Log($"[EarthquakeEnvironmentZone] Earthquake audio started for zone '{name}'.");
    }

    public void EndEarthquakeAudio()
    {
        _activeEarthquakeCount = Mathf.Max(0, _activeEarthquakeCount - 1);

        if (_activeEarthquakeCount > 0)
            return;

        if (_earthquakeEmitter == null)
            return;

        _earthquakeEmitter.Stop();
        //Debug.Log($"[EarthquakeEnvironmentZone] Earthquake audio stopped for zone '{name}'.");
    }
}
