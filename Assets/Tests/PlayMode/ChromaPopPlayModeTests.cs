using System.Collections;
using System.Collections.Generic;
using ChromaPop.Data;
using ChromaPop.Gameplay;
using ChromaPop.Services;
using NUnit.Framework;
using UniTx.Core;
using UniTx.IoC;
using UniTx.Widgets;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ChromaPop.Tests
{
    public sealed class ChromaPopPlayModeTests
    {
        [UnityTest]
        public IEnumerator MainScene_BootstrapsUniTxAndOpensHomeGallery()
        {
            SceneManager.LoadScene("Main");
            yield return null;

            var loader = Object.FindFirstObjectByType<AppLoader>();
            Assert.IsNotNull(loader, "AppLoader should exist in Main scene.");

            var timeout = 10f;
            while (!loader.IsCompleted && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.IsTrue(loader.IsCompleted, "AppLoader should complete all bootstrap steps.");

            // Allow UniWidgets.PushAsync<HomeGalleryWidget> to finish spawning.
            var widgetWait = 5f;
            while (UniWidgets.Count == 0 && widgetWait > 0f)
            {
                widgetWait -= Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.GreaterOrEqual(UniWidgets.Count, 1, "HomeGalleryWidget should be pushed after bootstrap.");

            var progress = IoCStatics.Resolver.Resolve<IColoringProgressService>();
            Assert.AreEqual(8, progress.Pages.Count, "All 8 PageData entries should load from Addressables.");
            Assert.AreEqual(5, progress.PenSkins.Count, "All 5 PenSkinData entries should load.");
            Assert.AreEqual(3, progress.BrushStyles.Count, "All 3 BrushStyleData entries should load.");

            IoCStatics.Reset();
            UniWidgets.Reset();
        }

        [UnityTest]
        public IEnumerator ColoringCanvasController_TraceAndFillCompletesPage()
        {
            var canvasGo = new GameObject("TestCanvas", typeof(Canvas), typeof(CanvasScaler));
            var rawGo = new GameObject("Artboard", typeof(RectTransform), typeof(RawImage), typeof(ColoringCanvasController));
            rawGo.transform.SetParent(canvasGo.transform, false);

            var rect = rawGo.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(512f, 512f);

            var controller = rawGo.GetComponent<ColoringCanvasController>();

            var outlineTex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var regionTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[64 * 64];
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32(1, 0, 0, 255);
            }
            regionTex.SetPixels32(pixels);
            regionTex.Apply();

            var meta = new PageMetaDocument
            {
                id = "test_page",
                regions = new List<PageRegionMeta>
                {
                    new() { id = 1, name = "Body", suggestedHex = "#FF6B8B", centroidX = 0.5f, centroidY = 0.5f }
                },
                tracePoints = new List<TracePointMeta>
                {
                    new() { x = 0.2f, y = 0.2f },
                    new() { x = 0.8f, y = 0.8f }
                }
            };

            var completed = false;
            controller.OnPageCompleted += () => completed = true;

            controller.LoadPage(outlineTex, regionTex, meta, enableTracePhase: true);
            Assert.AreEqual(ColoringPhase.TracingOutline, controller.Phase);

            controller.SkipOrCompleteTrace();
            Assert.AreEqual(ColoringPhase.ColoringRegions, controller.Phase);

            controller.TriggerHintAutoFill();

            var timeout = 2.0f;
            while (!completed && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }

            Assert.IsTrue(completed, "Page should complete after filling the sole region via ripple.");
            Assert.AreEqual(ColoringPhase.Completed, controller.Phase);

            Object.Destroy(canvasGo);
            Object.Destroy(outlineTex);
            Object.Destroy(regionTex);
        }
    }
}
