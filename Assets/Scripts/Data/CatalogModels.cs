using System;
using UniTx.Content;
using UnityEngine;

namespace ChromaPop.Data
{
    /// <summary>
    /// Static catalog definition for a single coloring page loaded via UniTx.Content.
    /// </summary>
    [Serializable]
    public sealed class PageData : IData
    {
        [SerializeField] private string _id;
        [SerializeField] private string displayName;
        [SerializeField] private string category;
        [SerializeField] private int difficulty;
        [SerializeField] private int coinReward;
        [SerializeField] private int unlockCost;
        [SerializeField] private string outlineKey;
        [SerializeField] private string regionMapKey;
        [SerializeField] private string metaKey;
        [SerializeField] private int sortOrder;
        [SerializeField] private bool isStarterUnlocked;

        public string Id => _id;
        public string DisplayName => displayName;
        public string Category => category;
        public int Difficulty => difficulty;
        public int CoinReward => coinReward;
        public int UnlockCost => unlockCost;
        public string OutlineKey => outlineKey;
        public string RegionMapKey => regionMapKey;
        public string MetaKey => metaKey;
        public int SortOrder => sortOrder;
        public bool IsStarterUnlocked => isStarterUnlocked;
    }

    /// <summary>
    /// Static catalog definition for an unlockable floating pen skin.
    /// </summary>
    [Serializable]
    public sealed class PenSkinData : IData
    {
        [SerializeField] private string _id;
        [SerializeField] private string displayName;
        [SerializeField] private string spriteKey;
        [SerializeField] private int unlockCost;
        [SerializeField] private string accentHex;
        [SerializeField] private int sortOrder;
        [SerializeField] private bool isDefault;

        public string Id => _id;
        public string DisplayName => displayName;
        public string SpriteKey => spriteKey;
        public int UnlockCost => unlockCost;
        public string AccentHex => accentHex;
        public int SortOrder => sortOrder;
        public bool IsDefault => isDefault;
    }

    /// <summary>
    /// Static catalog definition for a brush finish mode (Marker, Crayon, Glitter).
    /// </summary>
    [Serializable]
    public sealed class BrushStyleData : IData
    {
        [SerializeField] private string _id;
        [SerializeField] private string displayName;
        [SerializeField] private string iconKey;
        [SerializeField] private int modeIndex;
        [SerializeField] private float grainStrength;
        [SerializeField] private float glitterStrength;
        [SerializeField] private int unlockCost;
        [SerializeField] private bool isDefault;

        public string Id => _id;
        public string DisplayName => displayName;
        public string IconKey => iconKey;
        public int ModeIndex => modeIndex;
        public float GrainStrength => grainStrength;
        public float GlitterStrength => glitterStrength;
        public int UnlockCost => unlockCost;
        public bool IsDefault => isDefault;
    }
}
