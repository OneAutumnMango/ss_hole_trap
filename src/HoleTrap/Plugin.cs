using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HarmonyLib;

namespace SlipSkidHoleTrap
{
    /// <summary>Adds the Hole trap and keeps the road cut where holes are.</summary>
    [BepInPlugin("slipskid.holetrap", "HoleTrap", BuildInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        private bool _failed;

        private void Awake()
        {
            Log = Logger;
            new Harmony("slipskid.holetrap").PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo("HoleTrap loaded");
        }

        private void Update()
        {
            HoleTrap.Ensure();
        }

        // After the game has moved the traps this frame.
        private void LateUpdate()
        {
            if (!HoleTrap.Description || _failed) return;
            try { HoleCutter.Tick(); }
            catch (Exception e)
            {
                _failed = true;
                Log.LogError($"Cutting holes stopped: {e}");
            }
        }
    }
}
