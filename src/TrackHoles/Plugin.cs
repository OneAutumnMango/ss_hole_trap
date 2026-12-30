using System;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using CameraUtils;
using HarmonyLib;
using Obstacles;
using Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TrackHoles
{
    /// <summary>
    /// Adds the Hole trap. For testing alone, F9 puts one in your hand and F10 a giant one.
    /// </summary>
    [BepInPlugin("slipskid.trackholes", "TrackHoles", BuildInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        private bool _failed;
        private Obstacle _held;
        private PlayerData _holder;

        private void Awake()
        {
            Log = Logger;
            new Harmony("slipskid.trackholes").PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo("TrackHoles loaded");
        }

        private void Update()
        {
            HoleTrap.Ensure();
            if (!HoleTrap.Description) return;
            // The game's placement phase gives the driving controls back itself; a test hole has to do it here.
            if (_holder && (!_held || _held.state == Obstacle.ObstacleState.Placed))
            {
                _holder.ResetInputsToPlayer();
                var switcher = CameraManager.GetCamerasFromIndex(_holder.LocalIndex).Item2;
                if (switcher) switcher.DisableObstacleMode();
                _holder = null;
            }
            var kb = Keyboard.current;
            if (kb != null && (kb.f9Key.wasPressedThisFrame || kb.f10Key.wasPressedThisFrame))
                Give(kb.f10Key.wasPressedThisFrame ? HoleTrap.GiantAffix : -1);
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

        private void Give(int affix)
        {
            try
            {
                var player = FindObjectsOfType<PlayerData>().FirstOrDefault(p => p.IsOwner);
                var cam = Camera.main;
                if (!player || !cam) { Log.LogWarning("No player: press it in a race"); return; }
                if (_holder) return; // one in hand at a time
                var ahead = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                var position = player.controller.car.position + ahead * 14f;
                _held = HoleTrap.Description.Spawn(player, position, Quaternion.identity, false, affix);
                _held.EnableInputs();
                _holder = player;
            }
            catch (Exception e) { Log.LogError($"Spawning a hole failed: {e}"); }
        }
    }
}
