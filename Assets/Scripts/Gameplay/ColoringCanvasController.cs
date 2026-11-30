using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Data;
using ChromaPop.Services;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChromaPop.Gameplay
{
    /// <summary>
    /// GPU-accelerated 2D coloring artboard supporting Stage 1 magnetic outline tracing,
    /// Stage 2 region-masked brush scrubbing, radial ASMR completion ripples, and undo snapshots.
    /// Zero GC allocations during active strokes.
    /// </summary>
    public sealed class ColoringCanvasController : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private const int PaintTextureSize = 1024;
        private const int GlitterMaskSize = 512;
        private const int UndoCapacity = 6;
        private const float RegionAutoCompleteThreshold = 0.82f;
        private const float BrushRadiusUv = 0.068f;
        private const float DabStepUv = 0.016f;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int PaperTexId = Shader.PropertyToID("_PaperTex");
        private static readonly int PaintTexId = Shader.PropertyToID("_PaintTex");
        private static readonly int RegionMapTexId = Shader.PropertyToID("_RegionMapTex");
        private static readonly int OutlineTexId = Shader.PropertyToID("_OutlineTex");
        private static readonly int GlitterMaskRtId = Shader.PropertyToID("_GlitterMaskRT");
        private static readonly int GlitterTexId = Shader.PropertyToID("_GlitterTex");
        private static readonly int ActiveRegionIdProp = Shader.PropertyToID("_ActiveRegionId");

        private static readonly int BrushColorId = Shader.PropertyToID("_BrushColor");
        private static readonly int BrushParamsId = Shader.PropertyToID("_BrushParams");
        private static readonly int TargetRegionIdProp = Shader.PropertyToID("_TargetRegionId");
        private static readonly int BrushModeProp = Shader.PropertyToID("_BrushMode");
        private static readonly int GrainStrengthProp = Shader.PropertyToID("_GrainStrength");
        private static readonly int FillModeProp = Shader.PropertyToID("_FillMode");
        private static readonly int CrayonTexId = Shader.PropertyToID("_CrayonTex");

        [Header("Canvas Display")]
        [SerializeField] private RawImage _canvasImage;
        [SerializeField] private RectTransform _canvasRect;
        [SerializeField] private PenToolFollower _penFollower;
        [SerializeField] private RectTransform _hintRingRect;
        [SerializeField] private ParticleSystem _popParticles;

        [Header("Stage 1 Tracing")]
        [SerializeField] private LineRenderer _guideTraceLine;
        [SerializeField] private LineRenderer _inkedTraceLine;

        [Header("Shared Textures & Shaders")]
        [SerializeField] private Texture2D _paperGrainTex;
        [SerializeField] private Texture2D _crayonGrainTex;
        [SerializeField] private Texture2D _glitterSparkleTex;
        [SerializeField] private Texture2D _brushMaskTex;
        [SerializeField] private Shader _paperCanvasShader;
        [SerializeField] private Shader _brushStampShader;

        private readonly RegionCoverageTracker _coverageTracker = new();
        private readonly OutlineTraceTracker _traceTracker = new();
        private readonly List<RegionColorEntry> _regionResults = new();
        private readonly RenderTexture[] _undoRing = new RenderTexture[UndoCapacity];
        private readonly int[] _undoRegionIds = new int[UndoCapacity];
        private readonly List<Vector3> _traceWorldPoints = new();

        private Material _canvasMat;
        private Material _stampMat;
        private Material _glitterStampMat;
        private RenderTexture _paintRT;
        private RenderTexture _glitterRT;

        private PageMetaDocument _pageMeta;
        private Texture2D _outlineTex;
        private Texture2D _regionMapTex;
        private Color32[] _regionPixels;

        private IAudioCueService _audio;
        private IHapticsService _haptics;

        private ColoringPhase _phase = ColoringPhase.TracingOutline;
        private int _activeRegionId = 1;
        private int _strokeLockedRegionId = -1;
        private Color _activeColor = new(1f, 0.42f, 0.55f, 1f);
        private BrushMode _brushMode = BrushMode.Marker;
        private float _grainStrength = 0.08f;

        private bool _isPointerDown;
        private Vector2 _lastPointerUv;
        private int _undoHead;
        private int _undoCount;
        private bool _isInitialized;
        private CancellationTokenSource _rippleCts;

        public ColoringPhase Phase => _phase;
        public int ActiveRegionId => _activeRegionId;
        public int TotalRegionCount => _pageMeta?.regions?.Count ?? 0;
        public int CompletedRegionCount => _coverageTracker.GetCompletedRegionCount();
        public float TraceProgress => _traceTracker.Progress;
        public IReadOnlyList<RegionColorEntry> ColoredRegions => _regionResults;
        public bool CanUndo => _undoCount > 0 && _phase == ColoringPhase.ColoringRegions;

        public event Action<ColoringPhase> OnPhaseChanged;
        public event Action<int, Color> OnRegionCompleted;
        public event Action<int> OnActiveRegionChanged;
        public event Action<float> OnProgressUpdated;
        public event Action OnPageCompleted;

        public void BindServices(IAudioCueService audio, IHapticsService haptics)
        {
            _audio = audio;
            _haptics = haptics;
        }

        public void SetSharedAssets(
            Texture2D paperGrain,
            Texture2D crayonGrain,
            Texture2D glitterSparkle,
            Texture2D brushMask,
            Shader paperCanvasShader,
            Shader brushStampShader)
        {
            _paperGrainTex = paperGrain;
            _crayonGrainTex = crayonGrain;
            _glitterSparkleTex = glitterSparkle;
            _brushMaskTex = brushMask;
            _paperCanvasShader = paperCanvasShader;
            _brushStampShader = brushStampShader;
        }

        public void EnsureRenderResources()
        {
            if (_isInitialized) return;
            _isInitialized = true;

            if (_canvasRect == null && _canvasImage != null)
            {
                _canvasRect = _canvasImage.rectTransform;
            }

            if (_paperCanvasShader == null) _paperCanvasShader = Shader.Find("ChromaPop/PaperCanvasURP");
            if (_brushStampShader == null) _brushStampShader = Shader.Find("Hidden/ChromaPop/RegionBrushStamp");

            _canvasMat = new Material(_paperCanvasShader) { hideFlags = HideFlags.HideAndDontSave };
            _stampMat = new Material(_brushStampShader) { hideFlags = HideFlags.HideAndDontSave };
            _glitterStampMat = new Material(_brushStampShader) { hideFlags = HideFlags.HideAndDontSave };

            _paintRT = new RenderTexture(PaintTextureSize, PaintTextureSize, 0, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _paintRT.Create();

            _glitterRT = new RenderTexture(GlitterMaskSize, GlitterMaskSize, 0, RenderTextureFormat.R8)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _glitterRT.Create();

            for (var i = 0; i < UndoCapacity; i++)
            {
                _undoRing[i] = new RenderTexture(PaintTextureSize, PaintTextureSize, 0, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                _undoRing[i].Create();
            }

            if (_canvasImage != null)
            {
                _canvasImage.texture = Texture2D.whiteTexture;
                _canvasImage.material = _canvasMat;
            }
        }

        public void LoadPage(
            Texture2D outlineTex,
            Texture2D regionMapTex,
            PageMetaDocument meta,
            bool enableTracePhase,
            PageSaveRecord savedRecord = null)
        {
            EnsureRenderResources();
            CancelActiveRipple();

            _outlineTex = outlineTex;
            _regionMapTex = regionMapTex;
            _pageMeta = meta ?? new PageMetaDocument();
            _regionResults.Clear();

            ClearRenderTexture(_paintRT, Color.clear);
            ClearRenderTexture(_glitterRT, Color.black);
            _undoHead = 0;
            _undoCount = 0;

            if (_regionMapTex != null)
            {
                _regionMapTex.filterMode = FilterMode.Point;
                _regionPixels = _regionMapTex.GetPixels32();
                _coverageTracker.BuildFromRegionPixels(
                    _regionPixels,
                    _regionMapTex.width,
                    _regionMapTex.height,
                    _pageMeta.regions.Count);
            }

            _traceTracker.Configure(_pageMeta.tracePoints);

            BindShaderTextures();

            if (enableTracePhase && (savedRecord == null || !savedRecord.completed))
            {
                SetPhase(ColoringPhase.TracingOutline);
                BuildTraceVisuals();
            }
            else
            {
                _traceTracker.ForceComplete();
                SetPhase(ColoringPhase.ColoringRegions);
                HideTraceVisuals();
            }

            // Restore previously colored regions if re-opening a finished artwork.
            if (savedRecord != null && savedRecord.regionColors.Count > 0)
            {
                for (var i = 0; i < savedRecord.regionColors.Count; i++)
                {
                    var entry = savedRecord.regionColors[i];
                    if (ColorUtility.TryParseHtmlString(entry.colorHex, out var col))
                    {
                        InstantFillRegion(entry.regionId, col, (BrushMode)entry.brushMode, false);
                    }
                }
            }

            SelectNextIncompleteRegion();
            UpdateHintRing();
            OnProgressUpdated?.Invoke(GetOverallProgress());
        }

        public void SetBrushColor(Color color)
        {
            _activeColor = color;
            if (_penFollower != null) _penFollower.SetNibColor(color);
        }

        public void SetBrushStyle(BrushMode mode, float grainStrength)
        {
            _brushMode = mode;
            _grainStrength = grainStrength;
        }

        public void SkipOrCompleteTrace()
        {
            if (_phase != ColoringPhase.TracingOutline) return;
            _traceTracker.ForceComplete();
            CompleteTracePhase();
        }

        public void TriggerHintAutoFill()
        {
            if (_phase == ColoringPhase.TracingOutline)
            {
                SkipOrCompleteTrace();
                return;
            }

            if (_phase != ColoringPhase.ColoringRegions || _activeRegionId <= 0) return;
            var meta = GetRegionMeta(_activeRegionId);
            if (meta != null && ColorUtility.TryParseHtmlString(meta.suggestedHex, out var suggested))
            {
                SetBrushColor(suggested);
            }
            CompleteRegionWithRippleAsync(_activeRegionId, _activeColor, _brushMode, new Vector2(meta?.centroidX ?? 0.5f, meta?.centroidY ?? 0.5f)).Forget();
        }

        public void UndoLastStroke()
        {
            if (!CanUndo) return;
            CancelActiveRipple();

            _undoCount--;
            _undoHead = (_undoHead - 1 + UndoCapacity) % UndoCapacity;
            Graphics.Blit(_undoRing[_undoHead], _paintRT);

            var regionId = _undoRegionIds[_undoHead];
            if (regionId > 0)
            {
                _coverageTracker.ClearRegion(regionId);
                RemoveRegionResult(regionId);
                _activeRegionId = regionId;
                _canvasMat.SetFloat(ActiveRegionIdProp, _activeRegionId);
                UpdateHintRing();
            }

            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            OnActiveRegionChanged?.Invoke(_activeRegionId);
            OnProgressUpdated?.Invoke(GetOverallProgress());
        }

        public void ResetCanvas()
        {
            CancelActiveRipple();
            ClearRenderTexture(_paintRT, Color.clear);
            ClearRenderTexture(_glitterRT, Color.black);
            _regionResults.Clear();
            _undoHead = 0;
            _undoCount = 0;

            if (_regionMapTex != null)
            {
                _coverageTracker.BuildFromRegionPixels(_regionPixels, _regionMapTex.width, _regionMapTex.height, _pageMeta.regions.Count);
            }

            _activeRegionId = 1;
            _canvasMat.SetFloat(ActiveRegionIdProp, _activeRegionId);
            SetPhase(ColoringPhase.ColoringRegions);
            HideTraceVisuals();
            UpdateHintRing();
            OnProgressUpdated?.Invoke(0f);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_phase == ColoringPhase.Completed) return;
            if (!TryGetCanvasUv(eventData, out var uv)) return;

            _isPointerDown = true;
            _lastPointerUv = uv;

            if (_phase == ColoringPhase.TracingOutline)
            {
                var tracePos = _traceTracker.EvaluatePosition(_traceTracker.Progress);
                _penFollower?.SetTargetNormalizedPosition(_canvasRect, tracePos, true, true);
                _penFollower?.SetNibColor(new Color(0.14f, 0.12f, 0.20f, 1f));
                return;
            }

            var tappedRegion = SampleRegionIdAtUv(uv);
            _strokeLockedRegionId = tappedRegion > 0 ? tappedRegion : _activeRegionId;

            if (_strokeLockedRegionId > 0 && _strokeLockedRegionId != _activeRegionId)
            {
                _activeRegionId = _strokeLockedRegionId;
                _canvasMat.SetFloat(ActiveRegionIdProp, _activeRegionId);
                UpdateHintRing();
                OnActiveRegionChanged?.Invoke(_activeRegionId);
            }

            PushUndoSnapshot(_strokeLockedRegionId);
            StampBrushDab(_strokeLockedRegionId, uv, _activeColor, _brushMode);
            _penFollower?.SetTargetNormalizedPosition(_canvasRect, uv, true, true);
            _penFollower?.SetNibColor(_activeColor);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_isPointerDown || _phase == ColoringPhase.Completed) return;
            if (!TryGetCanvasUv(eventData, out var uv)) return;

            var delta = Vector2.Distance(_lastPointerUv, uv);
            var speedNorm = Mathf.Clamp01(delta / 0.045f);

            if (_phase == ColoringPhase.TracingOutline)
            {
                var step = Mathf.Max(0.012f, delta * 0.45f);
                _traceTracker.Advance(step);
                UpdateTraceProgressVisual();

                var penUv = _traceTracker.EvaluatePosition(_traceTracker.Progress);
                _penFollower?.SetTargetNormalizedPosition(_canvasRect, penUv, true);
                _audio?.PlayTraceStep(speedNorm);
                _haptics?.PulseStrokeTick();

                if (_traceTracker.IsComplete)
                {
                    _isPointerDown = false;
                    CompleteTracePhase();
                }

                _lastPointerUv = uv;
                return;
            }

            if (_strokeLockedRegionId <= 0) return;

            // Interpolate dabs along fast drag vectors so marker strokes stay silky smooth.
            var steps = Mathf.Max(1, Mathf.CeilToInt(delta / DabStepUv));
            for (var i = 1; i <= steps; i++)
            {
                var t = i / (float)steps;
                var sampleUv = Vector2.Lerp(_lastPointerUv, uv, t);
                StampBrushDab(_strokeLockedRegionId, sampleUv, _activeColor, _brushMode);
            }

            _penFollower?.SetTargetNormalizedPosition(_canvasRect, uv, true);
            _audio?.PlayMarkerStroke(speedNorm);
            _haptics?.PulseStrokeTick();

            var coverage = _coverageTracker.GetRegionCoverage(_strokeLockedRegionId);
            if (coverage >= RegionAutoCompleteThreshold && !_coverageTracker.IsRegionCompleted(_strokeLockedRegionId))
            {
                var completedId = _strokeLockedRegionId;
                _isPointerDown = false;
                _strokeLockedRegionId = -1;
                CompleteRegionWithRippleAsync(completedId, _activeColor, _brushMode, uv).Forget();
            }

            _lastPointerUv = uv;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_isPointerDown) return;
            _isPointerDown = false;

            if (_phase == ColoringPhase.ColoringRegions && _strokeLockedRegionId > 0)
            {
                var coverage = _coverageTracker.GetRegionCoverage(_strokeLockedRegionId);
                if (coverage >= RegionAutoCompleteThreshold && !_coverageTracker.IsRegionCompleted(_strokeLockedRegionId))
                {
                    CompleteRegionWithRippleAsync(_strokeLockedRegionId, _activeColor, _brushMode, _lastPointerUv).Forget();
                }
            }

            _strokeLockedRegionId = -1;
            _penFollower?.Hide();
        }

        private void Update()
        {
            // Support smooth hold-to-trace even if the finger stays stationary on mobile.
            if (_isPointerDown && _phase == ColoringPhase.TracingOutline && !_traceTracker.IsComplete)
            {
                _traceTracker.Advance(Time.unscaledDeltaTime * 0.42f);
                UpdateTraceProgressVisual();

                var penUv = _traceTracker.EvaluatePosition(_traceTracker.Progress);
                _penFollower?.SetTargetNormalizedPosition(_canvasRect, penUv, true);
                _audio?.PlayTraceStep(0.5f);
                _haptics?.PulseStrokeTick();

                if (_traceTracker.IsComplete)
                {
                    _isPointerDown = false;
                    CompleteTracePhase();
                }
            }
        }

        private void StampBrushDab(int regionId, Vector2 uv, Color color, BrushMode mode)
        {
            if (regionId <= 0) return;

            _stampMat.SetTexture(RegionMapTexId, _regionMapTex);
            _stampMat.SetTexture(MainTexId, _brushMaskTex != null ? _brushMaskTex : Texture2D.whiteTexture);
            _stampMat.SetTexture(CrayonTexId, _crayonGrainTex != null ? _crayonGrainTex : Texture2D.whiteTexture);
            _stampMat.SetTexture(GlitterTexId, _glitterSparkleTex != null ? _glitterSparkleTex : Texture2D.blackTexture);
            _stampMat.SetColor(BrushColorId, color);
            _stampMat.SetVector(BrushParamsId, new Vector4(uv.x, uv.y, BrushRadiusUv, 0.35f));
            _stampMat.SetFloat(TargetRegionIdProp, regionId);
            _stampMat.SetFloat(BrushModeProp, (int)mode);
            _stampMat.SetFloat(GrainStrengthProp, _grainStrength);
            _stampMat.SetFloat(FillModeProp, 0f);

            Graphics.Blit(_brushMaskTex != null ? _brushMaskTex : Texture2D.whiteTexture, _paintRT, _stampMat);

            // Update lightweight glitter mask so Glitter-painted pixels twinkle continuously.
            if (mode == BrushMode.Glitter)
            {
                _glitterStampMat.SetTexture(RegionMapTexId, _regionMapTex);
                _glitterStampMat.SetTexture(MainTexId, _brushMaskTex != null ? _brushMaskTex : Texture2D.whiteTexture);
                _glitterStampMat.SetColor(BrushColorId, Color.white);
                _glitterStampMat.SetVector(BrushParamsId, new Vector4(uv.x, uv.y, BrushRadiusUv, 0.35f));
                _glitterStampMat.SetFloat(TargetRegionIdProp, regionId);
                _glitterStampMat.SetFloat(BrushModeProp, 0f);
                _glitterStampMat.SetFloat(FillModeProp, 0f);
                Graphics.Blit(Texture2D.whiteTexture, _glitterRT, _glitterStampMat);
            }

            _coverageTracker.MarkBrushDab(regionId, uv, BrushRadiusUv * 0.9f);
            OnProgressUpdated?.Invoke(GetOverallProgress());
        }

        private async UniTaskVoid CompleteRegionWithRippleAsync(int regionId, Color color, BrushMode mode, Vector2 originUv)
        {
            CancelActiveRipple();
            _rippleCts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
            var token = _rippleCts.Token;

            _coverageTracker.MarkRegionComplete(regionId);
            RecordRegionColor(regionId, color, mode);

            _audio?.PlayRegionPop(regionId);
            _haptics?.PulseRegionPop();
            EmitParticlesAtUv(originUv, color);

            var duration = 0.24f;
            var elapsed = 0f;

            try
            {
                while (elapsed < duration)
                {
                    token.ThrowIfCancellationRequested();
                    elapsed += Time.unscaledDeltaTime;
                    var radius = Mathf.Lerp(0.05f, 1.45f, Mathf.SmoothStep(0f, 1f, elapsed / duration));
                    StampRipple(regionId, originUv, radius, color, mode);
                    await UniTask.Yield(PlayerLoopTiming.Update, token);
                }

                StampRipple(regionId, originUv, 1.5f, color, mode);
                OnRegionCompleted?.Invoke(regionId, color);
                OnProgressUpdated?.Invoke(GetOverallProgress());

                if (_coverageTracker.GetCompletedRegionCount() >= TotalRegionCount && TotalRegionCount > 0)
                {
                    SetPhase(ColoringPhase.Completed);
                    _audio?.PlayLevelComplete();
                    _haptics?.PulseCelebration();
                    EmitParticlesAtUv(new Vector2(0.5f, 0.5f), color);
                    await UniTask.Delay(TimeSpan.FromSeconds(0.55f), cancellationToken: token);
                    OnPageCompleted?.Invoke();
                }
                else
                {
                    SelectNextIncompleteRegion();
                    UpdateHintRing();
                }
            }
            catch (OperationCanceledException)
            {
                // Cancelled on undo/reset/destroy.
            }
        }

        private void InstantFillRegion(int regionId, Color color, BrushMode mode, bool notify)
        {
            _coverageTracker.MarkRegionComplete(regionId);
            RecordRegionColor(regionId, color, mode);
            StampRipple(regionId, new Vector2(0.5f, 0.5f), 1.5f, color, mode);

            if (notify)
            {
                OnRegionCompleted?.Invoke(regionId, color);
                OnProgressUpdated?.Invoke(GetOverallProgress());
            }
        }

        private void StampRipple(int regionId, Vector2 originUv, float radius, Color color, BrushMode mode)
        {
            _stampMat.SetTexture(RegionMapTexId, _regionMapTex);
            _stampMat.SetTexture(CrayonTexId, _crayonGrainTex != null ? _crayonGrainTex : Texture2D.whiteTexture);
            _stampMat.SetTexture(GlitterTexId, _glitterSparkleTex != null ? _glitterSparkleTex : Texture2D.blackTexture);
            _stampMat.SetColor(BrushColorId, color);
            _stampMat.SetVector(BrushParamsId, new Vector4(originUv.x, originUv.y, radius, 0.08f));
            _stampMat.SetFloat(TargetRegionIdProp, regionId);
            _stampMat.SetFloat(BrushModeProp, (int)mode);
            _stampMat.SetFloat(GrainStrengthProp, _grainStrength);
            _stampMat.SetFloat(FillModeProp, 1f);
            Graphics.Blit(Texture2D.whiteTexture, _paintRT, _stampMat);

            if (mode == BrushMode.Glitter)
            {
                _glitterStampMat.SetTexture(RegionMapTexId, _regionMapTex);
                _glitterStampMat.SetColor(BrushColorId, Color.white);
                _glitterStampMat.SetVector(BrushParamsId, new Vector4(originUv.x, originUv.y, radius, 0.08f));
                _glitterStampMat.SetFloat(TargetRegionIdProp, regionId);
                _glitterStampMat.SetFloat(BrushModeProp, 0f);
                _glitterStampMat.SetFloat(FillModeProp, 1f);
                Graphics.Blit(Texture2D.whiteTexture, _glitterRT, _glitterStampMat);
            }
        }

        private void CompleteTracePhase()
        {
            HideTraceVisuals();
            _penFollower?.Hide();
            SetPhase(ColoringPhase.ColoringRegions);
            _audio?.PlayRegionPop(0);
            _haptics?.PulseRegionPop();
            EmitParticlesAtUv(new Vector2(0.5f, 0.5f), _activeColor);
            SelectNextIncompleteRegion();
            UpdateHintRing();
            OnProgressUpdated?.Invoke(GetOverallProgress());
        }

        private void SetPhase(ColoringPhase nextPhase)
        {
            _phase = nextPhase;
            if (_canvasMat != null)
            {
                _canvasMat.SetTexture(OutlineTexId, nextPhase == ColoringPhase.TracingOutline ? Texture2D.blackTexture : _outlineTex);
                _canvasMat.SetFloat(ActiveRegionIdProp, nextPhase == ColoringPhase.ColoringRegions ? _activeRegionId : 0f);
            }
            OnPhaseChanged?.Invoke(nextPhase);
        }

        private void SelectNextIncompleteRegion()
        {
            if (_pageMeta == null || _pageMeta.regions.Count == 0)
            {
                _activeRegionId = 0;
                return;
            }

            for (var i = 0; i < _pageMeta.regions.Count; i++)
            {
                var rId = _pageMeta.regions[i].id;
                if (!_coverageTracker.IsRegionCompleted(rId))
                {
                    _activeRegionId = rId;
                    _canvasMat?.SetFloat(ActiveRegionIdProp, _activeRegionId);
                    OnActiveRegionChanged?.Invoke(_activeRegionId);
                    return;
                }
            }
        }

        private void BindShaderTextures()
        {
            if (_canvasMat == null) return;
            _canvasMat.SetTexture(PaperTexId, _paperGrainTex != null ? _paperGrainTex : Texture2D.whiteTexture);
            _canvasMat.SetTexture(PaintTexId, _paintRT);
            _canvasMat.SetTexture(RegionMapTexId, _regionMapTex != null ? _regionMapTex : Texture2D.blackTexture);
            _canvasMat.SetTexture(OutlineTexId, _outlineTex != null ? _outlineTex : Texture2D.blackTexture);
            _canvasMat.SetTexture(GlitterMaskRtId, _glitterRT);
            _canvasMat.SetTexture(GlitterTexId, _glitterSparkleTex != null ? _glitterSparkleTex : Texture2D.blackTexture);
        }

        private void BuildTraceVisuals()
        {
            if (_guideTraceLine == null || _inkedTraceLine == null || _canvasRect == null) return;

            _traceWorldPoints.Clear();
            var count = _traceTracker.PointCount;
            var rect = _canvasRect.rect;

            for (var i = 0; i < count; i++)
            {
                var uv = _traceTracker.GetPoint(i);
                var local = new Vector3((uv.x - 0.5f) * rect.width, (uv.y - 0.5f) * rect.height, -1f);
                _traceWorldPoints.Add(_canvasRect.TransformPoint(local));
            }

            _guideTraceLine.gameObject.SetActive(true);
            _guideTraceLine.positionCount = _traceWorldPoints.Count;
            for (var i = 0; i < _traceWorldPoints.Count; i++)
            {
                _guideTraceLine.SetPosition(i, _traceWorldPoints[i]);
            }

            _inkedTraceLine.gameObject.SetActive(true);
            _inkedTraceLine.positionCount = 0;
        }

        private void UpdateTraceProgressVisual()
        {
            if (_inkedTraceLine == null || _traceWorldPoints.Count == 0) return;
            var visibleCount = Mathf.Clamp(Mathf.CeilToInt(_traceTracker.Progress * _traceWorldPoints.Count), 1, _traceWorldPoints.Count);
            _inkedTraceLine.positionCount = visibleCount;
            for (var i = 0; i < visibleCount; i++)
            {
                _inkedTraceLine.SetPosition(i, _traceWorldPoints[i]);
            }
            OnProgressUpdated?.Invoke(GetOverallProgress());
        }

        private void HideTraceVisuals()
        {
            if (_guideTraceLine != null) _guideTraceLine.gameObject.SetActive(false);
            if (_inkedTraceLine != null) _inkedTraceLine.gameObject.SetActive(false);
        }

        private void UpdateHintRing()
        {
            if (_hintRingRect == null || _canvasRect == null) return;

            if (_phase != ColoringPhase.ColoringRegions || _activeRegionId <= 0)
            {
                _hintRingRect.gameObject.SetActive(false);
                return;
            }

            var meta = GetRegionMeta(_activeRegionId);
            if (meta == null)
            {
                _hintRingRect.gameObject.SetActive(false);
                return;
            }

            var rect = _canvasRect.rect;
            _hintRingRect.gameObject.SetActive(true);
            _hintRingRect.anchoredPosition = new Vector2((meta.centroidX - 0.5f) * rect.width, (meta.centroidY - 0.5f) * rect.height);
        }

        private void EmitParticlesAtUv(Vector2 uv, Color color)
        {
            if (_popParticles == null || _canvasRect == null) return;
            var rect = _canvasRect.rect;
            var local = new Vector3((uv.x - 0.5f) * rect.width, (uv.y - 0.5f) * rect.height, -2f);
            _popParticles.transform.position = _canvasRect.TransformPoint(local);
            var main = _popParticles.main;
            main.startColor = color;
            _popParticles.Play();
        }

        private bool TryGetCanvasUv(PointerEventData eventData, out Vector2 uv)
        {
            uv = default;
            if (_canvasRect == null) return false;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _canvasRect, eventData.position, eventData.pressEventCamera, out var localPoint))
            {
                return false;
            }

            var rect = _canvasRect.rect;
            if (rect.width <= 0f || rect.height <= 0f) return false;

            uv = new Vector2(
                Mathf.Clamp01((localPoint.x - rect.x) / rect.width),
                Mathf.Clamp01((localPoint.y - rect.y) / rect.height));
            return true;
        }

        private int SampleRegionIdAtUv(Vector2 uv)
        {
            if (_regionPixels == null || _regionMapTex == null) return _activeRegionId;
            var px = Mathf.Clamp(Mathf.RoundToInt(uv.x * (_regionMapTex.width - 1)), 0, _regionMapTex.width - 1);
            var py = Mathf.Clamp(Mathf.RoundToInt(uv.y * (_regionMapTex.height - 1)), 0, _regionMapTex.height - 1);
            return _regionPixels[py * _regionMapTex.width + px].r;
        }

        private PageRegionMeta GetRegionMeta(int regionId)
        {
            if (_pageMeta == null) return null;
            for (var i = 0; i < _pageMeta.regions.Count; i++)
            {
                if (_pageMeta.regions[i].id == regionId) return _pageMeta.regions[i];
            }
            return null;
        }

        private void RecordRegionColor(int regionId, Color color, BrushMode mode)
        {
            var hex = "#" + ColorUtility.ToHtmlStringRGB(color);
            for (var i = 0; i < _regionResults.Count; i++)
            {
                if (_regionResults[i].regionId == regionId)
                {
                    _regionResults[i].colorHex = hex;
                    _regionResults[i].brushMode = (int)mode;
                    return;
                }
            }

            _regionResults.Add(new RegionColorEntry
            {
                regionId = regionId,
                colorHex = hex,
                brushMode = (int)mode
            });
        }

        private void RemoveRegionResult(int regionId)
        {
            for (var i = _regionResults.Count - 1; i >= 0; i--)
            {
                if (_regionResults[i].regionId == regionId)
                {
                    _regionResults.RemoveAt(i);
                }
            }
        }

        private float GetOverallProgress()
        {
            if (_phase == ColoringPhase.TracingOutline) return _traceTracker.Progress * 0.2f;
            var total = Mathf.Max(1, TotalRegionCount);
            return 0.2f + 0.8f * ((float)_coverageTracker.GetCompletedRegionCount() / total);
        }

        private void PushUndoSnapshot(int regionId)
        {
            if (_undoRing[_undoHead] == null) return;
            Graphics.Blit(_paintRT, _undoRing[_undoHead]);
            _undoRegionIds[_undoHead] = regionId;
            _undoHead = (_undoHead + 1) % UndoCapacity;
            if (_undoCount < UndoCapacity) _undoCount++;
        }

        private void CancelActiveRipple()
        {
            if (_rippleCts != null)
            {
                _rippleCts.Cancel();
                _rippleCts.Dispose();
                _rippleCts = null;
            }
        }

        private static void ClearRenderTexture(RenderTexture rt, Color clearColor)
        {
            if (rt == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, clearColor);
            RenderTexture.active = prev;
        }

        private void OnDestroy()
        {
            CancelActiveRipple();
            if (_canvasMat != null) Destroy(_canvasMat);
            if (_stampMat != null) Destroy(_stampMat);
            if (_glitterStampMat != null) Destroy(_glitterStampMat);
            if (_paintRT != null) { _paintRT.Release(); Destroy(_paintRT); }
            if (_glitterRT != null) { _glitterRT.Release(); Destroy(_glitterRT); }
            for (var i = 0; i < UndoCapacity; i++)
            {
                if (_undoRing[i] != null) { _undoRing[i].Release(); Destroy(_undoRing[i]); }
            }
        }
    }
}
