using System;
using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>One standard ring between the torso and a part (written by Blender, Unity coordinates).</summary>
    [Serializable]
    public class JointData
    {
        public string name, slot, root, chain0, torsoBone;
        public float[] p, d, up, seed;
        public float a, b;                     // standard-ring semi axes
        public Vector3 P => V(p);
        public Vector3 D => V(d);
        public Vector3 Up => V(up);
        public Vector3 Seed => V(seed);
        internal static Vector3 V(float[] x) => x != null && x.Length >= 3 ? new Vector3(x[0], x[1], x[2]) : Vector3.zero;
    }

    /// <summary>Mount point for an ornament (horn, tusk, frill, back row element, fin): p on the skin, n out of the skin,
    /// f = forward hint, s = local size (ornaments are scaled by s / their ref size), mirror = right-side copy.</summary>
    [Serializable]
    public class SocketData
    {
        public string name, bone;
        public float[] p, n, f;
        public float s, spacing;
        public bool mirror;
        public Vector3 P => JointData.V(p);
        public Vector3 N => JointData.V(n);
        public Vector3 F => JointData.V(f);
    }

    /// <summary>Resources/Parts/{id}.json — one part of the part library.</summary>
    [Serializable]
    public class PartsData
    {
        public string id, kind, mount;
        public float length = 1.6f;
        public int spineN;
        public JointData[] joints;
        public SocketData[] sockets;
        public string[] bones;
        public float lum = .05f, uvm = 1f, @ref = .1f, spacing;

        public JointData Joint(string name) { if (joints != null) foreach (var j in joints) if (j.name == name) return j; return null; }
        public SocketData Socket(string name) { if (sockets != null) foreach (var s in sockets) if (s.name == name) return s; return null; }
    }

    public static class PartsLibrary
    {
        static Dictionary<string, PartsData> data;

        static void Ensure()
        {
            if (data != null) return;
            data = new Dictionary<string, PartsData>();
            foreach (var t in Resources.LoadAll<TextAsset>("Parts"))
            {
                try
                {
                    var d = JsonUtility.FromJson<PartsData>(t.text);
                    if (d != null && !string.IsNullOrEmpty(d.id) && !string.IsNullOrEmpty(d.kind)) data[d.id] = d;
                }
                catch (Exception e) { Debug.LogWarning($"[MonsterFusion] bad parts file {t.name}: {e.Message}"); }
            }
        }

        public static bool Has(string id) { Ensure(); return id != null && data.ContainsKey(id) && Prefab(id); }
        public static PartsData Get(string id) { Ensure(); return id != null && data.TryGetValue(id, out var d) ? d : null; }
        public static GameObject Prefab(string id) => string.IsNullOrEmpty(id) ? null : Resources.Load<GameObject>("Parts/" + id);
        public static Texture2D Skin(string id) => string.IsNullOrEmpty(id) ? null : Resources.Load<Texture2D>("Skin/" + id);
        public static IEnumerable<string> Ids { get { Ensure(); return data.Keys; } }
    }
}
