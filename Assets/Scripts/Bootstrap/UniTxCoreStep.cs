using System.Threading;
using Cysharp.Threading.Tasks;
using UniTx.Audio;
using UniTx.Core;
using UniTx.Events;
using UniTx.IoC;
using UniTx.Resources;
using UniTx.Serialization;
using UniTx.Widgets;
using UnityEngine;

namespace ChromaPop.Bootstrap
{
    /// <summary>
    /// Initializes UniTx core facades (Events, Resources, Widgets, Audio, SafeArea) and app lifecycle hooks.
    /// </summary>
    public sealed class UniTxCoreStep : LoadingStepBase
    {
        [SerializeField] private UniTxConfig _config;

        private IUnityEventListener _listener;

        public override async UniTask InitializeAsync(CancellationToken cToken = default)
        {
            if (UniStatics.Root == null)
            {
                UniStatics.Root = new GameObject("[UniTx] Root");
                DontDestroyOnLoad(UniStatics.Root);
            }

            if (_config == null) _config = Resources.Load<UniTxConfig>(UniTxConfig.DefaultResourcePath);
            UniStatics.Config = _config;

            UniEvents.Initialize();
            await UniResources.InitializeAsync(cToken);
            await UniWidgets.InitializeAsync(cToken);
            await UniAudio.InitializeAsync(cToken);

            if (IoCStatics.IsInitialized && IoCStatics.Resolver.TryResolve<IUnityEventListener>(out var listener))
            {
                _listener = listener;
                UniSafeArea.Initialize(listener);
                listener.OnLowMemory += HandleLowMemory;
                listener.OnPause += HandleApplicationPause;
            }
            else
            {
                UniSafeArea.Initialize(null);
            }
        }

        private static void HandleLowMemory()
        {
            if (IoCStatics.IsInitialized && IoCStatics.Resolver.TryResolve<ISerialisationService>(out var saves))
            {
                saves.Flush();
            }
            if (UniAudio.IsInitialized) UniAudio.StopAllSfx();
            if (UniResources.IsInitialized) UniResources.UnloadUnusedAssetsAsync().Forget();
        }

        private static void HandleApplicationPause(bool isPaused)
        {
            if (isPaused) UniAudio.PauseAll();
            else UniAudio.ResumeAll();
        }

        private void OnDestroy()
        {
            if (_listener == null) return;
            _listener.OnPause -= HandleApplicationPause;
            _listener.OnLowMemory -= HandleLowMemory;
            UniSafeArea.Reset(_listener);
            _listener = null;
        }
    }
}
