using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace Failsafe.Optimization
{
    public static class LoopVideoPool
    {
        // Group by playback behavior, not by the renderer or the object's name.
        public static (int Scene, VideoClip Clip, VideoTimeUpdateMode Clock, VideoTimeReference Reference,
            float Speed, bool Skip, bool Wait) KeyFor(VideoPlayer player)
        {
            return (player.gameObject.scene.handle, player.clip, player.timeUpdateMode, player.timeReference,
                player.playbackSpeed, player.skipOnDrop, player.waitForFirstFrame);
        }

        private static readonly Dictionary<(int, VideoClip, VideoTimeUpdateMode, VideoTimeReference,
            float, bool, bool), Stream> Streams = new();

        public static int ActiveStreamCount => Streams.Count;

        public static int ActiveOutputCount
        {
            get
            {
                int count = 0;
                foreach (Stream stream in Streams.Values)
                    count += stream.References;
                return count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Streams.Clear();

        internal static Stream Acquire(VideoPlayer source)
        {
            var key = KeyFor(source);
            if (!Streams.TryGetValue(key, out Stream stream))
            {
                var clip = key.Clip;
                if (clip.width == 0 || clip.height == 0 ||
                    clip.width > SystemInfo.maxTextureSize || clip.height > SystemInfo.maxTextureSize)
                    return null;

                var texture = new RenderTexture((int)clip.width, (int)clip.height, 0,
                    RenderTextureFormat.ARGB32) { name = $"Loop - {clip.name}" };
                if (!texture.Create())
                {
                    Object.Destroy(texture);
                    return null;
                }

                stream = new Stream(source, texture, () => Streams.Remove(key));
                Streams.Add(key, stream);
            }

            stream.AddReference();
            return stream;
        }

        internal sealed class Stream
        {
            private readonly VideoPlayer _player;
            private readonly Action _remove;
            private int _references;

            public RenderTexture Texture { get; }
            internal int References => _references;
            public event Action Failed;

            internal Stream(VideoPlayer source, RenderTexture texture, Action remove)
            {
                Texture = texture;
                _remove = remove;
                var host = new GameObject($"Shared loop - {source.clip.name}");
                if (host.scene != source.gameObject.scene)
                    SceneManager.MoveGameObjectToScene(host, source.gameObject.scene);

                _player = host.AddComponent<VideoPlayer>();
                _player.playOnAwake = false;
                _player.source = VideoSource.VideoClip;
                _player.clip = source.clip;
                _player.isLooping = true;
                _player.audioOutputMode = VideoAudioOutputMode.None;
                _player.timeUpdateMode = source.timeUpdateMode;
                _player.timeReference = source.timeReference;
                _player.playbackSpeed = source.playbackSpeed;
                _player.skipOnDrop = source.skipOnDrop;
                _player.waitForFirstFrame = source.waitForFirstFrame;
                _player.renderMode = VideoRenderMode.RenderTexture;
                _player.targetTexture = texture;
                _player.errorReceived += OnError;
            }

            internal void AddReference() => _references++;

            internal void PlayIfNeeded()
            {
                if (_references == 1)
                    _player.Play();
            }

            private void OnError(VideoPlayer player, string error)
            {
                Debug.LogWarning($"Shared playback failed for {player.clip.name}. {error}", player);
                Failed?.Invoke();
            }

            internal void Release()
            {
                if (--_references != 0)
                    return;

                _remove();
                if (_player != null)
                {
                    _player.errorReceived -= OnError;
                    _player.Stop();
                    _player.targetTexture = null;
                    Object.Destroy(_player.gameObject);
                }
                Texture.Release();
                Object.Destroy(Texture);
            }
        }
    }
}
