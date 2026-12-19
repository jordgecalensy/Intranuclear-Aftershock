using Failsafe.UI.Curator;
using UnityEngine;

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
        gameObject.GetComponent<SimpleDialogueTrigger>().enabled = false;
    }
}
