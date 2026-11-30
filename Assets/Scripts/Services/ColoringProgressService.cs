using System;
using System.Collections.Generic;
using ChromaPop.Data;
using UniTx.Content;
using UniTx.Core;
using UniTx.IoC;
using UniTx.Serialization;
using UnityEngine;

namespace ChromaPop.Services
{
    public interface IColoringProgressService
    {
        int Coins { get; }
        string SelectedPenId { get; }
        string SelectedBrushId { get; }
        bool TracePhaseEnabled { get; set; }
        bool HapticsEnabled { get; set; }
        IReadOnlyList<PageData> Pages { get; }
        IReadOnlyList<PenSkinData> PenSkins { get; }
        IReadOnlyList<BrushStyleData> BrushStyles { get; }
        event Action<int> OnCoinsChanged;
        event Action OnProgressChanged;

        PageData GetPage(string pageId);
        PenSkinData GetPenSkin(string penId);
        BrushStyleData GetBrushStyle(string brushId);
        PageSaveRecord GetPageRecord(string pageId);
        bool IsPageUnlocked(string pageId);
        bool IsPenUnlocked(string penId);
        bool IsBrushUnlocked(string brushId);
        bool TryUnlockPage(string pageId);
        bool TryUnlockPen(string penId);
        bool TryUnlockBrush(string brushId);
        void SelectPen(string penId);
        void SelectBrush(string brushId);
        int RecordPageCompletion(string pageId, int stars, IReadOnlyList<RegionColorEntry> coloredRegions);
        void ResetAllProgress();
        void SaveNow();
    }

    /// <summary>
    /// Manages catalog access, currency wallet, unlocks, preferences, and persistent per-page artwork state.
    /// </summary>
    public sealed class ColoringProgressService : IColoringProgressService, IInjectable, IInitializable
    {
        private const string SaveKey = "chroma_pop_player";

        private IContentService _content;
        private ISerialisationService _serialisation;
        private IHapticsService _haptics;

        private readonly List<PageData> _pages = new();
        private readonly List<PenSkinData> _penSkins = new();
        private readonly List<BrushStyleData> _brushStyles = new();
        private PlayerProgressSaveData _save;

        public int Coins => _save?.coins ?? 0;
        public string SelectedPenId => _save?.selectedPenId ?? "pen_classic";
        public string SelectedBrushId => _save?.selectedBrushId ?? "brush_marker";

        public bool TracePhaseEnabled
        {
            get => _save?.tracePhaseEnabled ?? true;
            set
            {
                if (_save == null) return;
                _save.tracePhaseEnabled = value;
                _serialisation.Save(_save);
                OnProgressChanged?.Invoke();
            }
        }

        public bool HapticsEnabled
        {
            get => _save?.hapticsEnabled ?? true;
            set
            {
                if (_save == null) return;
                _save.hapticsEnabled = value;
                if (_haptics != null) _haptics.IsEnabled = value;
                _serialisation.Save(_save);
                OnProgressChanged?.Invoke();
            }
        }

        public IReadOnlyList<PageData> Pages => _pages;
        public IReadOnlyList<PenSkinData> PenSkins => _penSkins;
        public IReadOnlyList<BrushStyleData> BrushStyles => _brushStyles;

        public event Action<int> OnCoinsChanged;
        public event Action OnProgressChanged;

        public void Inject(IResolver resolver)
        {
            _content = resolver.Resolve<IContentService>();
            _serialisation = resolver.Resolve<ISerialisationService>();
            resolver.TryResolve(out _haptics);
        }

        public void Initialize()
        {
            _pages.Clear();
            _pages.AddRange(_content.GetAllData<PageData>());
            _pages.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));

            _penSkins.Clear();
            _penSkins.AddRange(_content.GetAllData<PenSkinData>());
            _penSkins.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));

            _brushStyles.Clear();
            _brushStyles.AddRange(_content.GetAllData<BrushStyleData>());
            _brushStyles.Sort((a, b) => a.ModeIndex.CompareTo(b.ModeIndex));

            _save = _serialisation.Load<PlayerProgressSaveData>(SaveKey);
            SeedDefaults();

            if (_haptics != null) _haptics.IsEnabled = _save.hapticsEnabled;
        }

        public PageData GetPage(string pageId)
        {
            for (var i = 0; i < _pages.Count; i++)
            {
                if (_pages[i].Id == pageId) return _pages[i];
            }
            return null;
        }

        public PenSkinData GetPenSkin(string penId)
        {
            for (var i = 0; i < _penSkins.Count; i++)
            {
                if (_penSkins[i].Id == penId) return _penSkins[i];
            }
            return _penSkins.Count > 0 ? _penSkins[0] : null;
        }

        public BrushStyleData GetBrushStyle(string brushId)
        {
            for (var i = 0; i < _brushStyles.Count; i++)
            {
                if (_brushStyles[i].Id == brushId) return _brushStyles[i];
            }
            return _brushStyles.Count > 0 ? _brushStyles[0] : null;
        }

        public PageSaveRecord GetPageRecord(string pageId)
        {
            var page = GetPage(pageId);
            return _save.GetOrCreatePageRecord(pageId, page != null && page.IsStarterUnlocked);
        }

        public bool IsPageUnlocked(string pageId) => GetPageRecord(pageId).unlocked;

        public bool IsPenUnlocked(string penId) => _save.unlockedPenIds.Contains(penId);

        public bool IsBrushUnlocked(string brushId) => _save.unlockedBrushIds.Contains(brushId);

        public bool TryUnlockPage(string pageId)
        {
            var page = GetPage(pageId);
            if (page == null) return false;
            var record = GetPageRecord(pageId);
            if (record.unlocked) return true;
            if (_save.coins < page.UnlockCost) return false;

            _save.coins -= page.UnlockCost;
            record.unlocked = true;
            SaveAndFlush();
            OnCoinsChanged?.Invoke(_save.coins);
            OnProgressChanged?.Invoke();
            return true;
        }

        public bool TryUnlockPen(string penId)
        {
            var pen = GetPenSkin(penId);
            if (pen == null) return false;
            if (IsPenUnlocked(penId)) return true;
            if (_save.coins < pen.UnlockCost) return false;

            _save.coins -= pen.UnlockCost;
            _save.unlockedPenIds.Add(penId);
            _save.selectedPenId = penId;
            SaveAndFlush();
            OnCoinsChanged?.Invoke(_save.coins);
            OnProgressChanged?.Invoke();
            return true;
        }

        public bool TryUnlockBrush(string brushId)
        {
            var brush = GetBrushStyle(brushId);
            if (brush == null) return false;
            if (IsBrushUnlocked(brushId)) return true;
            if (_save.coins < brush.UnlockCost) return false;

            _save.coins -= brush.UnlockCost;
            _save.unlockedBrushIds.Add(brushId);
            _save.selectedBrushId = brushId;
            SaveAndFlush();
            OnCoinsChanged?.Invoke(_save.coins);
            OnProgressChanged?.Invoke();
            return true;
        }

        public void SelectPen(string penId)
        {
            if (!IsPenUnlocked(penId)) return;
            _save.selectedPenId = penId;
            _serialisation.Save(_save);
            OnProgressChanged?.Invoke();
        }

        public void SelectBrush(string brushId)
        {
            if (!IsBrushUnlocked(brushId)) return;
            _save.selectedBrushId = brushId;
            _serialisation.Save(_save);
            OnProgressChanged?.Invoke();
        }

        public int RecordPageCompletion(string pageId, int stars, IReadOnlyList<RegionColorEntry> coloredRegions)
        {
            var page = GetPage(pageId);
            if (page == null) return 0;

            var record = GetPageRecord(pageId);
            record.unlocked = true;
            record.completed = true;
            record.timesCompleted++;
            if (stars > record.bestStars) record.bestStars = stars;

            record.regionColors.Clear();
            if (coloredRegions != null)
            {
                for (var i = 0; i < coloredRegions.Count; i++)
                {
                    record.regionColors.Add(coloredRegions[i]);
                }
            }

            // Full reward on first completion, relaxing replay bonus afterward.
            var reward = record.timesCompleted == 1 ? page.CoinReward : Mathf.Max(10, page.CoinReward / 3);
            _save.coins += reward;
            SaveAndFlush();

            OnCoinsChanged?.Invoke(_save.coins);
            OnProgressChanged?.Invoke();
            return reward;
        }

        public void ResetAllProgress()
        {
            _serialisation.Delete(SaveKey);
            _save = new PlayerProgressSaveData { Id = SaveKey };
            SeedDefaults();
            SaveAndFlush();
            OnCoinsChanged?.Invoke(_save.coins);
            OnProgressChanged?.Invoke();
        }

        public void SaveNow() => SaveAndFlush();

        private void SeedDefaults()
        {
            for (var i = 0; i < _pages.Count; i++)
            {
                var p = _pages[i];
                var record = _save.GetOrCreatePageRecord(p.Id, p.IsStarterUnlocked);
                if (p.IsStarterUnlocked) record.unlocked = true;
            }

            for (var i = 0; i < _penSkins.Count; i++)
            {
                if (_penSkins[i].IsDefault && !_save.unlockedPenIds.Contains(_penSkins[i].Id))
                    _save.unlockedPenIds.Add(_penSkins[i].Id);
            }

            for (var i = 0; i < _brushStyles.Count; i++)
            {
                if (_brushStyles[i].IsDefault && !_save.unlockedBrushIds.Contains(_brushStyles[i].Id))
                    _save.unlockedBrushIds.Add(_brushStyles[i].Id);
            }

            if (string.IsNullOrEmpty(_save.selectedPenId)) _save.selectedPenId = "pen_classic";
            if (string.IsNullOrEmpty(_save.selectedBrushId)) _save.selectedBrushId = "brush_marker";
        }

        private void SaveAndFlush()
        {
            _serialisation.Save(_save);
            _serialisation.Flush();
        }
    }
}
