using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using Obstacles;
using UnityEngine;
using World;
using UObject = UnityEngine.Object;

namespace SlipSkidHoleTrap
{
    /// <summary>
    /// Keeps the road matching the placed holes. When a hole is placed, moved or removed, every cut is undone and
    /// made again from the original meshes.
    /// </summary>
    internal static class HoleCutter
    {
        private const int RoadCombinedLayer = 16;
        private const string VisualName = "HoleVisual", CopyName = "RoadCombined_holed";
        private static readonly Vector4[] Planes = HoleShape.Cylinder();
        private static readonly List<Action> Undo = new List<Action>();
        private static string _applied = "", _seen = "";

        // Cut tiles are drawn by a copy; the tile's own renderer stays off.
        private static readonly List<(MeshRenderer From, MeshRenderer Copy)> Copies = new List<(MeshRenderer, MeshRenderer)>();

        private static readonly AccessTools.FieldRef<Obstacle, float> LastDeleteRequest =
            AccessTools.FieldRefAccess<Obstacle, float>("_lastInvalidPlacementRequest");

        // MapMaker's editor has no real traps, only copies of their meshes: the placed pieces and the one in hand.
        private static MeshFilter[] _editorShapes = new MeshFilter[0];
        private static float _nextScan;

        public static void Tick()
        {
            // A surface swap changes the tile's own renderer: keep the copies looking the same.
            Copies.RemoveAll(c => !c.From || !c.Copy);
            foreach (var c in Copies) c.Copy.sharedMaterials = c.From.sharedMaterials;

            var holes = new List<Matrix4x4>(); // hole space (radius 1, y from -1 to 1) to world
            foreach (var obstacle in ObstacleManager.CurrentObstacles)
            {
                if (!obstacle || obstacle.description != HoleTrap.Description) continue;
                bool placed = obstacle.state == Obstacle.ObstacleState.Placed;
                // Only the gap shows once placed, and nothing may stand in the car's way.
                foreach (var r in obstacle.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = !placed;
                foreach (var c in obstacle.GetComponentsInChildren<Collider>(true)) c.enabled = !placed;
                if (!placed) Draw(obstacle, HoleTrap.Look);
                // A Delete over a placed hole asks for the red look; there is no renderer left to take it.
                else if (LastDeleteRequest(obstacle) + 0.25f > Time.time)
                    Draw(obstacle, ObstacleManager.instance.invalidPlacementMaterial);
                if (placed)
                    holes.Add(HoleMatrix(obstacle.transform));
            }

            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 0.25f;
                _editorShapes = UObject.FindObjectsOfType<MeshFilter>()
                    .Where(f => f.sharedMesh == HoleTrap.Shape && !f.GetComponentInParent<Obstacle>()).ToArray();
            }
            bool editing = false;
            foreach (var shape in _editorShapes)
            {
                if (!shape || !shape.gameObject.activeInHierarchy) continue;
                var parent = shape.transform.parent;
                // The game's preview material on the one in hand barely shows on this shape.
                if (parent && parent.name == "MapMakerGhost")
                    Graphics.RenderMesh(new RenderParams(HoleTrap.Look), shape.sharedMesh, 0, shape.transform.localToWorldMatrix);
                else
                {
                    editing = true;
                    holes.Add(HoleMatrix(shape.transform));
                }
            }

            var tiles = holes.Count > 0 ? UObject.FindObjectsOfType<LevelTileObject>() : null;
            // The tile count changes when another level or map is built.
            string wanted = holes.Count == 0 ? "" : tiles.Length + ";" + string.Join(";", holes.Select(h => h.ToString("F2")));
            // In the editor the road itself gets moved: cut again when it does. Not in a race, where a moving tile
            // would keep the cut from ever settling.
            if (editing)
                wanted += ";" + tiles.Sum(t => (long)(t.GetInstanceID() ^ t.transform.localToWorldMatrix.GetHashCode()));
            // A placed trap grows from flat over a few frames: cut once it stops changing.
            bool settled = wanted == _seen;
            _seen = wanted;
            if (!settled || wanted == _applied) return;
            _applied = wanted;

            Restore();
            foreach (var hole in holes)
            {
                int cut = 0;
                foreach (var tile in tiles)
                {
                    try { if (CutTile(tile, hole)) cut++; }
                    catch (Exception e) { Plugin.Log.LogError($"Tile '{tile.name}': {e}"); }
                }
                try { CutCollisionMeshes(hole); }
                catch (Exception e) { Plugin.Log.LogError($"Cutting the collision mesh failed: {e}"); }
                Plugin.Log.LogInfo($"Hole at {hole.MultiplyPoint3x4(Vector3.zero)}: {cut} tiles cut");
            }
        }

        private static Matrix4x4 HoleMatrix(Transform t) =>
            t.localToWorldMatrix * Matrix4x4.Scale(new Vector3(HoleTrap.Radius, HoleTrap.HalfLength, HoleTrap.Radius));

        // The game moves a held trap to its placement layer: draw it directly as well, so it shows whatever
        // that layer does.
        private static void Draw(Obstacle obstacle, Material material)
        {
            if (!material) return;
            foreach (var filter in obstacle.GetComponentsInChildren<MeshFilter>(true))
                Graphics.RenderMesh(new RenderParams(material), filter.sharedMesh, 0, filter.transform.localToWorldMatrix);
        }

        private static void Restore()
        {
            for (int i = Undo.Count - 1; i >= 0; i--)
            {
                try { Undo[i](); }
                catch (Exception e) { Plugin.Log.LogError($"Restoring the road failed: {e}"); }
            }
            Undo.Clear();
        }

        private static bool CutTile(LevelTileObject tile, Matrix4x4 hole)
        {
            var source = tile.nonBatchedMesh;
            var filter = tile.GetComponent<MeshFilter>();
            var renderer = tile.GetComponent<MeshRenderer>();
            if (!source || !filter || !Intersects(source.bounds, tile.transform.localToWorldMatrix, hole)) return false;
            var mesh = MeshCutter.Cut(source, hole.inverse * tile.transform.localToWorldMatrix, Planes);
            if (!mesh) return false;

            var drawnBefore = filter.sharedMesh;
            var solid = tile.GetComponent<MeshCollider>();
            var oldCopy = tile.transform.Cast<Transform>()
                .FirstOrDefault(t => t.gameObject.activeSelf && t.name.StartsWith("RoadCombined_", StringComparison.Ordinal));

            // A statically batched renderer ignores a new mesh, so the cut one is drawn by a child of its own.
            var visual = tile.transform.Find(VisualName);
            if (visual)
            {
                visual.GetComponent<MeshFilter>().sharedMesh = mesh;
                if (renderer) renderer.enabled = false;
            }
            else if (renderer && renderer.enabled)
            {
                var drawn = Child(tile.transform, VisualName, tile.gameObject.layer, mesh);
                var copy = drawn.AddComponent<MeshRenderer>();
                copy.sharedMaterials = renderer.sharedMaterials;
                Copies.Add((renderer, copy));
                renderer.enabled = false;
                // The copy stays when the hole goes, showing the whole tile: a statically batched renderer that
                // has been given another mesh no longer draws its own, and the tile would vanish.
                Undo.Add(() => { if (drawn) drawn.GetComponent<MeshFilter>().sharedMesh = source; });
            }
            filter.sharedMesh = mesh;
            tile.nonBatchedMesh = mesh; // the game draws surface previews from this
            if (solid) Recollide(solid);

            // MapMaker's levels keep the physical (layer 16) collision in a copy under the tile.
            if (oldCopy)
            {
                oldCopy.gameObject.SetActive(false);
                var mine = Child(tile.transform, CopyName, RoadCombinedLayer, mesh);
                mine.AddComponent<MeshCollider>();
                var surface = oldCopy.GetComponent<SurfaceInfo>(); // what the car drives on
                if (surface) mine.AddComponent<SurfaceInfo>().surface = surface.surface;
                if (oldCopy.name == CopyName) mine.name = CopyName;
                Undo.Add(() =>
                {
                    if (mine) UObject.DestroyImmediate(mine);
                    if (oldCopy) oldCopy.gameObject.SetActive(true);
                });
            }

            Undo.Add(() =>
            {
                if (!tile) return;
                if (visual) visual.GetComponent<MeshFilter>().sharedMesh = source;
                tile.nonBatchedMesh = source;
                // Colliders can only be cooked from a readable mesh; the game's own are not.
                filter.sharedMesh = source.isReadable ? source : MeshCutter.ReadBack(source);
                var collider = tile.GetComponent<MeshCollider>();
                if (collider) Recollide(collider);
                filter.sharedMesh = drawnBefore;
            });
            return true;
        }

        // Stock levels: one level-wide "CollisionMesh" object holds the physical collision.
        private static void CutCollisionMeshes(Matrix4x4 hole)
        {
            foreach (var collider in UObject.FindObjectsOfType<MeshCollider>())
            {
                if (collider.name != "CollisionMesh") continue;
                var filter = collider.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh)
                {
                    Plugin.Log.LogWarning("CollisionMesh has no MeshFilter: the hole cannot be driven through");
                    continue;
                }
                var before = filter.sharedMesh;
                var mesh = MeshCutter.Cut(before, hole.inverse * collider.transform.localToWorldMatrix, Planes);
                if (!mesh) continue;
                var go = collider.gameObject;
                filter.sharedMesh = mesh;
                Recollide(collider);
                Undo.Add(() =>
                {
                    if (!go) return;
                    filter.sharedMesh = before.isReadable ? before : MeshCutter.ReadBack(before);
                    Recollide(go.GetComponent<MeshCollider>());
                    filter.sharedMesh = before;
                });
            }
        }

        // PhysicsModule is stripped of MeshCollider.sharedMesh; a newly added MeshCollider takes the MeshFilter's mesh.
        private static void Recollide(MeshCollider old)
        {
            var go = old.gameObject;
            UObject.DestroyImmediate(old);
            // shortcut: the old collider's physics material is lost; the stripped PhysicsModule has no way to copy it.
            go.AddComponent<MeshCollider>();
        }

        private static GameObject Child(Transform parent, string name, int layer, Mesh mesh)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            return go;
        }

        // Rough test: the two world boxes overlap.
        private static bool Intersects(Bounds local, Matrix4x4 toWorld, Matrix4x4 hole) =>
            World(local, toWorld).Intersects(World(new Bounds(Vector3.zero, Vector3.one * 2), hole));

        private static Bounds World(Bounds local, Matrix4x4 toWorld)
        {
            var world = new Bounds(toWorld.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                world.Encapsulate(toWorld.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return world;
        }
    }
}
