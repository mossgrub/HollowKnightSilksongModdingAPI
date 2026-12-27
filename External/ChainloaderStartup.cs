using System;
using UnityEngine;
using BepInEx.Bootstrap;

namespace Modding
{
    internal sealed class ChainloaderStartup : MonoBehaviour
    {
        private static bool scheduled;

        public static void Schedule()
        {
            if (scheduled) return;
            scheduled = true;
            GameObject go = new GameObject("BepInExStartup");
            DontDestroyOnLoad(go);
            go.AddComponent<ChainloaderStartup>();
        }

        private void Update()
        {
            GameSettings settings = GameSettings.Current;
            if (settings == null) return;
            try
            {
                if (settings.gameVanillaMode == 1)
                {
                    Chainloader.SkipPluginLoadingForVanillaMode();
                }
                else
                {
                    Chainloader.Start();
                }
                if (settings.gameVanillaMode != 1)
                {
                    ModVersionDraw.Initialize();
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
            scheduled = false;
            Destroy(gameObject);
        }
    }
}
