using System;
using ChromaPop.Data;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChromaPop.UI
{
    /// <summary>
    /// Individual portrait coloring book card inside HomeGalleryWidget.
    /// </summary>
    public sealed class PageCardView : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private Image _cardBackground;
        [SerializeField] private Image _thumbnailOutline;
        [SerializeField] private Image _completedTintBackdrop;
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _categoryText;
        [SerializeField] private GameObject _lockBadge;
        [SerializeField] private TMP_Text _unlockCostText;
        [SerializeField] private GameObject _completedBadge;
        [SerializeField] private Image[] _starIcons;

        private string _pageId;
        private Action<string> _onSelected;

        private void Awake()
        {
            if (_button != null) _button.onClick.AddListener(HandleClicked);
        }

        private void OnDestroy()
        {
            if (_button != null) _button.onClick.RemoveListener(HandleClicked);
            transform.DOKill();
        }

        public void Bind(PageData page, PageSaveRecord record, Sprite outlineSprite, Action<string> onSelected)
        {
            _pageId = page.Id;
            _onSelected = onSelected;

            if (_titleText != null) _titleText.text = page.DisplayName;
            if (_categoryText != null) _categoryText.text = page.Category;
            if (_thumbnailOutline != null) _thumbnailOutline.sprite = outlineSprite;

            var unlocked = record != null && record.unlocked;
            var completed = record != null && record.completed;
            var stars = record != null ? record.bestStars : 0;

            if (_lockBadge != null) _lockBadge.SetActive(!unlocked);
            if (_unlockCostText != null) _unlockCostText.text = page.UnlockCost.ToString();
            if (_completedBadge != null) _completedBadge.SetActive(completed);

            if (_completedTintBackdrop != null)
            {
                _completedTintBackdrop.color = completed
                    ? new Color(0.95f, 0.98f, 0.94f, 1f)
                    : new Color(0.99f, 0.97f, 0.94f, 1f);
            }

            if (_starIcons != null)
            {
                for (var i = 0; i < _starIcons.Length; i++)
                {
                    if (_starIcons[i] != null)
                    {
                        _starIcons[i].color = i < stars
                            ? new Color(1f, 0.78f, 0.22f, 1f)
                            : new Color(0.82f, 0.80f, 0.85f, 0.45f);
                    }
                }
            }
        }

        public void PlayUnlockPop()
        {
            transform.DOKill();
            transform.localScale = Vector3.one * 0.9f;
            transform.DOScale(1f, 0.28f).SetEase(Ease.OutBack);
        }

        public void PlayInsufficientShake()
        {
            transform.DOKill();
            transform.DOShakePosition(0.28f, new Vector3(10f, 0f, 0f), 14, 0f);
        }

        private void HandleClicked()
        {
            _onSelected?.Invoke(_pageId);
        }
    }
}
