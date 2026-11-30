using System.Threading;
using Cysharp.Threading.Tasks;
using UniTx.Content;
using UniTx.Core;
using UniTx.IoC;
using UniTx.Serialization;

namespace ChromaPop.Bootstrap
{
    /// <summary>
    /// Binds UniTx core services into the IoC container.
    /// </summary>
    public sealed class BindCoreStep : LoadingStepBase
    {
        public override UniTask InitializeAsync(CancellationToken cToken = default)
        {
            var binder = IoCStatics.Binder;
            binder.Bind<UnityEventListener>().AsSingleton().Conclude();
            binder.Bind<LocalClock>().AsSingleton().Conclude();
            binder.Bind<ContentService>().AsSingleton().Conclude();
            binder.Bind<SerialisationService>().AsSingleton().Conclude();
            return UniTask.CompletedTask;
        }
    }
}
