using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UniTx.Content;
using UniTx.Core;
using UniTx.IoC;
using UnityEngine;

namespace ChromaPop.Bootstrap
{
    /// <summary>
    /// Loads Addressable content JSONs tagged with "content" into IContentService.
    /// </summary>
    public sealed class LoadContentStep : LoadingStepBase
    {
        private const string ContentLabel = "content";

        public override async UniTask InitializeAsync(CancellationToken cToken = default)
        {
            var contentLoader = IoCStatics.Resolver.Resolve<IContentLoader>();
            await contentLoader.LoadContentAsync(new[] { ContentLabel }, cToken);
        }
    }
}
