using System;
using UnityEngine;

namespace ChromaPop.Services
{
    /// <summary>
    /// Zero-GC quantized 64x64 cell grid that tracks painted pixel coverage per region ID.
    /// Built once when a coloring page opens; stamping marks overlapping cells in O(brushArea).
    /// </summary>
    public sealed class RegionCoverageTracker
    {
        public const int GridResolution = 64;
        private const int TotalCells = GridResolution * GridResolution;

        private readonly byte[] _cellRegionIds = new byte[TotalCells];
        private readonly byte[] _cellPainted = new byte[TotalCells];
        private readonly int[] _regionTotalCells = new int[256];
        private readonly int[] _regionPaintedCells = new int[256];
        private readonly bool[] _regionCompleted = new bool[256];

        public int TotalRegionCount { get; private set; }

        /// <summary>
        /// Quantizes the linear region ID texture into a 64x64 coverage grid.
        /// </summary>
        public void BuildFromRegionPixels(Color32[] pixels, int texWidth, int texHeight, int regionCount)
        {
            Array.Clear(_cellRegionIds, 0, TotalCells);
            Array.Clear(_cellPainted, 0, TotalCells);
            Array.Clear(_regionTotalCells, 0, _regionTotalCells.Length);
            Array.Clear(_regionPaintedCells, 0, _regionPaintedCells.Length);
            Array.Clear(_regionCompleted, 0, _regionCompleted.Length);

            TotalRegionCount = regionCount;

            if (pixels == null || pixels.Length == 0 || texWidth <= 0 || texHeight <= 0) return;

            for (var gy = 0; gy < GridResolution; gy++)
            {
                var py = Mathf.Clamp((gy * texHeight) / GridResolution + texHeight / (GridResolution * 2), 0, texHeight - 1);
                var rowOffset = py * texWidth;

                for (var gx = 0; gx < GridResolution; gx++)
                {
                    var px = Mathf.Clamp((gx * texWidth) / GridResolution + texWidth / (GridResolution * 2), 0, texWidth - 1);
                    var regionId = pixels[rowOffset + px].r;
                    var cellIdx = gy * GridResolution + gx;
                    _cellRegionIds[cellIdx] = regionId;

                    if (regionId > 0)
                    {
                        _regionTotalCells[regionId]++;
                    }
                }
            }
        }

        /// <summary>
        /// Marks cells covered by a circular UV brush dab for the target region ID.
        /// Returns the updated coverage ratio in [0..1].
        /// </summary>
        public float MarkBrushDab(int targetRegionId, Vector2 uvCenter, float uvRadius)
        {
            if (targetRegionId <= 0 || targetRegionId >= 256) return 0f;
            if (_regionCompleted[targetRegionId]) return 1f;

            var total = _regionTotalCells[targetRegionId];
            if (total <= 0)
            {
                _regionCompleted[targetRegionId] = true;
                return 1f;
            }

            var minGx = Mathf.Max(0, Mathf.FloorToInt((uvCenter.x - uvRadius) * GridResolution));
            var maxGx = Mathf.Min(GridResolution - 1, Mathf.CeilToInt((uvCenter.x + uvRadius) * GridResolution));
            var minGy = Mathf.Max(0, Mathf.FloorToInt((uvCenter.y - uvRadius) * GridResolution));
            var maxGy = Mathf.Min(GridResolution - 1, Mathf.CeilToInt((uvCenter.y + uvRadius) * GridResolution));

            var radiusSq = uvRadius * uvRadius;
            var invGrid = 1f / GridResolution;

            for (var gy = minGy; gy <= maxGy; gy++)
            {
                var cy = (gy + 0.5f) * invGrid;
                var dy = cy - uvCenter.y;
                var rowBase = gy * GridResolution;

                for (var gx = minGx; gx <= maxGx; gx++)
                {
                    var cx = (gx + 0.5f) * invGrid;
                    var dx = cx - uvCenter.x;
                    if (dx * dx + dy * dy > radiusSq) continue;

                    var idx = rowBase + gx;
                    if (_cellRegionIds[idx] == targetRegionId && _cellPainted[idx] == 0)
                    {
                        _cellPainted[idx] = 1;
                        _regionPaintedCells[targetRegionId]++;
                    }
                }
            }

            return (float)_regionPaintedCells[targetRegionId] / total;
        }

        public void MarkRegionComplete(int regionId)
        {
            if (regionId <= 0 || regionId >= 256) return;
            _regionCompleted[regionId] = true;
            _regionPaintedCells[regionId] = _regionTotalCells[regionId];

            for (var i = 0; i < TotalCells; i++)
            {
                if (_cellRegionIds[i] == regionId) _cellPainted[i] = 1;
            }
        }

        public void ClearRegion(int regionId)
        {
            if (regionId <= 0 || regionId >= 256) return;
            _regionCompleted[regionId] = false;
            _regionPaintedCells[regionId] = 0;

            for (var i = 0; i < TotalCells; i++)
            {
                if (_cellRegionIds[i] == regionId) _cellPainted[i] = 0;
            }
        }

        public float GetRegionCoverage(int regionId)
        {
            if (regionId <= 0 || regionId >= 256) return 0f;
            if (_regionCompleted[regionId]) return 1f;
            var total = _regionTotalCells[regionId];
            return total <= 0 ? 1f : (float)_regionPaintedCells[regionId] / total;
        }

        public bool IsRegionCompleted(int regionId)
        {
            return regionId > 0 && regionId < 256 && _regionCompleted[regionId];
        }

        public int GetCompletedRegionCount()
        {
            var count = 0;
            for (var i = 1; i <= TotalRegionCount && i < 256; i++)
            {
                if (_regionCompleted[i]) count++;
            }
            return count;
        }
    }
}
