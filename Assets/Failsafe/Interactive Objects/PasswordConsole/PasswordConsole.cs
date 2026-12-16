using TMPro;
using UnityEngine;
using UnityEngine.Events;
using System.Collections;

public class PasswordConsole : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _passwordFieldTMP;
    [SerializeField] private string _password;

    private string _enteredPassword = null;

    public UnityEvent CorrectPassword;
    public UnityEvent WrongPassword;
    public void InputPassword(string symbol)
    {
        if (_enteredPassword != null && 
            _enteredPassword.Length == _password.Length) return;

        _enteredPassword += symbol[0];
        _passwordFieldTMP.text = _enteredPassword;

        if (_enteredPassword.Length != _password.Length) return;

        if (_enteredPassword == _password)
            CorrectPassword?.Invoke();
        else
            WrongPassword?.Invoke();
    }
    public void ClearPasswordField(float delay)
    {
        StartCoroutine(ClearPasswordFieldDelay(delay));
    }

    IEnumerator ClearPasswordFieldDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        _enteredPassword = string.Empty;
        _passwordFieldTMP.text = _enteredPassword;
    }

}
