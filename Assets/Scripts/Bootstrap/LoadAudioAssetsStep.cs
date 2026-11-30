using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Services;
using UniTx.Audio;
using UniTx.Core;
using UniTx.IoC;
using UniTx.Resources;

namespace ChromaPop.Bootstrap
{
    /// <summary>
    /// Preloads all UniAudioConfig assets tagged with "audio" via UniResources into AudioCueService.
    /// </summary>
    public sealed class LoadAudioAssetsStep : LoadingStepBase
    {
        private const string AudioLabel = "audio";

        public override async UniTask InitializeAsync(CancellationToken cToken = default)
        {
            var cueService = IoCStatics.Resolver.Resolve<IAudioCueService>();
            var configs = await UniResources.LoadAssetGroupAsync<UniAudioConfig>(new[] { AudioLabel }, cToken: cToken);

            foreach (var cfg in configs)
            {
                if (cfg != null)
                {
                    cueService.RegisterConfig(cfg.name, cfg);
                }
            }
        }
    }
}
