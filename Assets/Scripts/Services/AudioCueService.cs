using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UniTx.Audio;
using UniTx.Core;
using UniTx.IoC;
using UnityEngine;

namespace ChromaPop.Services
{
    public interface IAudioCueService
    {
        void RegisterConfig(string key, UniAudioConfig config);
        void StartMusic(CancellationToken cToken = default);
        void PlaySwatchClick();
        void PlayRegionPop(int regionIndex);
        void PlayLevelComplete();
        void PlayUnlockPen();
        void PlayTraceStep(float speedNormalized);
        void PlayMarkerStroke(float speedNormalized);
        void StopActiveStrokes();
        void SetMusicMuted(bool muted);
        void SetSfxMuted(bool muted);
        void SetMusicVolume(float volume);
        void SetSfxVolume(float volume);
        bool IsMusicMuted { get; }
        bool IsSfxMuted { get; }
        float MusicVolume { get; }
        float SfxVolume { get; }
    }

    /// <summary>
    /// Routes all BGM and ASMR tactile SFX strictly through UniTx.Audio.UniAudio.
    /// </summary>
    public sealed class AudioCueService : IAudioCueService, IInjectable, IInitializable
    {
        private readonly Dictionary<string, UniAudioConfig> _configs = new();
        private IColoringProgressService _progress;
        private float _lastMarkerCueTime;
        private float _lastTraceCueTime;
        private bool _musicStarted;

        public bool IsMusicMuted => UniAudio.IsInitialized && UniAudio.IsMusicMuted;
        public bool IsSfxMuted => UniAudio.IsInitialized && UniAudio.IsSfxMuted;
        public float MusicVolume => UniAudio.IsInitialized ? UniAudio.MusicVolume : 0.65f;
        public float SfxVolume => UniAudio.IsInitialized ? UniAudio.SfxVolume : 1f;

        public void Inject(IResolver resolver)
        {
            resolver.TryResolve(out _progress);
        }

        public void Initialize()
        {
            if (_progress == null || !UniAudio.IsInitialized) return;
            UniAudio.SetMusicVolume(0.65f);
            UniAudio.SetSfxVolume(1f);
        }

        public void RegisterConfig(string key, UniAudioConfig config)
        {
            if (string.IsNullOrEmpty(key) || config == null) return;
            _configs[key] = config;
        }

        public void StartMusic(CancellationToken cToken = default)
        {
            if (_musicStarted || !UniAudio.IsInitialized) return;
            if (_configs.TryGetValue("bgm_lofi_zen", out var bgm))
            {
                _musicStarted = true;
                UniAudio.PlayMusicAsync(bgm, 1.0f, cToken).Forget();
            }
        }

        public void PlaySwatchClick()
        {
            Play2DKey("sfx_swatch_click");
        }

        public void PlayRegionPop(int regionIndex)
        {
            Play2DKey("sfx_pop_region");
        }

        public void PlayLevelComplete()
        {
            Play2DKey("sfx_level_complete");
        }

        public void PlayUnlockPen()
        {
            Play2DKey("sfx_unlock_pen");
        }

        public void PlayTraceStep(float speedNormalized)
        {
            var now = Time.unscaledTime;
            var interval = Mathf.Lerp(0.32f, 0.16f, Mathf.Clamp01(speedNormalized));
            if (now - _lastTraceCueTime < interval) return;
            _lastTraceCueTime = now;
            Play2DKey("sfx_pencil_trace");
        }

        public void PlayMarkerStroke(float speedNormalized)
        {
            var now = Time.unscaledTime;
            var interval = Mathf.Lerp(0.34f, 0.17f, Mathf.Clamp01(speedNormalized));
            if (now - _lastMarkerCueTime < interval) return;
            _lastMarkerCueTime = now;
            Play2DKey("sfx_marker_loop");
        }

        public void StopActiveStrokes()
        {
            if (UniAudio.IsInitialized)
            {
                UniAudio.StopAllSfx();
            }
        }

        public void SetMusicMuted(bool muted)
        {
            if (UniAudio.IsInitialized) UniAudio.SetMuteMusic(muted);
        }

        public void SetSfxMuted(bool muted)
        {
            if (UniAudio.IsInitialized) UniAudio.SetMuteSfx(muted);
        }

        public void SetMusicVolume(float volume)
        {
            if (UniAudio.IsInitialized) UniAudio.SetMusicVolume(volume);
        }

        public void SetSfxVolume(float volume)
        {
            if (UniAudio.IsInitialized) UniAudio.SetSfxVolume(volume);
        }

        private void Play2DKey(string key)
        {
            if (!UniAudio.IsInitialized) return;
            if (_configs.TryGetValue(key, out var cfg) && cfg != null)
            {
                UniAudio.Play2D(cfg);
            }
        }
    }
}
