using System;
using System.Collections.Generic;
using UnityEngine;

namespace Failsafe.UI.MainMenuNew
{
    [CreateAssetMenu(fileName = "LoadingTips", menuName = "Aftershock/UI/Loading Tips")]
    public sealed class LoadingTipPool : ScriptableObject
    {
        [SerializeField, Min(0.5f)] private float _rotationInterval = 5f;
        [SerializeField, TextArea(2, 4)] private string[] _tips = Array.Empty<string>();

        public float RotationInterval => Mathf.Max(0.5f, _rotationInterval);
        public IReadOnlyList<string> Tips => _tips;
    }
}
