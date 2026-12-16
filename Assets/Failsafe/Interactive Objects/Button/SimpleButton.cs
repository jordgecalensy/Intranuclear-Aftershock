using UnityEngine;
using UnityEngine.Events;

public class SimpleButton : Interactable
{
    public UnityEvent ButtonCalls;
    
    private Animator _animator;

    private void Start()
    {
        _animator = gameObject.GetComponent<Animator>();
    }
    protected override void Interact()
    {
        _animator?.SetTrigger("ActiveButton");
        ButtonCalls?.Invoke();
    }
}
