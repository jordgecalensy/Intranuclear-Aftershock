using Failsafe.Items;
using Failsafe.Player.View;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;
using VContainer;
using VContainer.Unity;

public class Circular : IUsable, ITickable
{
    [Inject] Camera _playerCam;

    private Item _item;
    private CircularData _data;
    private IEffectApplicationService _effects;
    private InputHandler _inputHandler;
    private Animator _animator;
    private ParticleSystem _particle;

    private bool _parseItemWorked = false;

    private int _isCircularAttackingId = Animator.StringToHash("IsCircularAttacking");
    private string _angleToolState = "Angle_Tool_State";
    private string _angleToolSpeed = "Angle_Tool_Speed";

    private float _durationWork = 0;
    public Circular(
        CircularData data, 
        IEffectApplicationService effects, 
        InputHandler inputHandler,
        PlayerView playerView)
    {
        _data = data;
        _effects = effects;
        _inputHandler = inputHandler;
        _animator = playerView.Animator;
    }
    public void Tick()
    {
        if (!_parseItemWorked) return;
        if (_durationWork < 0) 
        {
            _durationWork = 0;
        }
        else if (_durationWork > _data.CircularStages[_data.CircularStages.Count - 1].StageDuration)
            _durationWork = _data.CircularStages[_data.CircularStages.Count - 1].StageDuration;

        if (_inputHandler.AttackTrigger.IsTriggered && _durationWork < _data.CircularStages[_data.CircularStages.Count - 1].StageDuration)
        {
            _durationWork += Time.deltaTime * _data.TimeChargeModifier;

            _animator.SetBool(_isCircularAttackingId, true);
            SoundUtils3D.SetParameter(_item.gameObject, _angleToolState, 2f);
        }
        else if (!_inputHandler.AttackTrigger.IsTriggered && _durationWork > 0)
        {
            _durationWork -= Time.deltaTime * _data.TimeDischargeModifier;

            _animator.SetBool(_isCircularAttackingId, false);
            SoundUtils3D.SetParameter(_item.gameObject, _angleToolState, 1f);
            SoundUtils3D.Stop(_item.gameObject.transform.GetChild(0).gameObject);
            if (_particle.isPlaying)
                _particle.Stop();
        }

        SoundUtils3D.SetParameter(_item.gameObject, _angleToolSpeed, _durationWork / 3);
    }
    public ItemUseResult Use()
    {
        SoundUtils3D.Play(_item.gameObject, _item.ItemData.EmptyUseSFX);
        TryDamageDealing(Raycast());
        return new ItemUseResult() { ItemStateAfterUse = ItemState.Hold, UsageType = UsageType.HoldToUse };
    }
    private void TryDamageDealing(RaycastHit hit)
    {
        if (hit.collider == null) 
        {
            SoundUtils3D.Stop(_item.gameObject.transform.GetChild(0).gameObject);
            if (_particle.isPlaying)
                _particle.Stop();
            return;
        }
        if (!_particle.isPlaying)
        {
            _particle.Play();
        }
        
        SoundUtils3D.Play(_item.gameObject.transform.GetChild(0).gameObject, _item.ItemData.UseSFX);

        if (_effects == null)
        {
            Debug.LogError("[Circular] IEffectApplicationService is null.");
            return;
        }

        EffectBundle bundle = new EffectBundle();
        foreach (var CircularStage in _data.CircularStages)
        {
            if(_durationWork <= CircularStage.StageDuration)
            {
                if (CircularStage.EffectBundle == null)
                {
                    Debug.LogWarning("[Circular] EffectBundle is not assigned.", _item);
                    break;
                }
                bundle = CircularStage.EffectBundle;
                break;
            }
        }

        Vector3 direction = hit.point - _playerCam.transform.position;

        if (direction.sqrMagnitude <= 0.0001f)
            direction = _playerCam.transform.forward;

        var context = new EffectContext(
                _item.gameObject,
                hit.collider,
                hit.point,
                hit.normal,
                direction,
                1f);
        _effects.Apply(bundle, context);
    }
    private RaycastHit Raycast()
    {
        Ray ray = _playerCam.ScreenPointToRay(Input.mousePosition);

        LayerMask mask = _item.ItemData.UseMask;
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, _item.ItemData.UseRange, mask))
        {
            Debug.Log("Object ahead: " + hit.collider.name);
            return hit;
        }
        Debug.Log("No Object!");
        return hit;
    }
    public ItemUseResult AltMode()
    {
        return new ItemUseResult() { ItemStateAfterUse = ItemState.Hold, UsageType = UsageType.ClickToUse };
    }
    public void ParseItem(Item item_object)
    {
        _item = item_object;
        _particle = _item.gameObject.transform.GetChild(1)?.GetComponent<ParticleSystem>();
        _parseItemWorked = true;
    }
    public void GetItemUseDelays(out float startDelay, out float useDelay, out float startAltUseDelay, out float altUseDelay)
    {
        if (_item == null || _item.ItemData == null)
        {
            startDelay = 0f;
            useDelay = 0f;
            startAltUseDelay = 0f;
            altUseDelay = 0f;
            return;
        }

        startDelay = Mathf.Max(0f, _item.ItemData.StartUseDelay);
        useDelay = Mathf.Max(0f, _item.ItemData.UseDelay);
        startAltUseDelay = Mathf.Max(0f, _item.ItemData.StartAltUseDelay);
        altUseDelay = Mathf.Max(0f, _item.ItemData.UseAltDelay);
    }
}
