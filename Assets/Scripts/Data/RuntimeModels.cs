using System;
using System.Collections.Generic;
using UniTx.Serialization;

namespace ChromaPop.Data
{
    public enum ColoringPhase
    {
        TracingOutline = 0,
        ColoringRegions = 1,
        Completed = 2
    }

    public enum BrushMode
    {
        Marker = 0,
        Crayon = 1,
        Glitter = 2
    }

    [Serializable]
    public sealed class PageRegionMeta
    {
        public int id;
        public string name;
        public string suggestedHex;
        public float centroidX;
        public float centroidY;
    }

    [Serializable]
    public sealed class TracePointMeta
    {
        public float x;
        public float y;
    }

    [Serializable]
    public sealed class PageMetaDocument
    {
        public string id;
        public List<PageRegionMeta> regions = new();
        public List<TracePointMeta> tracePoints = new();
    }

    [Serializable]
    public sealed class RegionColorEntry
    {
        public int regionId;
        public string colorHex;
        public int brushMode;
    }

    [Serializable]
    public sealed class PageSaveRecord
    {
        public string pageId;
        public bool unlocked;
        public bool completed;
        public int bestStars;
        public int timesCompleted;
        public List<RegionColorEntry> regionColors = new();
    }

    [Serializable]
    public sealed class PlayerProgressSaveData : ISavedData
    {
        public string id = "chroma_pop_player";
        public long modifiedTimestamp;
        public int coins = 60;
        public string selectedPenId = "pen_classic";
        public string selectedBrushId = "brush_marker";
        public bool tracePhaseEnabled = true;
        public bool hapticsEnabled = true;
        public bool sfxMuted;
        public bool musicMuted;
        public float sfxVolume = 1f;
        public float musicVolume = 0.65f;
        public List<string> unlockedPenIds = new() { "pen_classic" };
        public List<string> unlockedBrushIds = new() { "brush_marker", "brush_crayon" };
        public List<PageSaveRecord> pages = new();

        public string Id
        {
            get => id;
            set => id = value;
        }

        public long ModifiedTimestamp
        {
            get => modifiedTimestamp;
            set => modifiedTimestamp = value;
        }

        public PageSaveRecord GetOrCreatePageRecord(string pageId, bool starterUnlocked)
        {
            for (var i = 0; i < pages.Count; i++)
            {
                if (pages[i].pageId == pageId) return pages[i];
            }

            var record = new PageSaveRecord
            {
                pageId = pageId,
                unlocked = starterUnlocked
            };
            pages.Add(record);
            return record;
        }
    }
}
