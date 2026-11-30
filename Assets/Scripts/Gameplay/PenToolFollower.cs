using UnityEngine;
using UnityEngine.UI;

namespace ChromaPop.Gameplay
{
    /// <summary>
    /// Floating 2.5D marker/pencil tool that follows strokes with velocity tilt, press-down squash, and nib tinting.
    /// Zero per-frame heap allocations.
    /// </summary>
    public sealed class PenToolFollower : MonoBehaviour
    {
        [SerializeField] private RectTransform _penRect;
        [SerializeField] private Image _penBodyImage;
        [SerializeField] private Image _nibTintImage;
        [SerializeField] private Image _shadowImage;
        [SerializeField] private float _followSpeed = 24f;
        [SerializeField] private float _maxTiltDegrees = 22f;
        [SerializeField] private float _hoverScale = 1.04f;
        [SerializeField] private float _pressScale = 0.94f;
        [SerializeField] private Vector2 _hoverShadowOffset = new(14f, -18f);
        [SerializeField] private Vector2 _pressShadowOffset = new(5f, -7f);

        private Vector2 _targetAnchoredPos;
        private Vector2 _lastAnchoredPos;
        private float _currentTilt;
        private bool _isPressed;
        private bool _isVisible;

        private void Awake()
        {
            if (_penRect == null) _penRect = GetComponent<RectTransform>();
        }

        public void SetPenSkin(Sprite skinSprite)
        {
            if (_penBodyImage != null && skinSprite != null)
            {
                _penBodyImage.sprite = skinSprite;
            }
        }

        public void SetNibColor(Color color)
        {
            if (_nibTintImage != null)
            {
                _nibTintImage.color = color;
            }
        }

        public void SetTargetNormalizedPosition(RectTransform canvasRect, Vector2 uv, bool pressed, bool snap = false)
        {
            if (canvasRect == null || _penRect == null) return;

            var rect = canvasRect.rect;
            var localX = (uv.x - 0.5f) * rect.width;
            var localY = (uv.y - 0.5f) * rect.height;

            _targetAnchoredPos = new Vector2(localX, localY);
            _isPressed = pressed;

            if (!_isVisible)
            {
                _isVisible = true;
                gameObject.SetActive(true);
            }

            if (snap)
            {
                _penRect.anchoredPosition = _targetAnchoredPos;
                _lastAnchoredPos = _targetAnchoredPos;
            }
        }

        public void Hide()
        {
            _isPressed = false;
            _isVisible = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!_isVisible || _penRect == null) return;

            var dt = Time.unscaledDeltaTime;
            var lerpT = 1f - Mathf.Exp(-_followSpeed * dt);
            var nextPos = Vector2.Lerp(_penRect.anchoredPosition, _targetAnchoredPos, lerpT);
            var velX = dt > 0.0001f ? (nextPos.x - _lastAnchoredPos.x) / dt : 0f;
            _lastAnchoredPos = nextPos;
            _penRect.anchoredPosition = nextPos;

            var targetTilt = _isPressed
                ? Mathf.Clamp(-velX * 0.025f, -_maxTiltDegrees, _maxTiltDegrees)
                : 8f;
            _currentTilt = Mathf.Lerp(_currentTilt, targetTilt, 1f - Mathf.Exp(-16f * dt));
            _penRect.localRotation = Quaternion.Euler(0f, 0f, _currentTilt);

            var targetScale = _isPressed ? _pressScale : _hoverScale;
            var s = Mathf.Lerp(_penRect.localScale.x, targetScale, 1f - Mathf.Exp(-18f * dt));
            _penRect.localScale = new Vector3(s, s, 1f);

            if (_shadowImage != null)
            {
                var shadowRect = _shadowImage.rectTransform;
                var targetShadow = _isPressed ? _pressShadowOffset : _hoverShadowOffset;
                shadowRect.anchoredPosition = Vector2.Lerp(shadowRect.anchoredPosition, targetShadow, 1f - Mathf.Exp(-18f * dt));
            }
        }
    }
}
