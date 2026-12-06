using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>The biodome: spawns a wandering creature for every monster living there.</summary>
    public class Habitat : MonoBehaviour
    {
        public Transform area;      // MF_Habitat (scale.x / scale.z = half extents)
        public Transform entry;     // MF_BioEntry — where new arrivals walk in
        public LayerMask ground = ~0;
        public LayerMask obstacles = ~0;

        readonly Dictionary<int, MonsterAgent> agents = new Dictionary<int, MonsterAgent>();
        bool started;

        void Start()
        {
            var gm = GameManager.I;
            gm.Added += OnAdded;
            gm.Removed += OnRemoved;
            foreach (var m in gm.InBiodome()) Spawn(m, false);
            started = true;
        }

        void OnDestroy()
        {
            if (GameManager.I == null) return;
            GameManager.I.Added -= OnAdded; GameManager.I.Removed -= OnRemoved;
        }

        void OnAdded(MonsterInst m) { if (started) Spawn(m, true); }

        void OnRemoved(MonsterInst m)
        {
            if (agents.TryGetValue(m.uid, out var a)) { agents.Remove(m.uid); if (a) Destroy(a.gameObject); }
        }

        public Vector3 Center => area ? area.position : transform.position;
        public Vector2 Half => area ? new Vector2(area.lossyScale.x, area.lossyScale.z) : new Vector2(10, 10);

        public Vector3 RandomPoint()
        {
            var h = Half; var c = Center;
            return new Vector3(c.x + Random.Range(-h.x, h.x) * .85f, c.y, c.z + Random.Range(-h.y, h.y) * .85f);
        }

        public Vector3 ClampInside(Vector3 p, float margin)
        {
            var h = Half; var c = Center;
            float mx = Mathf.Max(.5f, h.x - margin), mz = Mathf.Max(.5f, h.y - margin);
            // allow the entry corridor so new arrivals can walk in from the door
            if (entry && Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(entry.position.x, 0, entry.position.z)) < 3f) return p;
            p.x = Mathf.Clamp(p.x, c.x - mx, c.x + mx);
            p.z = Mathf.Clamp(p.z, c.z - mz, c.z + mz);
            return p;
        }

        public bool Ground(Vector3 p, out Vector3 hit, out Vector3 normal)
        {
            if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var rh, 60f, ground, QueryTriggerInteraction.Ignore))
            { hit = rh.point; normal = rh.normal; return true; }
            hit = p; normal = Vector3.up; return false;
        }

        // ── perches for winged monsters: tree branches (small monsters), stumps and fallen trunks (big ones) ──
        readonly List<(Collider c, bool tree)> perches = new List<(Collider, bool)>();
        bool perchesFound;

        public bool FindPerch(bool big, Vector3 from, out Vector3 point)
        {
            point = from;
            if (!perchesFound)
            {
                perchesFound = true;
                var h = Half; var c = Center;
                foreach (var col in Physics.OverlapBox(c + Vector3.up * 5f, new Vector3(h.x + 1f, 8f, h.y + 1f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    string n = col.name.ToLowerInvariant();
                    if (col.transform.parent) n += " " + col.transform.parent.name.ToLowerInvariant();
                    bool tree = n.Contains("tree") && !n.Contains("stump") && !n.Contains("trunk");
                    if (tree || n.Contains("stump") || n.Contains("trunk") || n.Contains("log")) perches.Add((col, tree));
                }
            }
            if (perches.Count == 0) return false;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                var (col, tree) = perches[Random.Range(0, perches.Count)];
                if (!col || tree == big) continue;               // big monsters don't fit on branches
                var b = col.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var off = Random.insideUnitCircle * Mathf.Max(b.extents.x, b.extents.z) * (tree ? .55f : .35f);
                    var top = new Vector3(b.center.x + off.x, b.max.y + 1f, b.center.z + off.y);
                    if (!col.Raycast(new Ray(top, Vector3.down), out var hit, b.size.y + 2f)) continue;
                    if (hit.normal.y < .35f) continue;
                    if (tree && hit.point.y < b.min.y + b.size.y * .35f) continue;     // a real branch, not the roots
                    point = hit.point;
                    return true;
                }
            }
            return false;
        }

        void Spawn(MonsterInst m, bool walkIn)
        {
            if (agents.ContainsKey(m.uid)) return;
            var go = new GameObject("Creature_" + m.uid);
            go.transform.SetParent(transform, false);
            var start = walkIn && entry ? entry.position : RandomPoint();
            Ground(start, out var g, out _);
            go.transform.SetPositionAndRotation(g, Quaternion.Euler(0, walkIn ? 90 + Random.Range(-30f, 30f) : Random.Range(0, 360f), 0));
            var agent = go.AddComponent<MonsterAgent>();
            agent.Init(this, m, walkIn);
            agents[m.uid] = agent;
        }
    }
}
