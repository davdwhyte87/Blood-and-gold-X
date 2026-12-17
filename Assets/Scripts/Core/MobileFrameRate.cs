using UnityEngine;

namespace BloodAndGold.Core
{
    /// <summary>
    /// On phones and tablets Unity runs at 30 fps unless told otherwise. This sets the target to 60
    /// (smooth aiming and camera turning) before the first scene loads. No scene object needed.
    /// Lower targetFps to 30 here if you want to save battery or the game runs hot on older phones.
    /// </summary>
    public static class MobileFrameRate
    {
        private const int targetFps = 60;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            if (!Application.isMobilePlatform) return;
            QualitySettings.vSyncCount = 0;           // mobile ignores vSync; targetFrameRate is what counts
            Application.targetFrameRate = targetFps;
            Screen.sleepTimeout = SleepTimeout.NeverSleep; // don't dim/lock the screen mid-game
        }
    }
}
