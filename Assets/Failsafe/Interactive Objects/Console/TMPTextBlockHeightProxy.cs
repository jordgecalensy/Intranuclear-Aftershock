using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(LayoutElement))]
public class TMPTextBlockHeightProxy : MonoBehaviour
{
    [SerializeField] private TMP_Text _text;          // дочерний TMP
    [SerializeField] private RectTransform _paddingSource; // опционально, если хочешь учитывать паддинги

    private LayoutElement _le;
    private bool _heightDirty;

    private void Awake()
    {
        _le = GetComponent<LayoutElement>();
        if (_text == null) _text = GetComponentInChildren<TMP_Text>(true);
    }

    private void OnEnable()
    {
        if (_text == null) return;

        _text.RegisterDirtyLayoutCallback(MarkHeightDirty);
        _heightDirty = true;
    }

    private void OnDisable()
    {
        if (_text != null)
            _text.UnregisterDirtyLayoutCallback(MarkHeightDirty);
    }

    private void MarkHeightDirty() => _heightDirty = true;

    private void LateUpdate()
    {
        if (!_heightDirty || _text == null) return;
        _heightDirty = false;

        // Measure once after layout changes, without regenerating the text mesh.
        float preferred = LayoutUtility.GetPreferredHeight(_text.rectTransform);
        if (preferred <= 0.001f)
            preferred = _text.preferredHeight;

        _le.preferredHeight = preferred;
        _le.minHeight = preferred;
    }
}
