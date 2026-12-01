using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Services;
using UniTx.Core;
using UniTx.IoC;
using UniTx.Widgets;
using UnityEngine;
using UnityEngine.UI;

namespace ChromaPop.UI
{
    /// <summary>
    /// Audio, haptics, guided outline trace, and progress reset settings popup.
    /// </summary>
    public sealed class SettingsWidget : MonoBehaviour, IWidget, IInjectable
    {
        private const string PrivacyPolicyUrl = "https://txstudios.github.io/chroma-pop-asmr/privacy-policy.html";

        [SerializeField] private Slider _musicSlider;
        [SerializeField] private Slider _sfxSlider;
        [SerializeField] private Toggle _hapticsToggle;
        [SerializeField] private Toggle _traceToggle;
        [SerializeField] private Button _resetProgressButton;
        [SerializeField] private Button _privacyPolicyButton;
        [SerializeField] private Button _closeButton;

        private IColoringProgressService _progress;
        private IAudioCueService _audio;
        private IHapticsService _haptics;
        private CancellationTokenSource _cts;

        public GameObject GameObject => gameObject;
        public Transform Transform => transform;

        public void Inject(IResolver resolver)
        {
            _progress = resolver.Resolve<IColoringProgressService>();
            resolver.TryResolve(out _audio);
            resolver.TryResolve(out _haptics);
        }

        public void Initialize()
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());

            if (_musicSlider != null)
            {
                _musicSlider.SetValueWithoutNotify(_audio != null ? _audio.MusicVolume : 0.65f);
                _musicSlider.onValueChanged.AddListener(OnMusicChanged);
            }

            if (_sfxSlider != null)
            {
                _sfxSlider.SetValueWithoutNotify(_audio != null ? _audio.SfxVolume : 1f);
                _sfxSlider.onValueChanged.AddListener(OnSfxChanged);
            }

            if (_hapticsToggle != null)
            {
                _hapticsToggle.SetIsOnWithoutNotify(_progress == null || _progress.HapticsEnabled);
                _hapticsToggle.onValueChanged.AddListener(OnHapticsChanged);
            }

            if (_traceToggle != null)
            {
                _traceToggle.SetIsOnWithoutNotify(_progress == null || _progress.TracePhaseEnabled);
                _traceToggle.onValueChanged.AddListener(OnTraceChanged);
            }

            if (_resetProgressButton != null) _resetProgressButton.onClick.AddListener(OnResetProgress);
            if (_privacyPolicyButton != null) _privacyPolicyButton.onClick.AddListener(OnPrivacyPolicyTapped);
            if (_closeButton != null) _closeButton.onClick.AddListener(UniTask.UnityAction(CloseAsync, _cts.Token));
        }

        public void Reset()
        {
            if (_musicSlider != null) _musicSlider.onValueChanged.RemoveAllListeners();
            if (_sfxSlider != null) _sfxSlider.onValueChanged.RemoveAllListeners();
            if (_hapticsToggle != null) _hapticsToggle.onValueChanged.RemoveAllListeners();
            if (_traceToggle != null) _traceToggle.onValueChanged.RemoveAllListeners();
            if (_resetProgressButton != null) _resetProgressButton.onClick.RemoveAllListeners();
            if (_privacyPolicyButton != null) _privacyPolicyButton.onClick.RemoveAllListeners();
            if (_closeButton != null) _closeButton.onClick.RemoveAllListeners();

            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }

        private void OnMusicChanged(float val) => _audio?.SetMusicVolume(val);

        private void OnSfxChanged(float val) => _audio?.SetSfxVolume(val);

        private void OnHapticsChanged(bool enabled)
        {
            if (_progress != null) _progress.HapticsEnabled = enabled;
            _audio?.PlaySwatchClick();
            if (enabled) _haptics?.PulseSelection();
        }

        private void OnTraceChanged(bool enabled)
        {
            if (_progress != null) _progress.TracePhaseEnabled = enabled;
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
        }

        private void OnResetProgress()
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            _progress?.ResetAllProgress();
        }

        private void OnPrivacyPolicyTapped()
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            Application.OpenURL(PrivacyPolicyUrl);
        }

        private async UniTaskVoid CloseAsync(CancellationToken cToken)
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            await UniWidgets.PopAsync(cToken);
        }
    }
}
