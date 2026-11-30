using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Data;
using ChromaPop.Gameplay;
using ChromaPop.Services;
using DG.Tweening;
using TMPro;
using UniTx.Core;
using UniTx.IoC;
using UniTx.Resources;
using UniTx.Widgets;
using UnityEngine;
using UnityEngine.UI;

namespace ChromaPop.UI
{
    /// <summary>
    /// Portrait coloring canvas screen with top safe-area tools, floating artboard,
    /// target swatch suggestion badge, brush style switcher, and thumb-zone color palette.
    /// </summary>
    public sealed class ColoringGameplayWidget : MonoBehaviour, IWidget<PageWidgetData>, IInjectable
    {
        private static readonly string[] ExtraCreativePalette =
        {
            "#FF6B8B", "#FF9F43", "#FFD166", "#5CD89B", "#4ECDC4", "#6FA8FF", "#B388FF", "#F78FB3"
        };

        [Header("Core References")]
        [SerializeField] private ColoringCanvasController _canvasController;
        [SerializeField] private PenToolFollower _penFollower;

        [Header("Top Bar")]
        [SerializeField] private Button _backButton;
        [SerializeField] private Button _undoButton;
        [SerializeField] private Button _hintButton;
        [SerializeField] private Button _resetButton;
        [SerializeField] private TMP_Text _pageTitleText;
        [SerializeField] private TMP_Text _phasePromptText;
        [SerializeField] private Image _progressFillBar;

        [Header("Target Guide")]
        [SerializeField] private Image _targetColorPreview;
        [SerializeField] private TMP_Text _targetRegionNameText;

        [Header("Thumb Palette & Brush Styles")]
        [SerializeField] private Transform _swatchContainer;
        [SerializeField] private Button _swatchButtonPrefab;
        [SerializeField] private Transform _brushStyleContainer;
        [SerializeField] private Button _brushStyleButtonPrefab;

        private readonly List<Button> _swatchButtons = new();
        private readonly List<Color> _swatchColors = new();
        private readonly List<Button> _brushButtons = new();

        private IColoringProgressService _progress;
        private IAudioCueService _audio;
        private IHapticsService _haptics;

        private PageData _pageData;
        private PageMetaDocument _pageMeta;
        private Texture2D _outlineTex;
        private Texture2D _regionMapTex;
        private Texture2D _penSkinTex;
        private Sprite _penSkinSprite;
        private TextAsset _metaAsset;

        private int _selectedSwatchIndex;
        private int _suggestedMatchCount;
        private CancellationTokenSource _cts;
        private bool _isCompleting;

        public GameObject GameObject => gameObject;
        public Transform Transform => transform;
        public PageWidgetData Data { get; private set; }

        public void Inject(IResolver resolver)
        {
            _progress = resolver.Resolve<IColoringProgressService>();
            resolver.TryResolve(out _audio);
            resolver.TryResolve(out _haptics);
        }

        public void SetData(IWidgetData widgetData)
        {
            Data = widgetData as PageWidgetData;
        }

        public void Initialize()
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
            _suggestedMatchCount = 0;
            _isCompleting = false;

            if (_canvasController != null)
            {
                _canvasController.BindServices(_audio, _haptics);
                _canvasController.OnPhaseChanged += HandlePhaseChanged;
                _canvasController.OnActiveRegionChanged += HandleActiveRegionChanged;
                _canvasController.OnRegionCompleted += HandleRegionCompleted;
                _canvasController.OnProgressUpdated += HandleProgressUpdated;
                _canvasController.OnPageCompleted += HandlePageCompleted;
            }

            if (_backButton != null) _backButton.onClick.AddListener(UniTask.UnityAction(CloseAsync, _cts.Token));
            if (_undoButton != null) _undoButton.onClick.AddListener(HandleUndoClicked);
            if (_hintButton != null) _hintButton.onClick.AddListener(HandleHintClicked);
            if (_resetButton != null) _resetButton.onClick.AddListener(HandleResetClicked);

            if (_progress != null)
            {
                _progress.OnProgressChanged += RefreshPenAndBrushes;
            }

            LoadPageAssetsAsync(_cts.Token).Forget();
        }

        public void Reset()
        {
            _audio?.StopActiveStrokes();

            if (_canvasController != null)
            {
                _canvasController.OnPhaseChanged -= HandlePhaseChanged;
                _canvasController.OnActiveRegionChanged -= HandleActiveRegionChanged;
                _canvasController.OnRegionCompleted -= HandleRegionCompleted;
                _canvasController.OnProgressUpdated -= HandleProgressUpdated;
                _canvasController.OnPageCompleted -= HandlePageCompleted;
            }

            if (_backButton != null) _backButton.onClick.RemoveAllListeners();
            if (_undoButton != null) _undoButton.onClick.RemoveAllListeners();
            if (_hintButton != null) _hintButton.onClick.RemoveAllListeners();
            if (_resetButton != null) _resetButton.onClick.RemoveAllListeners();

            if (_progress != null)
            {
                _progress.OnProgressChanged -= RefreshPenAndBrushes;
            }

            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            ReleaseLoadedAssets();
        }

        private async UniTaskVoid LoadPageAssetsAsync(CancellationToken cToken)
        {
            if (_progress == null || Data == null) return;

            _pageData = _progress.GetPage(Data.PageId);
            if (_pageData == null) return;

            if (_pageTitleText != null) _pageTitleText.text = _pageData.DisplayName;

            try
            {
                var outlineTask = UniResources.LoadAssetAsync<Texture2D>(_pageData.OutlineKey, cToken: cToken);
                var regionsTask = UniResources.LoadAssetAsync<Texture2D>(_pageData.RegionMapKey, cToken: cToken);
                var metaTask = UniResources.LoadAssetAsync<TextAsset>(_pageData.MetaKey, cToken: cToken);

                var (outline, regions, metaText) = await UniTask.WhenAll(outlineTask, regionsTask, metaTask);
                _outlineTex = outline;
                _regionMapTex = regions;
                _metaAsset = metaText;

                _pageMeta = _metaAsset != null
                    ? JsonUtility.FromJson<PageMetaDocument>(_metaAsset.text)
                    : new PageMetaDocument { id = _pageData.Id };

                await LoadEquippedPenSpriteAsync(cToken);
                BuildBrushStyleButtons();
                BuildSwatchPalette();

                var record = _progress.GetPageRecord(_pageData.Id);
                _canvasController.LoadPage(_outlineTex, _regionMapTex, _pageMeta, _progress.TracePhaseEnabled, record);
                RefreshTargetGuide();
                UpdateUndoButtonState();
            }
            catch (OperationCanceledException)
            {
                // Ignored.
            }
        }

        private async UniTask LoadEquippedPenSpriteAsync(CancellationToken cToken)
        {
            if (_progress == null || _penFollower == null) return;

            var skin = _progress.GetPenSkin(_progress.SelectedPenId);
            if (skin == null) return;

            if (_penSkinSprite != null)
            {
                Destroy(_penSkinSprite);
                _penSkinSprite = null;
            }

            if (_penSkinTex != null)
            {
                UniResources.DisposeAsset(_penSkinTex);
                _penSkinTex = null;
            }

            _penSkinTex = await UniResources.LoadAssetAsync<Texture2D>(skin.SpriteKey, cToken: cToken);
            if (_penSkinTex != null)
            {
                _penSkinSprite = Sprite.Create(
                    _penSkinTex,
                    new Rect(0, 0, _penSkinTex.width, _penSkinTex.height),
                    new Vector2(0.5f, 0.05f),
                    100f);
                _penFollower.SetPenSkin(_penSkinSprite);
            }
        }

        private void RefreshPenAndBrushes()
        {
            if (_cts == null) return;
            LoadEquippedPenSpriteAsync(_cts.Token).Forget();
            BuildBrushStyleButtons();
        }

        private void BuildSwatchPalette()
        {
            if (_swatchContainer == null || _swatchButtonPrefab == null) return;

            for (var i = 0; i < _swatchButtons.Count; i++)
            {
                if (_swatchButtons[i] != null) Destroy(_swatchButtons[i].gameObject);
            }
            _swatchButtons.Clear();
            _swatchColors.Clear();

            var seenHex = new HashSet<string>();

            if (_pageMeta != null)
            {
                for (var i = 0; i < _pageMeta.regions.Count; i++)
                {
                    var hex = _pageMeta.regions[i].suggestedHex;
                    if (!string.IsNullOrEmpty(hex) && seenHex.Add(hex.ToUpperInvariant()))
                    {
                        if (ColorUtility.TryParseHtmlString(hex, out var col)) _swatchColors.Add(col);
                    }
                }
            }

            for (var i = 0; i < ExtraCreativePalette.Length && _swatchColors.Count < 8; i++)
            {
                if (seenHex.Add(ExtraCreativePalette[i]))
                {
                    if (ColorUtility.TryParseHtmlString(ExtraCreativePalette[i], out var col)) _swatchColors.Add(col);
                }
            }

            for (var i = 0; i < _swatchColors.Count; i++)
            {
                var idx = i;
                var col = _swatchColors[i];
                var btn = Instantiate(_swatchButtonPrefab, _swatchContainer);
                btn.gameObject.SetActive(true);
                btn.image.color = col;
                btn.onClick.AddListener(() => SelectSwatch(idx, true));
                _swatchButtons.Add(btn);
            }

            if (_swatchColors.Count > 0) SelectSwatch(0, false);
        }

        private void BuildBrushStyleButtons()
        {
            if (_brushStyleContainer == null || _brushStyleButtonPrefab == null || _progress == null) return;

            for (var i = 0; i < _brushButtons.Count; i++)
            {
                if (_brushButtons[i] != null) Destroy(_brushButtons[i].gameObject);
            }
            _brushButtons.Clear();

            var styles = _progress.BrushStyles;
            for (var i = 0; i < styles.Count; i++)
            {
                var style = styles[i];
                var btn = Instantiate(_brushStyleButtonPrefab, _brushStyleContainer);
                btn.gameObject.SetActive(true);

                var unlocked = _progress.IsBrushUnlocked(style.Id);
                var selected = _progress.SelectedBrushId == style.Id;

                var label = btn.GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    label.text = unlocked ? style.DisplayName : $"{style.DisplayName} ({style.UnlockCost})";
                    label.color = selected ? Color.white : new Color(0.24f, 0.21f, 0.30f, 1f);
                }

                if (btn.image != null)
                {
                    btn.image.color = selected
                        ? new Color(0.55f, 0.44f, 0.96f, 1f)
                        : new Color(1f, 1f, 1f, unlocked ? 0.92f : 0.65f);
                }

                if (selected)
                {
                    _canvasController?.SetBrushStyle((BrushMode)style.ModeIndex, style.GrainStrength);
                }

                var captured = style;
                btn.onClick.AddListener(() => OnBrushStyleClicked(captured));
                _brushButtons.Add(btn);
            }
        }

        private void OnBrushStyleClicked(BrushStyleData style)
        {
            if (_progress == null) return;

            if (_progress.IsBrushUnlocked(style.Id))
            {
                _audio?.PlaySwatchClick();
                _haptics?.PulseSelection();
                _progress.SelectBrush(style.Id);
                _canvasController?.SetBrushStyle((BrushMode)style.ModeIndex, style.GrainStrength);
                BuildBrushStyleButtons();
            }
            else if (_progress.TryUnlockBrush(style.Id))
            {
                _audio?.PlayUnlockPen();
                _haptics?.PulseRegionPop();
                _canvasController?.SetBrushStyle((BrushMode)style.ModeIndex, style.GrainStrength);
                BuildBrushStyleButtons();
            }
            else
            {
                _audio?.PlaySwatchClick();
                if (_brushStyleContainer != null)
                {
                    _brushStyleContainer.DOShakePosition(0.25f, new Vector3(8f, 0f, 0f), 12, 0f);
                }
            }
        }

        private void SelectSwatch(int index, bool playFeedback)
        {
            if (index < 0 || index >= _swatchColors.Count) return;
            _selectedSwatchIndex = index;
            _canvasController?.SetBrushColor(_swatchColors[index]);

            if (playFeedback)
            {
                _audio?.PlaySwatchClick();
                _haptics?.PulseSelection();
            }

            for (var i = 0; i < _swatchButtons.Count; i++)
            {
                var btn = _swatchButtons[i];
                if (btn == null) continue;
                var targetScale = i == index ? 1.22f : 0.94f;
                btn.transform.DOKill();
                btn.transform.DOScale(targetScale, 0.18f).SetEase(Ease.OutBack);
            }
        }

        private void HandlePhaseChanged(ColoringPhase phase)
        {
            if (_phasePromptText != null)
            {
                _phasePromptText.text = phase switch
                {
                    ColoringPhase.TracingOutline => "Hold & Trace the Outline!",
                    ColoringPhase.ColoringRegions => "Scrub Inside the Lines!",
                    _ => "Masterpiece Complete!"
                };
            }

            RefreshTargetGuide();
            UpdateUndoButtonState();
        }

        private void HandleActiveRegionChanged(int regionId)
        {
            RefreshTargetGuide();
        }

        private void HandleRegionCompleted(int regionId, Color chosenColor)
        {
            UpdateUndoButtonState();

            if (_pageMeta == null) return;
            for (var i = 0; i < _pageMeta.regions.Count; i++)
            {
                if (_pageMeta.regions[i].id != regionId) continue;
                if (ColorUtility.TryParseHtmlString(_pageMeta.regions[i].suggestedHex, out var suggested))
                {
                    var dist = Vector3.Distance(
                        new Vector3(chosenColor.r, chosenColor.g, chosenColor.b),
                        new Vector3(suggested.r, suggested.g, suggested.b));
                    if (dist < 0.25f) _suggestedMatchCount++;
                }
                break;
            }
        }

        private void HandleProgressUpdated(float progress)
        {
            if (_progressFillBar != null)
            {
                _progressFillBar.fillAmount = Mathf.Clamp01(progress);
            }
        }

        private void HandlePageCompleted()
        {
            if (_isCompleting) return;
            _isCompleting = true;
            CompleteAndShowResultAsync(_cts.Token).Forget();
        }

        private async UniTaskVoid CompleteAndShowResultAsync(CancellationToken cToken)
        {
            if (_progress == null || _pageData == null) return;

            var total = Mathf.Max(1, _canvasController.TotalRegionCount);
            var matchRatio = (float)_suggestedMatchCount / total;
            var stars = matchRatio >= 0.7f ? 3 : 2;
            var coins = _progress.RecordPageCompletion(_pageData.Id, stars, _canvasController.ColoredRegions);

            try
            {
                await UniWidgets.PushAsync<LevelCompleteWidget>(
                    new LevelCompleteWidgetData(_pageData.Id, stars, coins), cToken);
            }
            catch (OperationCanceledException)
            {
                // Ignored.
            }
        }

        private void RefreshTargetGuide()
        {
            if (_pageMeta == null || _canvasController == null) return;

            var activeId = _canvasController.ActiveRegionId;
            PageRegionMeta target = null;
            for (var i = 0; i < _pageMeta.regions.Count; i++)
            {
                if (_pageMeta.regions[i].id == activeId)
                {
                    target = _pageMeta.regions[i];
                    break;
                }
            }

            if (target == null) return;

            if (_targetRegionNameText != null)
            {
                _targetRegionNameText.text = _canvasController.Phase == ColoringPhase.TracingOutline
                    ? "Step 1: Sketch"
                    : target.name;
            }

            if (_targetColorPreview != null && ColorUtility.TryParseHtmlString(target.suggestedHex, out var suggested))
            {
                _targetColorPreview.color = suggested;
            }

            // Auto-highlight closest matching swatch when advancing to a new region if user hasn't manually diverged.
            for (var i = 0; i < _swatchColors.Count; i++)
            {
                if (ColorUtility.TryParseHtmlString(target.suggestedHex, out var sug))
                {
                    var d = Vector3.Distance(
                        new Vector3(_swatchColors[i].r, _swatchColors[i].g, _swatchColors[i].b),
                        new Vector3(sug.r, sug.g, sug.b));
                    if (d < 0.05f)
                    {
                        SelectSwatch(i, false);
                        break;
                    }
                }
            }
        }

        private void UpdateUndoButtonState()
        {
            if (_undoButton != null && _canvasController != null)
            {
                _undoButton.interactable = _canvasController.CanUndo;
            }
        }

        private void HandleUndoClicked()
        {
            _canvasController?.UndoLastStroke();
            UpdateUndoButtonState();
        }

        private void HandleHintClicked()
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            _canvasController?.TriggerHintAutoFill();
        }

        private void HandleResetClicked()
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            _suggestedMatchCount = 0;
            _isCompleting = false;
            _canvasController?.ResetCanvas();
            UpdateUndoButtonState();
        }

        private async UniTaskVoid CloseAsync(CancellationToken cToken)
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            await UniWidgets.PopAsync(cToken);
        }

        private void ReleaseLoadedAssets()
        {
            if (_penSkinSprite != null) { Destroy(_penSkinSprite); _penSkinSprite = null; }
            if (_penSkinTex != null) { UniResources.DisposeAsset(_penSkinTex); _penSkinTex = null; }
            if (_outlineTex != null) { UniResources.DisposeAsset(_outlineTex); _outlineTex = null; }
            if (_regionMapTex != null) { UniResources.DisposeAsset(_regionMapTex); _regionMapTex = null; }
            if (_metaAsset != null) { UniResources.DisposeAsset(_metaAsset); _metaAsset = null; }
        }
    }
}
