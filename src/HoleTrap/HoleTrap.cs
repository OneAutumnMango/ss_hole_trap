using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Menus.UI;
using Obstacles;
using Obstacles.ObstacleAffixes;
using Unity.Netcode;
using UnityEngine;
using Utils;

namespace SlipSkidHoleTrap
{
    /// <summary>
    /// The hole as a trap of the game: a clone of a plain static trap with its body replaced by an open cylinder.
    /// Every player needs the mod, as the trap is found by its place in the game's trap list.
    /// </summary>
    internal static class HoleTrap
    {
        public const float Radius = 2.5f, HalfLength = 3f;
        private const string Visual = "HoleShape";
        // Netcode tells network prefabs apart by this number; any value no game prefab has.
        private const uint PrefabHash = 0x54484F4C;

        public static ObstacleDescription Description { get; private set; }

        /// <summary>How the hole looks while it is held.</summary>
        public static Material Look { get; private set; }

        /// <summary>The hole's mesh, shared by every copy of the trap.</summary>
        public static Mesh Shape { get; private set; }

        /// <summary>The giant affix's index, or -1.</summary>
        public static int GiantAffix { get; private set; } = -1;

        private static GameObject _holder;
        private static bool _failed;

        /// <summary>The hidden original the game's copies are made from, which is not a trap in the level.</summary>
        public static bool IsTemplate(Obstacle obstacle) =>
            _holder && obstacle && obstacle.transform.parent == _holder.transform;

        /// <summary>Adds the trap once the game's managers exist, and again when a new trap list appears.</summary>
        public static void Ensure()
        {
            var manager = ObstacleManager.instance;
            var network = NetworkManager.Singleton;
            if (_failed || !manager || !network || !ObstacleAffixManager.instance) return;
            try
            {
                if (!Description) Create(manager, network);
                if (Description && !manager.allowedObstacleDescriptions.Contains(Description))
                    manager.allowedObstacleDescriptions = manager.allowedObstacleDescriptions.Append(Description).ToArray();
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Log.LogError($"Adding the hole trap failed: {e}");
            }
        }

        private static void Create(ObstacleManager manager, NetworkManager network)
        {
            var source = manager.allowedObstacleDescriptions
                .Where(d => d && d.prefab && d.prefab.GetType() == typeof(Obstacle) && d.bodyBodyType == ObstacleBodyType.Static
                            && d.prefab.GetComponent<NetworkObject>() && d.prefab.GetComponentInChildren<MeshRenderer>(true))
                .OrderBy(d => d.prefab.GetComponentsInChildren<Component>(true).Length).ThenBy(d => d.name, StringComparer.Ordinal)
                .FirstOrDefault();
            if (!source) throw new InvalidOperationException("no plain static trap to copy");

            // Inactive holder: nothing on the template wakes. Instances of it have no parent, so they do.
            _holder = new GameObject("HoleTrapTemplates");
            UnityEngine.Object.DontDestroyOnLoad(_holder);
            _holder.SetActive(false);
            var prefab = UnityEngine.Object.Instantiate(source.prefab.gameObject, _holder.transform);
            prefab.name = "HoleTrap";
            var t = prefab.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;

            var renderer = prefab.GetComponentInChildren<MeshRenderer>(true);
            // See-through, like a piece being placed. The game's preview materials are overlays for surfaces
            // that are already drawn and barely show on a shape of its own.
            var shader = Shader.Find("Sprites/Default");
            var material = shader ? new Material(shader) { name = "HoleTrapPreview", renderQueue = 3100 }
                : new Material(renderer.sharedMaterials[0]);
            material.color = new Color(0.25f, 0.75f, 1f, 0.12f); // several faces overlap
            Look = material;
            int layer = renderer.gameObject.layer;
            foreach (var c in prefab.GetComponentsInChildren<Renderer>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in prefab.GetComponentsInChildren<MeshFilter>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in prefab.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);

            var shape = new GameObject(Visual) { layer = layer };
            shape.transform.SetParent(t, false);
            var mesh = Shape = Tube(Radius, HalfLength, 32);
            shape.AddComponent<MeshFilter>().sharedMesh = mesh;
            shape.AddComponent<MeshRenderer>().sharedMaterials = new[] { material };
            shape.AddComponent<BoxCollider>(); // sized from the mesh; lets the game grab and delete the trap

            var description = UnityEngine.Object.Instantiate(source);
            description.name = "HoleTrap";
            description.id = new SerializableGuid(Guid.Parse("7c0e5a52-1f7b-4a0e-9b1c-2d5a8f3e6b41"));
            description.movementType = ObstacleMovementType.Free;
            description.rotationType = ObstacleRotationType.Free;
            description.type = ObstacleType.Prop;
            description.rarity = ObstacleDescription.ObstacleRarity.Uncommon; // weight 60
            description.maxQuantity = -1;
            description.generationContexts = null;
            description.enableShadowProjection = false;

            description.thumbnail = Thumbnail(256);

            var giant = ObstacleAffixManager.instance.allowedObstacleAffixDescriptions
                .FirstOrDefault(a => a && a.callbacks is ObstacleAffixGiantCallBacks);
            description.allowedAffixes = giant ? new[] { giant } : new ObstacleAffixDescription[0];
            GiantAffix = giant ? ObstacleAffixManager.GetAffixIndex(giant) : -1;

            var obstacle = prefab.GetComponent<Obstacle>();
            obstacle.description = description;
            description.prefab = obstacle;

            AccessTools.Field(typeof(NetworkObject), "GlobalObjectIdHash").SetValue(prefab.GetComponent<NetworkObject>(), PrefabHash);
            network.AddNetworkPrefab(prefab);
            Description = description;
            Plugin.Log.LogInfo($"Hole trap added (copied from '{source.name}', giant affix {GiantAffix})");
        }

        // A hole seen at an angle: black with an orange rim.
        private static Texture2D Thumbnail(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - size / 2f) / (size * 0.42f), dy = (y - size / 2f) / (size * 0.28f);
                    float d = dx * dx + dy * dy;
                    pixels[y * size + x] = d < 0.72f ? new Color32(10, 10, 14, 255)
                        : d < 1f ? new Color32(255, 140, 20, 255) : new Color32(0, 0, 0, 0);
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HoleTrapThumbnail" };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        // An open cylinder along y, seen from both sides.
        private static Mesh Tube(float radius, float halfLength, int sides)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float a = 2 * Mathf.PI * i / sides;
                var p = new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius);
                vertices.Add(p + Vector3.down * halfLength);
                vertices.Add(p + Vector3.up * halfLength);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = i * 2;
                triangles.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 });
                triangles.AddRange(new[] { a, a + 2, a + 1, a + 2, a + 3, a + 1 });
            }
            var mesh = new Mesh { name = "HoleTrapTube" };
            mesh.SetVertices(vertices);
            mesh.SetColors(vertices.Select(_ => Color.white).ToList());
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // Leaving a game deletes every trap it can find, hidden ones too, and fails on the never-spawned template.
    [HarmonyPatch(typeof(ObstacleManager), nameof(ObstacleManager.Delete), typeof(Obstacle))]
    internal static class HoleTemplatePatch
    {
        private static bool Prefix(Obstacle obstacle) => !HoleTrap.IsTemplate(obstacle);
    }

    // A placed hole has no collider, so the Delete trap would only catch one whose centre it covers: take any it touches.
    [HarmonyPatch(typeof(ObstacleDelete), nameof(ObstacleDelete.GetNeighbours))]
    internal static class HoleDeletePatch
    {
        private static void Postfix(ObstacleDelete __instance, List<Obstacle> ___neighboursObstacles)
        {
            var sphere = __instance.triggerSphere;
            var centre = sphere.transform.TransformPoint(sphere.center);
            foreach (var hole in ObstacleManager.CurrentObstacles)
            {
                if (!hole || hole.description != HoleTrap.Description || hole.state != Obstacle.ObstacleState.Placed
                    || ___neighboursObstacles.Contains(hole)) continue;
                var local = hole.transform.InverseTransformPoint(centre);
                var side = Vector2.ClampMagnitude(new Vector2(local.x, local.z), HoleTrap.Radius);
                var nearest = hole.transform.TransformPoint(new Vector3(side.x,
                    Mathf.Clamp(local.y, -HoleTrap.HalfLength, HoleTrap.HalfLength), side.y));
                if ((nearest - centre).sqrMagnitude <= sphere.radius * sphere.radius) ___neighboursObstacles.Add(hole);
            }
        }
    }

    // The card's name and text come from the game's translations, which have none for this trap.
    [HarmonyPatch(typeof(ObstacleSelectionElement), "Init")]
    internal static class HoleCardPatch
    {
        private static void Postfix(ObstacleSelectionElement __instance, ObstacleDescription obstacleDescription)
        {
            if (obstacleDescription != HoleTrap.Description) return;
            Traverse.Create(__instance).Field("nameLabel").Property("text").SetValue("Hole");
            Traverse.Create(__instance).Field("descriptionLabel").Property("text").SetValue("Cuts a hole through the track.");
        }
    }
}
