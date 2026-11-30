using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Services;
using ChromaPop.UI;
using UniTx.Core;
using UniTx.IoC;
using UniTx.Widgets;
using UnityEngine;

namespace ChromaPop.Bootstrap
{
    /// <summary>
    /// Entry-point bootstrapper orchestrating UniTx AppLoader steps and pushing HomeGalleryWidget.
    /// </summary>
    [RequireComponent(typeof(AppLoader))]
    public sealed class ChromaPopBootstrap : MonoBehaviour
    {
        [SerializeField] private AppLoader _appLoader;
        [SerializeField] private GameObject _splashOverlay;

        private CancellationTokenSource _cts;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            if (_appLoader == null) _appLoader = GetComponent<AppLoader>();
        }

        private void OnEnable()
        {
            if (_appLoader != null)
            {
                _appLoader.OnCompleted += HandleBootstrapCompleted;
                _appLoader.OnFailed += HandleBootstrapFailed;
            }
        }

        private void OnDisable()
        {
            if (_appLoader != null)
            {
                _appLoader.OnCompleted -= HandleBootstrapCompleted;
                _appLoader.OnFailed -= HandleBootstrapFailed;
            }
        }

        private void OnDestroy()
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }

        private void HandleBootstrapCompleted()
        {
            OpenHomeAsync().Forget();
        }

        private async UniTaskVoid OpenHomeAsync()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());

            try
            {
                if (IoCStatics.Resolver.TryResolve<IAudioCueService>(out var audio))
                {
                    audio.StartMusic(_cts.Token);
                }

                await UniWidgets.PushAsync<HomeGalleryWidget>(_cts.Token);

                if (_splashOverlay != null)
                {
                    _splashOverlay.SetActive(false);
                }
            }
            catch (System.OperationCanceledException)
            {
                // Ignored on teardown.
            }
            catch (System.Exception ex)
            {
                UniStatics.LogError($"Failed to open HomeGalleryWidget: {ex}", this);
            }
        }

        private void HandleBootstrapFailed(System.Exception ex)
        {
            UniStatics.LogError($"ChromaPopBootstrap failed: {ex}", this);
        }
    }
}
