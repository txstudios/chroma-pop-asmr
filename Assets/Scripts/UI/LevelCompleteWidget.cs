using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Services;
using DG.Tweening;
using TMPro;
using UniTx.Core;
using UniTx.IoC;
using UniTx.Widgets;
using UnityEngine;
using UnityEngine.UI;

namespace ChromaPop.UI
{
    /// <summary>
    /// Celebratory portrait popup displayed upon completing a coloring page.
    /// </summary>
    public sealed class LevelCompleteWidget : MonoBehaviour, IWidget<LevelCompleteWidgetData>, IInjectable
    {
        [SerializeField] private RectTransform _panelCard;
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _coinsEarnedText;
        [SerializeField] private Image[] _starImages;
        [SerializeField] private Button _nextPageButton;
        [SerializeField] private Button _replayButton;
        [SerializeField] private Button _galleryButton;

        private IColoringProgressService _progress;
        private IAudioCueService _audio;
        private IHapticsService _haptics;
        private CancellationTokenSource _cts;

        public GameObject GameObject => gameObject;
        public Transform Transform => transform;
        public LevelCompleteWidgetData Data { get; private set; }

        public void Inject(IResolver resolver)
        {
            _progress = resolver.Resolve<IColoringProgressService>();
            resolver.TryResolve(out _audio);
            resolver.TryResolve(out _haptics);
        }

        public void SetData(IWidgetData widgetData)
        {
            Data = widgetData as LevelCompleteWidgetData;
        }

        public void Initialize()
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());

            if (_nextPageButton != null) _nextPageButton.onClick.AddListener(UniTask.UnityAction(OnNextPageAsync, _cts.Token));
            if (_replayButton != null) _replayButton.onClick.AddListener(UniTask.UnityAction(OnReplayAsync, _cts.Token));
            if (_galleryButton != null) _galleryButton.onClick.AddListener(UniTask.UnityAction(OnGalleryAsync, _cts.Token));

            BindData();
            AnimateInAsync(_cts.Token).Forget();
        }

        public void Reset()
        {
            if (_nextPageButton != null) _nextPageButton.onClick.RemoveAllListeners();
            if (_replayButton != null) _replayButton.onClick.RemoveAllListeners();
            if (_galleryButton != null) _galleryButton.onClick.RemoveAllListeners();

            _panelCard?.DOKill();
            if (_starImages != null)
            {
                for (var i = 0; i < _starImages.Length; i++)
                {
                    if (_starImages[i] != null) _starImages[i].transform.DOKill();
                }
            }

            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }

        private void BindData()
        {
            if (Data == null) return;
            var page = _progress?.GetPage(Data.PageId);
            if (_titleText != null) _titleText.text = page != null ? $"{page.DisplayName} Complete!" : "Masterpiece!";
            if (_coinsEarnedText != null) _coinsEarnedText.text = $"+{Data.CoinsEarned}";

            if (_starImages != null)
            {
                for (var i = 0; i < _starImages.Length; i++)
                {
                    if (_starImages[i] == null) continue;
                    _starImages[i].color = i < Data.Stars
                        ? new Color(1f, 0.78f, 0.22f, 1f)
                        : new Color(0.85f, 0.84f, 0.88f, 0.4f);
                    _starImages[i].transform.localScale = Vector3.zero;
                }
            }
        }

        private async UniTaskVoid AnimateInAsync(CancellationToken cToken)
        {
            if (_panelCard != null)
            {
                _panelCard.localScale = Vector3.one * 0.78f;
                _panelCard.DOScale(1f, 0.34f).SetEase(Ease.OutBack);
            }

            if (_starImages != null)
            {
                for (var i = 0; i < _starImages.Length; i++)
                {
                    if (_starImages[i] == null) continue;
                    await UniTask.Delay(120, cancellationToken: cToken);
                    _starImages[i].transform.DOScale(1f, 0.28f).SetEase(Ease.OutBack);
                }
            }
        }

        private async UniTaskVoid OnNextPageAsync(CancellationToken cToken)
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();

            var nextPageId = FindNextUnlockedPageId();
            await UniWidgets.PopAsync(cToken); // Pop LevelComplete
            await UniWidgets.PopAsync(cToken); // Pop current ColoringGameplay

            if (!string.IsNullOrEmpty(nextPageId))
            {
                await UniWidgets.PushAsync<ColoringGameplayWidget>(new PageWidgetData(nextPageId), cToken);
            }
        }

        private async UniTaskVoid OnReplayAsync(CancellationToken cToken)
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();

            var pageId = Data?.PageId;
            await UniWidgets.PopAsync(cToken);
            await UniWidgets.PopAsync(cToken);
            if (!string.IsNullOrEmpty(pageId))
            {
                await UniWidgets.PushAsync<ColoringGameplayWidget>(new PageWidgetData(pageId), cToken);
            }
        }

        private async UniTaskVoid OnGalleryAsync(CancellationToken cToken)
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            await UniWidgets.PopAsync(cToken);
            await UniWidgets.PopAsync(cToken);
        }

        private string FindNextUnlockedPageId()
        {
            if (_progress == null || Data == null) return null;
            var pages = _progress.Pages;
            var currentIndex = -1;
            for (var i = 0; i < pages.Count; i++)
            {
                if (pages[i].Id == Data.PageId) { currentIndex = i; break; }
            }

            for (var offset = 1; offset <= pages.Count; offset++)
            {
                var candidate = pages[(currentIndex + offset) % pages.Count];
                if (_progress.IsPageUnlocked(candidate.Id)) return candidate.Id;
            }

            return Data.PageId;
        }
    }
}
