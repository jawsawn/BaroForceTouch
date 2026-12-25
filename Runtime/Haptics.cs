using UnityEngine;

namespace BaroForceTouch
{
    /// <summary>
    /// Short vibrations for force touch feedback.
    /// Android 10+ uses the system's predefined effects (tick, click, heavy click); Android 8-9 a short
    /// one-shot; older phones a plain vibrate. Does nothing in the Editor or on other platforms.
    /// </summary>
    public static class Haptics
    {
        public static bool Enabled = true;

        // android.os.VibrationEffect constants
        const int EffectClick = 0, EffectTick = 2, EffectHeavyClick = 5, DefaultAmplitude = -1;

        public static void Tick() => Vibrate(EffectTick, 12);
        public static void Click() => Vibrate(EffectClick, 22);
        public static void HeavyClick() => Vibrate(EffectHeavyClick, 40);

        /// <summary>One step of feedback per force level: ticks for light levels, clicks for hard ones.</summary>
        public static void Level(int level)
        {
            if (level >= 4) HeavyClick();
            else if (level == 3) Click();
            else if (level >= 1) Tick();
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vibrator;
        static int sdk;

        static void Vibrate(int effect, long fallbackMs)
        {
            if (!Enabled) return;
            try
            {
                if (vibrator == null)
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    using var version = new AndroidJavaClass("android.os.Build$VERSION");
                    sdk = version.GetStatic<int>("SDK_INT");
                }
                if (vibrator == null) return;
                using var effects = new AndroidJavaClass("android.os.VibrationEffect");
                if (sdk >= 29)
                {
                    using var e = effects.CallStatic<AndroidJavaObject>("createPredefined", effect);
                    vibrator.Call("vibrate", e);
                }
                else if (sdk >= 26)
                {
                    using var e = effects.CallStatic<AndroidJavaObject>("createOneShot", fallbackMs, DefaultAmplitude);
                    vibrator.Call("vibrate", e);
                }
                else vibrator.Call("vibrate", fallbackMs);
            }
            catch (System.Exception) { Enabled = false; } // no vibrator: stay quiet from now on
        }
#else
        static void Vibrate(int effect, long fallbackMs) { }
#endif

        // Never called. Referencing Handheld.Vibrate makes Unity add the VIBRATE permission to the Android manifest.
        internal static void KeepVibratePermission() => Handheld.Vibrate();
    }
}
