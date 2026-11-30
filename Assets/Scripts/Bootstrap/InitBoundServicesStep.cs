using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using UniTx.Core;
using UniTx.IoC;

namespace ChromaPop.Bootstrap
{
    /// <summary>
    /// Injects and initializes all bound IInjectable, IInitializable, and IInitializableAsync services.
    /// </summary>
    public sealed class InitBoundServicesStep : LoadingStepBase
    {
        public override async UniTask InitializeAsync(CancellationToken cToken = default)
        {
            var resolver = IoCStatics.Resolver;
            var injectables = resolver.ResolveAll<IInjectable>().ToArray();
            var initializables = resolver.ResolveAll<IInitializable>().ToArray();
            var initializablesAsync = resolver.ResolveAll<IInitializableAsync>().ToArray();

            foreach (var injectable in injectables)
            {
                injectable.Inject(resolver);
            }

            foreach (var init in Distinct(initializables))
            {
                init.Initialize();
            }

            foreach (var initAsync in Distinct(initializablesAsync))
            {
                cToken.ThrowIfCancellationRequested();
                await initAsync.InitializeAsync(cToken);
            }
        }

        private static IEnumerable<T> Distinct<T>(IReadOnlyList<T> source) where T : class
        {
            var seen = new HashSet<T>(ReferenceComparer<T>.Instance);
            foreach (var item in source)
            {
                if (seen.Add(item)) yield return item;
            }
        }

        private sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
        {
            public static readonly ReferenceComparer<T> Instance = new();
            public bool Equals(T x, T y) => ReferenceEquals(x, y);
            public int GetHashCode(T obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}
