using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Data;
using ChromaPop.Services;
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
    /// Portrait main hub displaying categorized coloring book pages, completion stars, wallet, and shop/settings access.
    /// </summary>
    public sealed class HomeGalleryWidget : MonoBehaviour, IWidget, IInjectable
    {
        private static readonly string[] Categories =
        {
            "All", "Cozy Treats", "Cute Critters", "Botanical Zen", "Dreamy Objects"
        };

        [Header("Header")]
        [SerializeField] private TMP_Text _coinsText;
        [SerializeField] private Button _shopButton;
        [SerializeField] private Button _settingsButton;

        [Header("Category Tabs")]
        [SerializeField] private Transform _categoryTabContainer;
        [SerializeField] private Button _categoryTabPrefab;

        [Header("Gallery Grid")]
        [SerializeField] private Transform _cardContainer;
        [SerializeField] private PageCardView _cardPrefab;

        private readonly List<PageCardView> _cardViews = new();
        private readonly List<Button> _categoryButtons = new();
        private readonly Dictionary<string, Texture2D> _outlineTexCache = new();
        private readonly Dictionary<string, Sprite> _outlineSpriteCache = new();

        private IColoringProgressService _progress;
        private IAudioCueService _audio;
        private IHapticsService _haptics;
        private string _selectedCategory = "All";
        private CancellationTokenSource _cts;
        private bool _isTransitioning;

        public GameObject GameObject => gameObject;
        public Transform Transform => transform;

        public void Inject(IResolver resolver)
        {
            _progress = resolver.Resolve<IColoringProgressService>();
            resolver.TryResolve(out _audio);
            resolver.TryResolve(out _haptics);
        }

        public void Initialize()
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());

            if (_shopButton != null) _shopButton.onClick.AddListener(UniTask.UnityAction(OpenShopAsync, _cts.Token));
            if (_settingsButton != null) _settingsButton.onClick.AddListener(UniTask.UnityAction(OpenSettingsAsync, _cts.Token));

            if (_progress != null)
            {
                _progress.OnCoinsChanged += HandleCoinsChanged;
                _progress.OnProgressChanged += HandleProgressChanged;
            }

            BuildCategoryTabs();
            RefreshAsync(_cts.Token).Forget();
        }

        public void Reset()
        {
            if (_shopButton != null) _shopButton.onClick.RemoveAllListeners();
            if (_settingsButton != null) _settingsButton.onClick.RemoveAllListeners();

            if (_progress != null)
            {
                _progress.OnCoinsChanged -= HandleCoinsChanged;
                _progress.OnProgressChanged -= HandleProgressChanged;
            }

            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            foreach (var kv in _outlineSpriteCache)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _outlineSpriteCache.Clear();

            foreach (var kv in _outlineTexCache)
            {
                if (kv.Value != null) UniResources.DisposeAsset(kv.Value);
            }
            _outlineTexCache.Clear();
        }

        private void BuildCategoryTabs()
        {
            if (_categoryTabContainer == null || _categoryTabPrefab == null) return;

            for (var i = 0; i < _categoryButtons.Count; i++)
            {
                if (_categoryButtons[i] != null) Destroy(_categoryButtons[i].gameObject);
            }
            _categoryButtons.Clear();

            for (var i = 0; i < Categories.Length; i++)
            {
                var cat = Categories[i];
                var btn = Instantiate(_categoryTabPrefab, _categoryTabContainer);
                btn.gameObject.SetActive(true);
                var label = btn.GetComponentInChildren<TMP_Text>();
                if (label != null) label.text = cat;

                var captured = cat;
                btn.onClick.AddListener(() =>
                {
                    _audio?.PlaySwatchClick();
                    _haptics?.PulseSelection();
                    _selectedCategory = captured;
                    UpdateCategoryTabVisuals();
                    RebuildCards();
                });

                _categoryButtons.Add(btn);
            }

            UpdateCategoryTabVisuals();
        }

        private void UpdateCategoryTabVisuals()
        {
            for (var i = 0; i < _categoryButtons.Count && i < Categories.Length; i++)
            {
                var btn = _categoryButtons[i];
                var active = Categories[i] == _selectedCategory;
                var img = btn.GetComponent<Image>();
                if (img != null)
                {
                    img.color = active
                        ? new Color(1f, 0.42f, 0.56f, 1f)
                        : new Color(1f, 1f, 1f, 0.85f);
                }

                var label = btn.GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    label.color = active ? Color.white : new Color(0.24f, 0.21f, 0.30f, 1f);
                }
            }
        }

        private async UniTaskVoid RefreshAsync(CancellationToken cToken)
        {
            if (_progress == null) return;

            UpdateCoinsText(_progress.Coins);

            try
            {
                var pages = _progress.Pages;
                for (var i = 0; i < pages.Count; i++)
                {
                    cToken.ThrowIfCancellationRequested();
                    var page = pages[i];
                    if (!_outlineSpriteCache.ContainsKey(page.OutlineKey))
                    {
                        var tex = await UniResources.LoadAssetAsync<Texture2D>(page.OutlineKey, cToken: cToken);
                        if (tex != null)
                        {
                            _outlineTexCache[page.OutlineKey] = tex;
                            var sprite = Sprite.Create(
                                tex,
                                new Rect(0, 0, tex.width, tex.height),
                                new Vector2(0.5f, 0.5f),
                                100f);
                            _outlineSpriteCache[page.OutlineKey] = sprite;
                        }
                    }
                }

                RebuildCards();
            }
            catch (OperationCanceledException)
            {
                // Ignored on teardown.
            }
        }

        private void RebuildCards()
        {
            if (_cardContainer == null || _cardPrefab == null || _progress == null) return;

            for (var i = 0; i < _cardViews.Count; i++)
            {
                if (_cardViews[i] != null) Destroy(_cardViews[i].gameObject);
            }
            _cardViews.Clear();

            var pages = _progress.Pages;
            for (var i = 0; i < pages.Count; i++)
            {
                var page = pages[i];
                if (_selectedCategory != "All" && page.Category != _selectedCategory) continue;

                var card = Instantiate(_cardPrefab, _cardContainer);
                card.gameObject.SetActive(true);
                _outlineSpriteCache.TryGetValue(page.OutlineKey, out var outlineSprite);
                var record = _progress.GetPageRecord(page.Id);
                card.Bind(page, record, outlineSprite, HandleCardSelected);
                _cardViews.Add(card);
            }
        }

        private void HandleCardSelected(string pageId)
        {
            if (_isTransitioning || _progress == null) return;

            var page = _progress.GetPage(pageId);
            if (page == null) return;

            if (_progress.IsPageUnlocked(pageId))
            {
                _audio?.PlaySwatchClick();
                _haptics?.PulseSelection();
                OpenGameplayAsync(pageId, _cts.Token).Forget();
                return;
            }

            if (_progress.TryUnlockPage(pageId))
            {
                _audio?.PlayUnlockPen();
                _haptics?.PulseRegionPop();
                RebuildCards();
            }
            else
            {
                _audio?.PlaySwatchClick();
                for (var i = 0; i < _cardViews.Count; i++)
                {
                    _cardViews[i].PlayInsufficientShake();
                }
            }
        }

        private async UniTaskVoid OpenGameplayAsync(string pageId, CancellationToken cToken)
        {
            _isTransitioning = true;
            try
            {
                await UniWidgets.PushAsync<ColoringGameplayWidget>(new PageWidgetData(pageId), cToken);
            }
            catch (OperationCanceledException)
            {
                // Ignored.
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        private async UniTaskVoid OpenShopAsync(CancellationToken cToken)
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            await UniWidgets.PushAsync<PenShopWidget>(cToken);
        }

        private async UniTaskVoid OpenSettingsAsync(CancellationToken cToken)
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            await UniWidgets.PushAsync<SettingsWidget>(cToken);
        }

        private void HandleCoinsChanged(int coins) => UpdateCoinsText(coins);

        private void HandleProgressChanged() => RebuildCards();

        private void UpdateCoinsText(int coins)
        {
            if (_coinsText != null) _coinsText.text = coins.ToString();
        }
    }
}
