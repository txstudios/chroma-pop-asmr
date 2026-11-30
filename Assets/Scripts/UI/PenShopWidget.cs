using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using ChromaPop.Data;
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
    /// Pen Skin shop modal allowing players to unlock and equip stylized markers and wands.
    /// </summary>
    public sealed class PenShopWidget : MonoBehaviour, IWidget, IInjectable
    {
        [SerializeField] private TMP_Text _coinsText;
        [SerializeField] private Button _closeButton;
        [SerializeField] private Transform _itemContainer;
        [SerializeField] private Button _itemButtonPrefab;

        private readonly List<Button> _itemButtons = new();
        private readonly Dictionary<string, Texture2D> _loadedTextures = new();
        private readonly Dictionary<string, Sprite> _loadedSprites = new();

        private IColoringProgressService _progress;
        private IAudioCueService _audio;
        private IHapticsService _haptics;
        private CancellationTokenSource _cts;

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
            if (_closeButton != null) _closeButton.onClick.AddListener(UniTask.UnityAction(CloseAsync, _cts.Token));

            if (_progress != null)
            {
                _progress.OnCoinsChanged += UpdateCoins;
                UpdateCoins(_progress.Coins);
            }

            LoadAndBuildAsync(_cts.Token).Forget();
        }

        public void Reset()
        {
            if (_closeButton != null) _closeButton.onClick.RemoveAllListeners();
            if (_progress != null) _progress.OnCoinsChanged -= UpdateCoins;

            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            foreach (var kv in _loadedSprites)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _loadedSprites.Clear();

            foreach (var kv in _loadedTextures)
            {
                if (kv.Value != null) UniResources.DisposeAsset(kv.Value);
            }
            _loadedTextures.Clear();
        }

        private async UniTaskVoid LoadAndBuildAsync(CancellationToken cToken)
        {
            if (_progress == null) return;

            try
            {
                var skins = _progress.PenSkins;
                for (var i = 0; i < skins.Count; i++)
                {
                    var skin = skins[i];
                    if (!_loadedSprites.ContainsKey(skin.SpriteKey))
                    {
                        var tex = await UniResources.LoadAssetAsync<Texture2D>(skin.SpriteKey, cToken: cToken);
                        if (tex != null)
                        {
                            _loadedTextures[skin.SpriteKey] = tex;
                            _loadedSprites[skin.SpriteKey] = Sprite.Create(
                                tex,
                                new Rect(0, 0, tex.width, tex.height),
                                new Vector2(0.5f, 0.5f),
                                100f);
                        }
                    }
                }

                RebuildItems();
            }
            catch (OperationCanceledException)
            {
                // Ignored.
            }
        }

        private void RebuildItems()
        {
            if (_itemContainer == null || _itemButtonPrefab == null || _progress == null) return;

            for (var i = 0; i < _itemButtons.Count; i++)
            {
                if (_itemButtons[i] != null) Destroy(_itemButtons[i].gameObject);
            }
            _itemButtons.Clear();

            var skins = _progress.PenSkins;
            for (var i = 0; i < skins.Count; i++)
            {
                var skin = skins[i];
                var btn = Instantiate(_itemButtonPrefab, _itemContainer);
                btn.gameObject.SetActive(true);

                var unlocked = _progress.IsPenUnlocked(skin.Id);
                var equipped = _progress.SelectedPenId == skin.Id;

                var label = btn.GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    label.text = equipped
                        ? $"{skin.DisplayName}\nEQUIPPED"
                        : unlocked
                            ? $"{skin.DisplayName}\nSELECT"
                            : $"{skin.DisplayName}\n{skin.UnlockCost} COINS";
                }

                var preview = btn.transform.Find("Preview")?.GetComponent<Image>();
                if (preview != null && _loadedSprites.TryGetValue(skin.SpriteKey, out var sprite))
                {
                    preview.sprite = sprite;
                }

                if (btn.image != null)
                {
                    btn.image.color = equipped
                        ? new Color(0.89f, 0.98f, 0.91f, 1f)
                        : Color.white;
                }

                var captured = skin;
                btn.onClick.AddListener(() => OnSkinClicked(captured, btn));
                _itemButtons.Add(btn);
            }
        }

        private void OnSkinClicked(PenSkinData skin, Button btn)
        {
            if (_progress == null) return;

            if (_progress.IsPenUnlocked(skin.Id))
            {
                _audio?.PlaySwatchClick();
                _haptics?.PulseSelection();
                _progress.SelectPen(skin.Id);
                RebuildItems();
            }
            else if (_progress.TryUnlockPen(skin.Id))
            {
                _audio?.PlayUnlockPen();
                _haptics?.PulseRegionPop();
                RebuildItems();
            }
            else
            {
                _audio?.PlaySwatchClick();
                btn.transform.DOShakePosition(0.25f, new Vector3(8f, 0f, 0f), 12, 0f);
            }
        }

        private void UpdateCoins(int coins)
        {
            if (_coinsText != null) _coinsText.text = coins.ToString();
        }

        private async UniTaskVoid CloseAsync(CancellationToken cToken)
        {
            _audio?.PlaySwatchClick();
            _haptics?.PulseSelection();
            await UniWidgets.PopAsync(cToken);
        }
    }
}
