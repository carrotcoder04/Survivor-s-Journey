using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gameplay.Environment
{
    /// <summary>
    /// Stores painted grass instances and draws them with GPU instancing (no GameObject per clump).
    /// Instances are bucketed into chunks so each chunk is frustum/distance culled as a whole.
    /// Paint with Tools > Map > Grass Painter.
    /// </summary>
    [ExecuteAlways]
    public class GrassField : MonoBehaviour
    {
        [Serializable]
        public class Prototype
        {
            public GameObject prefab;
            [Min(0f)] public float weight = 1f;
            public Vector2 scaleRange = new Vector2(0.8f, 1.2f);
        }

        [Serializable]
        public struct Instance
        {
            public Vector3 position; // local space
            public float rotationY;
            public float scale;
            public int prototype;
        }

        private class Part
        {
            public Mesh mesh;
            public Material[] materials;
            public Matrix4x4 offset;
        }

        private class Chunk
        {
            public int prototype;
            public Bounds bounds;
            public Matrix4x4[] matrices;
        }

        private const int MaxPerDraw = 1023;

        public List<Prototype> prototypes = new List<Prototype>();
        [Min(1f)] public float chunkSize = 16f;
        [Tooltip("0 = unlimited")] public float maxDrawDistance = 120f;
        public ShadowCastingMode castShadows = ShadowCastingMode.On;
        [Tooltip("Extra rotation on every instance. 2D top-down: lean blades so the camera sees their side.")]
        public Vector3 instanceTilt;
        [Min(0.01f)] public float globalScale = 1f;
        [HideInInspector] public List<Instance> instances = new List<Instance>();

        private Part[] parts = Array.Empty<Part>();
        private readonly List<Chunk> chunks = new List<Chunk>();
        private bool dirty = true;

        public void MarkDirty() => dirty = true;

        private void OnEnable()
        {
            dirty = true;
            RenderPipelineManager.beginCameraRendering += Draw;
        }

        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;

        private void OnValidate() => dirty = true;

        private void Draw(ScriptableRenderContext context, Camera cam)
        {
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            // Skip hidden helper cameras (grass bend / color map renderers).
            if (cam.cameraType != CameraType.SceneView && cam.hideFlags != HideFlags.None) return;

            if (transform.hasChanged)
            {
                transform.hasChanged = false;
                dirty = true;
            }
            if (dirty) Rebuild();

            Vector3 camPos = cam.transform.position;
            float maxSqr = maxDrawDistance * maxDrawDistance;

            foreach (var chunk in chunks)
            {
                if (maxDrawDistance > 0f && chunk.bounds.SqrDistance(camPos) > maxSqr) continue;

                Part part = parts[chunk.prototype];
                int subMeshes = Mathf.Min(part.mesh.subMeshCount, part.materials.Length);
                for (int sub = 0; sub < subMeshes; sub++)
                {
                    Material material = part.materials[sub];
                    if (material == null || !material.enableInstancing) continue;

                    var rp = new RenderParams(material)
                    {
                        camera = cam,
                        worldBounds = chunk.bounds,
                        layer = gameObject.layer,
                        shadowCastingMode = castShadows,
                        receiveShadows = true
                    };

                    for (int start = 0; start < chunk.matrices.Length; start += MaxPerDraw)
                        Graphics.RenderMeshInstanced(rp, part.mesh, sub, chunk.matrices, Mathf.Min(MaxPerDraw, chunk.matrices.Length - start), start);
                }
            }
        }

        private void Rebuild()
        {
            dirty = false;
            chunks.Clear();

            parts = new Part[prototypes.Count];
            for (int i = 0; i < prototypes.Count; i++) parts[i] = ExtractPart(prototypes[i].prefab);

            var buckets = new Dictionary<(int, Vector2Int), List<Matrix4x4>>();
            Matrix4x4 root = transform.localToWorldMatrix;
            Quaternion tilt = Quaternion.Euler(instanceTilt);
            foreach (var inst in instances)
            {
                if (inst.prototype < 0 || inst.prototype >= parts.Length || parts[inst.prototype] == null) continue;

                var key = (inst.prototype, new Vector2Int(Mathf.FloorToInt(inst.position.x / chunkSize), Mathf.FloorToInt(inst.position.z / chunkSize)));
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<Matrix4x4>();

                Matrix4x4 trs = Matrix4x4.TRS(inst.position, tilt * Quaternion.Euler(0f, inst.rotationY, 0f), Vector3.one * (inst.scale * globalScale));
                list.Add(root * trs * parts[inst.prototype].offset);
            }

            foreach (var pair in buckets)
            {
                Bounds meshBounds = parts[pair.Key.Item1].mesh.bounds;
                Matrix4x4[] matrices = pair.Value.ToArray();

                var bounds = new Bounds(matrices[0].MultiplyPoint3x4(meshBounds.center), Vector3.zero);
                float maxScale = 0f;
                foreach (var m in matrices)
                {
                    bounds.Encapsulate(m.MultiplyPoint3x4(meshBounds.center));
                    maxScale = Mathf.Max(maxScale, m.lossyScale.x);
                }
                bounds.Expand(meshBounds.size.magnitude * maxScale);

                chunks.Add(new Chunk { prototype = pair.Key.Item1, bounds = bounds, matrices = matrices });
            }
        }

        private static Part ExtractPart(GameObject prefab)
        {
            if (prefab == null) return null;

            Renderer renderer = null;
            var lod = prefab.GetComponent<LODGroup>();
            if (lod != null && lod.lodCount > 0)
            {
                foreach (var candidate in lod.GetLODs()[0].renderers)
                {
                    if (candidate is MeshRenderer)
                    {
                        renderer = candidate;
                        break;
                    }
                }
            }
            if (renderer == null) renderer = prefab.GetComponentInChildren<MeshRenderer>();

            var filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) return null;

            return new Part
            {
                mesh = filter.sharedMesh,
                materials = renderer.sharedMaterials,
                offset = prefab.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix
            };
        }
    }
}
