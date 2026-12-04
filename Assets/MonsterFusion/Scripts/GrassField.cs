using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MonsterFusion
{
    /// <summary>
    /// Dense ground cover for the biodome drawn with GPU instancing (no GameObjects per clump).
    /// Clumps are placed on the terrain collider, skip rocks/the stream, and sway gently in the
    /// dome's air circulation.
    /// </summary>
    public class GrassField : MonoBehaviour
    {
        public Mesh[] meshes;
        public float[] weights;
        public Material material;
        public Transform area;          // MF_Habitat
        public LayerMask terrain;
        public int count = 1400;
        public float minScale = .9f, maxScale = 1.7f;
        public float sway = 4f;

        class Clump { public Vector3 pos; public float yaw, scale, phase; public Vector3 tiltAxis; }
        List<Clump>[] perMesh;
        Matrix4x4[] buffer = new Matrix4x4[1023];
        RenderParams rp;

        void Start()
        {
            if (meshes == null || meshes.Length == 0 || !material || !area) { enabled = false; return; }
            perMesh = new List<Clump>[meshes.Length];
            for (int i = 0; i < meshes.Length; i++) perMesh[i] = new List<Clump>();
            var rnd = new System.Random(1234);
            float R() => (float)rnd.NextDouble();
            Vector3 c = area.position; float hx = area.lossyScale.x + .3f, hz = area.lossyScale.z + .3f;
            float wsum = 0; foreach (var w in weights) wsum += w;
            int placed = 0, tries = 0;
            while (placed < count && tries < count * 6)
            {
                tries++;
                // clustered distribution: pick a patch centre, then jitter around it
                var p = new Vector3(c.x + (R() * 2 - 1) * hx, c.y + 30, c.z + (R() * 2 - 1) * hz);
                if (!Physics.Raycast(p, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (((1 << hit.collider.gameObject.layer) & terrain) == 0) continue;   // hit a rock/log first
                if (hit.normal.y < .8f) continue;
                if (InStream(hit.point)) continue;
                if (Mathf.PerlinNoise(hit.point.x * .18f, hit.point.z * .18f) < .38f && R() < .75f) continue; // bare patches
                float pick = R() * wsum; int mi = 0;
                for (; mi < weights.Length - 1; mi++) { pick -= weights[mi]; if (pick <= 0) break; }
                perMesh[mi].Add(new Clump
                {
                    pos = hit.point - Vector3.up * .02f, yaw = R() * 360f,
                    scale = Mathf.Lerp(minScale, maxScale, R() * R()), phase = R() * 10f,
                    tiltAxis = Quaternion.Euler(0, R() * 360, 0) * Vector3.right
                });
                placed++;
            }
            rp = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true,
                worldBounds = new Bounds(c, new Vector3(hx * 2 + 4, 20, hz * 2 + 4)),
                layer = gameObject.layer
            };
        }

        /// <summary>The biodome stream follows x_b = -14 + 4 sin(0.22 y_b) in Blender space (Unity: x = -x_b, z = -y_b).</summary>
        static bool InStream(Vector3 u)
        {
            float xb = -u.x, yb = -u.z;
            return Mathf.Abs(xb - (-14f + Mathf.Sin(yb * .22f) * 4f)) < 1.7f;
        }

        void Update()
        {
            if (perMesh == null) return;
            float t = Time.time;
            for (int mi = 0; mi < meshes.Length; mi++)
            {
                var list = perMesh[mi]; int n = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var g = list[i];
                    float a = (Mathf.Sin(t * 1.3f + g.phase + g.pos.x * .2f) + Mathf.Sin(t * 2.1f + g.pos.z * .3f) * .4f) * sway;
                    buffer[n++] = Matrix4x4.TRS(g.pos, Quaternion.AngleAxis(a, g.tiltAxis) * Quaternion.Euler(0, g.yaw, 0), Vector3.one * g.scale);
                    if (n == buffer.Length) { Graphics.RenderMeshInstanced(rp, meshes[mi], 0, buffer, n); n = 0; }
                }
                if (n > 0) Graphics.RenderMeshInstanced(rp, meshes[mi], 0, buffer, n);
            }
        }
    }
}
