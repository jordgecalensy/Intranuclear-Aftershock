using UnityEngine;
using UnityEngine.Video;

namespace Failsafe.Optimization
{
    /// <summary>Opt-in playback for silent, synchronized loops on independent renderers.</summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VideoPlayer))]
    public sealed class SharedLoopVideo : MonoBehaviour
    {
        private VideoPlayer _source;
        private Renderer _renderer;
        private int _property;
        private MaterialPropertyBlock _original;
        private MaterialPropertyBlock _properties;
        private LoopVideoPool.Stream _stream;
        private bool _started;
        private bool _ownsSource;

        public static bool CanShare(VideoPlayer source)
        {
            return TryGetOutput(source, out _, out _);
        }

        private static bool TryGetOutput(VideoPlayer source, out Renderer output, out int property)
        {
            output = null;
            property = 0;
            if (source == null || !source.enabled || !source.playOnAwake || !source.isLooping ||
                source.source != VideoSource.VideoClip || source.clip == null ||
                source.clip.audioTrackCount != 0 || source.playbackSpeed <= 0f ||
                source.timeReference == VideoTimeReference.ExternalTime ||
                source.renderMode != VideoRenderMode.MaterialOverride ||
                source.GetComponents<VideoPlayer>().Length != 1)
                return false;

            output = source.targetMaterialRenderer;
            if (output == null)
                output = source.GetComponent<Renderer>();

            // External targets can be driven by other players or other object lifetimes.
            if (output == null || output.gameObject != source.gameObject ||
                output.sharedMaterials.Length != 1 || output.sharedMaterial == null)
                return false;

            string name = source.targetMaterialProperty;
            if (string.IsNullOrEmpty(name) || name == "<noninit>")
                name = "_MainTex";

            property = Shader.PropertyToID(name);
            return output.sharedMaterial.HasTexture(property);
        }

        private void OnEnable()
        {
            _source = GetComponent<VideoPlayer>();
            if (!TryGetOutput(_source, out _renderer, out _property))
                return;

            _ownsSource = true;
            _source.enabled = false;
            if (_started)
                Bind();
        }

        private void Start()
        {
            // Wait until the scene is loaded before placing its shared players.
            _started = true;
            if (_ownsSource)
                Bind();
        }

        private void Bind()
        {
            _stream = LoopVideoPool.Acquire(_source);
            if (_stream == null)
            {
                RestoreSource();
                return;
            }

            _original ??= new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_original);
            _properties ??= new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_properties);
            _properties.SetTexture(_property, _stream.Texture);
            _renderer.SetPropertyBlock(_properties);
            _stream.Failed += OnStreamFailed;
            _stream.PlayIfNeeded();
        }

        private void OnDisable() => RestoreSource();

        private void OnStreamFailed()
        {
            RestoreSource();
            if (_source != null && _source.isActiveAndEnabled && !_source.isPlaying)
                _source.Play();
        }

        private void RestoreSource()
        {
            if (_stream != null)
            {
                _stream.Failed -= OnStreamFailed;
                if (_renderer != null)
                    _renderer.SetPropertyBlock(_original.isEmpty ? null : _original);
                _stream.Release();
                _stream = null;
            }

            if (!_ownsSource)
                return;

            _ownsSource = false;
            if (_source == null)
                return;

            _source.enabled = true;
        }
    }
}
