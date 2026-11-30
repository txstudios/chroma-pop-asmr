using UnityEngine;

namespace ChromaPop.Services
{
    /// <summary>
    /// Mobile tactile haptic feedback abstraction for ASMR drawing and completion cues.
    /// </summary>
    public interface IHapticsService
    {
        bool IsEnabled { get; set; }
        void PulseStrokeTick();
        void PulseSelection();
        void PulseRegionPop();
        void PulseCelebration();
    }

    /// <summary>
    /// Platform-aware haptics implementation with zero allocations during active strokes.
    /// </summary>
    public sealed class HapticsService : IHapticsService
    {
        private float _lastStrokePulseTime;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _vibrator;
        private AndroidJavaClass _vibrationEffectClass;
        private int _sdkInt;
        private bool _androidInitialized;
#endif

        public bool IsEnabled { get; set; } = true;

        public void PulseStrokeTick()
        {
            if (!IsEnabled) return;
            var now = Time.unscaledTime;
            if (now - _lastStrokePulseTime < 0.055f) return;
            _lastStrokePulseTime = now;
            TriggerAndroidOrFallback(10, 40, false);
        }

        public void PulseSelection()
        {
            if (!IsEnabled) return;
            TriggerAndroidOrFallback(16, 75, false);
        }

        public void PulseRegionPop()
        {
            if (!IsEnabled) return;
            TriggerAndroidOrFallback(28, 130, true);
        }

        public void PulseCelebration()
        {
            if (!IsEnabled) return;
            TriggerAndroidOrFallback(55, 210, true);
        }

        private void TriggerAndroidOrFallback(long milliseconds, int amplitude, bool allowHandheldFallback)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            EnsureAndroidVibrator();
            if (_vibrator != null)
            {
                try
                {
                    if (_sdkInt >= 26 && _vibrationEffectClass != null)
                    {
                        using var effect = _vibrationEffectClass.CallStatic<AndroidJavaObject>(
                            "createOneShot", milliseconds, amplitude);
                        _vibrator.Call("vibrate", effect);
                        return;
                    }

                    _vibrator.Call("vibrate", milliseconds);
                    return;
                }
                catch
                {
                    // Fall back safely on restricted OEM devices.
                }
            }
            if (allowHandheldFallback) Handheld.Vibrate();
#elif UNITY_IOS && !UNITY_EDITOR
            if (allowHandheldFallback) Handheld.Vibrate();
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void EnsureAndroidVibrator()
        {
            if (_androidInitialized) return;
            _androidInitialized = true;
            try
            {
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                _sdkInt = version.GetStatic<int>("SDK_INT");
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                if (_sdkInt >= 26)
                {
                    _vibrationEffectClass = new AndroidJavaClass("android.os.VibrationEffect");
                }
            }
            catch
            {
                _vibrator = null;
            }
        }
#endif
    }
}
