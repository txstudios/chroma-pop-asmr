using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Data;
using UniTx.Content;
using UniTx.Core;

namespace ChromaPop.Bootstrap
{
    /// <summary>
    /// Registers static catalog models with UniTx ContentRegistry.
    /// </summary>
    public sealed class RegisterContentStep : LoadingStepBase
    {
        public override UniTask InitializeAsync(CancellationToken cToken = default)
        {
            ContentRegistry.Register<PageData>("PageData");
            ContentRegistry.Register<PenSkinData>("PenSkinData");
            ContentRegistry.Register<BrushStyleData>("BrushStyleData");
            return UniTask.CompletedTask;
        }
    }
}
