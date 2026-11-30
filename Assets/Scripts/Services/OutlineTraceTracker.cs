using System.Collections.Generic;
using ChromaPop.Data;
using UnityEngine;

namespace ChromaPop.Services
{
    /// <summary>
    /// Tracks normalized Stage 1 outline tracing progress with smooth magnetic pen positioning.
    /// </summary>
    public sealed class OutlineTraceTracker
    {
        private readonly List<Vector2> _points = new();
        private readonly List<float> _cumulativeLengths = new();
        private float _totalLength;
        private float _progress;

        public float Progress => _progress;
        public bool IsComplete => _progress >= 0.999f;
        public int PointCount => _points.Count;

        public void Configure(IReadOnlyList<TracePointMeta> tracePoints)
        {
            _points.Clear();
            _cumulativeLengths.Clear();
            _totalLength = 0f;
            _progress = 0f;

            if (tracePoints == null || tracePoints.Count < 2)
            {
                // Safe closed circle fallback if metadata omits trace points.
                const int steps = 28;
                for (var i = 0; i <= steps; i++)
                {
                    var angle = (i / (float)steps) * Mathf.PI * 2f;
                    _points.Add(new Vector2(0.5f + Mathf.Cos(angle) * 0.28f, 0.5f + Mathf.Sin(angle) * 0.28f));
                }
            }
            else
            {
                for (var i = 0; i < tracePoints.Count; i++)
                {
                    _points.Add(new Vector2(tracePoints[i].x, tracePoints[i].y));
                }
            }

            _cumulativeLengths.Add(0f);
            for (var i = 1; i < _points.Count; i++)
            {
                _totalLength += Vector2.Distance(_points[i - 1], _points[i]);
                _cumulativeLengths.Add(_totalLength);
            }

            if (_totalLength < 0.001f) _totalLength = 1f;
        }

        /// <summary>
        /// Advances tracing smoothly while the player holds on the canvas. Snaps to 1.0 past 0.92.
        /// </summary>
        public bool Advance(float deltaProgress)
        {
            if (IsComplete) return false;
            _progress = Mathf.Clamp01(_progress + deltaProgress);
            if (_progress >= 0.92f) _progress = 1f;
            return true;
        }

        public void ForceComplete() => _progress = 1f;

        public Vector2 EvaluatePosition(float normalizedProgress)
        {
            if (_points.Count == 0) return new Vector2(0.5f, 0.5f);
            if (_points.Count == 1) return _points[0];

            var targetDist = Mathf.Clamp01(normalizedProgress) * _totalLength;
            for (var i = 1; i < _cumulativeLengths.Count; i++)
            {
                if (targetDist <= _cumulativeLengths[i] || i == _cumulativeLengths.Count - 1)
                {
                    var segStart = _cumulativeLengths[i - 1];
                    var segLen = Mathf.Max(0.00001f, _cumulativeLengths[i] - segStart);
                    var t = Mathf.Clamp01((targetDist - segStart) / segLen);
                    return Vector2.Lerp(_points[i - 1], _points[i], t);
                }
            }
            return _points[_points.Count - 1];
        }

        public Vector2 GetPoint(int index) => _points[Mathf.Clamp(index, 0, _points.Count - 1)];
    }
}
