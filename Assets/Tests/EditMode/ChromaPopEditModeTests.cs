using System.Collections.Generic;
using ChromaPop.Data;
using ChromaPop.Services;
using NUnit.Framework;
using UniTx.Content;
using UniTx.IoC;
using UniTx.Serialization;
using UnityEngine;

namespace ChromaPop.Tests
{
    public sealed class ChromaPopEditModeTests
    {
        [Test]
        public void OutlineTraceTracker_AdvancesAndSnapsAt92Percent()
        {
            var tracker = new OutlineTraceTracker();
            tracker.Configure(new List<TracePointMeta>
            {
                new() { x = 0.2f, y = 0.2f },
                new() { x = 0.8f, y = 0.2f },
                new() { x = 0.8f, y = 0.8f }
            });

            Assert.IsFalse(tracker.IsComplete);
            Assert.AreEqual(0f, tracker.Progress, 0.0001f);

            tracker.Advance(0.5f);
            Assert.AreEqual(0.5f, tracker.Progress, 0.0001f);
            Assert.IsFalse(tracker.IsComplete);

            var midPos = tracker.EvaluatePosition(0.5f);
            Assert.AreEqual(0.8f, midPos.x, 0.02f);

            tracker.Advance(0.43f);
            Assert.AreEqual(1f, tracker.Progress, 0.0001f);
            Assert.IsTrue(tracker.IsComplete);
        }

        [Test]
        public void RegionCoverageTracker_TracksDabsAndRegionCompletion()
        {
            var tracker = new RegionCoverageTracker();
            const int size = 64;
            var pixels = new Color32[size * size];

            // Bottom half = Region 1, Top half = Region 2
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    byte id = y < size / 2 ? (byte)1 : (byte)2;
                    pixels[y * size + x] = new Color32(id, 0, 0, 255);
                }
            }

            tracker.BuildFromRegionPixels(pixels, size, size, 2);
            Assert.AreEqual(2, tracker.TotalRegionCount);
            Assert.AreEqual(0, tracker.GetCompletedRegionCount());

            var covBefore = tracker.GetRegionCoverage(1);
            Assert.AreEqual(0f, covBefore, 0.0001f);

            var covAfter = tracker.MarkBrushDab(1, new Vector2(0.5f, 0.25f), 0.2f);
            Assert.Greater(covAfter, 0f);
            Assert.AreEqual(0f, tracker.GetRegionCoverage(2), 0.0001f);

            tracker.MarkRegionComplete(1);
            Assert.IsTrue(tracker.IsRegionCompleted(1));
            Assert.AreEqual(1, tracker.GetCompletedRegionCount());

            tracker.ClearRegion(1);
            Assert.IsFalse(tracker.IsRegionCompleted(1));
            Assert.AreEqual(0, tracker.GetCompletedRegionCount());
        }

        [Test]
        public void ColoringProgressService_UnlocksRewardsAndPersists()
        {
            var stubContent = new StubContentService();
            var stubSerial = new InMemorySerialisationService();

            IoCStatics.Reset();
            IoCStatics.Initialize();
            var binder = IoCStatics.Binder;
            binder.BindInstance<IContentService>(stubContent);
            binder.BindInstance<ISerialisationService>(stubSerial);

            var service = new ColoringProgressService();
            service.Inject(IoCStatics.Resolver);
            service.Initialize();

            Assert.AreEqual(60, service.Coins);
            Assert.IsTrue(service.IsPageUnlocked("boba_cup"));
            Assert.IsFalse(service.IsPageUnlocked("sunny_flamingo"));

            var earned = service.RecordPageCompletion("boba_cup", 3, new List<RegionColorEntry>
            {
                new() { regionId = 1, colorHex = "#FFB5C5", brushMode = 0 }
            });

            Assert.AreEqual(30, earned);
            Assert.AreEqual(90, service.Coins);
            Assert.IsTrue(service.TryUnlockPage("sunny_flamingo"));
            Assert.AreEqual(15, service.Coins);
            Assert.IsTrue(service.IsPageUnlocked("sunny_flamingo"));

            IoCStatics.Reset();
        }

        private sealed class StubContentService : IContentService
        {
            private readonly List<IData> _items = new()
            {
                JsonUtility.FromJson<PageData>("{\"_id\":\"boba_cup\",\"displayName\":\"Strawberry Boba\",\"category\":\"Cozy Treats\",\"difficulty\":1,\"coinReward\":30,\"unlockCost\":0,\"sortOrder\":1,\"isStarterUnlocked\":true}"),
                JsonUtility.FromJson<PageData>("{\"_id\":\"sunny_flamingo\",\"displayName\":\"Sunny Flamingo\",\"category\":\"Cute Critters\",\"difficulty\":2,\"coinReward\":50,\"unlockCost\":75,\"sortOrder\":2,\"isStarterUnlocked\":false}"),
                JsonUtility.FromJson<PenSkinData>("{\"_id\":\"pen_classic\",\"displayName\":\"Classic Marker\",\"spriteKey\":\"pen_classic\",\"unlockCost\":0,\"sortOrder\":1,\"isDefault\":true}"),
                JsonUtility.FromJson<BrushStyleData>("{\"_id\":\"brush_marker\",\"displayName\":\"Smooth Marker\",\"modeIndex\":0,\"grainStrength\":0.08,\"glitterStrength\":0,\"unlockCost\":0,\"isDefault\":true}")
            };

            public int Count => _items.Count;
            public T GetData<T>(string key) where T : IData => throw new System.NotImplementedException();
            public bool TryGetData<T>(string key, out T data) where T : IData { data = default; return false; }
            public IEnumerable<T> GetData<T>(IEnumerable<string> keys) where T : IData => System.Array.Empty<T>();
            public IEnumerable<T> GetAllData<T>() where T : IData
            {
                foreach (var item in _items)
                {
                    if (item is T typed) yield return typed;
                }
            }
        }

        private sealed class InMemorySerialisationService : ISerialisationService
        {
            private readonly Dictionary<string, string> _store = new();
            public void Save(ISavedData data) => _store[data.Id] = JsonUtility.ToJson(data);
            public T Load<T>(string id) where T : ISavedData, new()
            {
                if (_store.TryGetValue(id, out var json))
                {
                    var obj = JsonUtility.FromJson<T>(json);
                    obj.Id = id;
                    return obj;
                }
                return new T { Id = id };
            }
            public int Flush() => _store.Count;
            public void Delete(string id) => _store.Remove(id);
        }
    }
}
