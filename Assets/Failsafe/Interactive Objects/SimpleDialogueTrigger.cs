using Failsafe.UI.Curator;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class SimpleDialogueTrigger : MonoBehaviour
{
    private CuratorDialogueTrigger _curatorDialogueTrigger;

    private void Start()
    {
        if (GetComponent<CuratorDialogueTrigger>() != null)
            _curatorDialogueTrigger = GetComponent<CuratorDialogueTrigger>();
    }
    private void OnTriggerEnter(Collider other)
    {
        if (other.tag != "Player") return;
        _curatorDialogueTrigger.Play();
        gameObject.GetComponent<Collider>().enabled = false;
    }
}
