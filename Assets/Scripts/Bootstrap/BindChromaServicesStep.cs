using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Services;
using UniTx.Core;
using UniTx.IoC;

namespace ChromaPop.Bootstrap
{
    /// <summary>
    /// Binds Chroma Pop ASMR runtime services into the UniTx IoC container.
    /// </summary>
    public sealed class BindChromaServicesStep : LoadingStepBase
    {
        public override UniTask InitializeAsync(CancellationToken cToken = default)
        {
            var binder = IoCStatics.Binder;
            binder.Bind<HapticsService>().AsSingleton().Conclude();
            binder.Bind<ColoringProgressService>().AsSingleton().Conclude();
            binder.Bind<AudioCueService>().AsSingleton().Conclude();
            return UniTask.CompletedTask;
        }
    }
}
