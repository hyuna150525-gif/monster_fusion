using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterFusion
{
    /// <summary>
    /// Builds a monster from its genome out of the part library.
    /// Body genes (head, legs, tail) are welded onto the torso's standard rings: each part's static socket bone
    /// ('neck_root', 'leg_FL_root', …) is moved onto the torso socket, rotated from the part's ring frame to the
    /// socket frame and scaled by the ring-size ratio, so ring vertices coincide exactly; the part's first animated
    /// bone is then turned back towards its native pose. One leg part serves front, middle and hind legs (bones renamed).
    /// Ornament genes (horns, tusks, frill, back row, fins) are mounted on sockets that ride on the bones.
    /// The skin gene adds a tileable detail map (scales, scutes, warts, chitin, smooth) through the shader.
    /// Finally the torso is pitched and lifted until the feet stand on the ground.
    /// </summary>
    public static class MonsterFactory
    {
        static readonly Dictionary<string, string> Fallback = new Dictionary<string, string>
            { { "torso", "torso_mid" }, { "head", "head_beast" }, { "leg", "leg_clawed" }, { "tail", "tail_stub" } };

        static string Part(string id, string kind)
        {
            if (PartsLibrary.Has(id)) return id;
            return Fallback.TryGetValue(kind, out var f) && PartsLibrary.Has(f) ? f : null;
        }

        public static bool CanBuild(Genome g) => g != null && Part(g.torso, "torso") != null;

        /// <param name="fitHeight">If &gt; 0 the creature is scaled down to fit (inside a tank).</param>
        public static GameObject Build(MonsterInst m, Transform parent, float fitHeight = 0, float fitRadius = 0)
        {
            var t = m.S;
            var root = new GameObject(m.Label);
            root.transform.SetParent(parent, false);
            var body = CanBuild(m.g) ? Assemble(m.g, root.transform) : null;
            if (!body) { Hologram(root.transform, m, fitHeight > 0 ? Mathf.Min(fitHeight, 2.2f) : 2.2f); return root; }

            float k = (1 + .05f * Mathf.Min(m.g.gen, 12)) * m.g.Scale;      // generation growth × size gene
            var b = BoneBounds(body.transform);
            if (fitHeight > 0)
            {
                float hk = b.size.y * k > fitHeight ? fitHeight / (b.size.y * k) : 1f;
                float len = Mathf.Max(b.size.x, b.size.z) * k;
                float rk = fitRadius > 0 && len > fitRadius * 2 ? fitRadius * 2 / len : 1f;
                k *= Mathf.Min(hk, rk);
            }
            body.transform.localScale = Vector3.one * k;
            var rig = body.AddComponent<CreatureRig>();
            rig.Setup(t.body, t.size * (fitHeight > 0 ? k : 1), t.speed);
            return root;
        }

        // ───────────────────────────── assembly ─────────────────────────────
        class Foot { public Transform bone; public Vector3 local; public bool front; }
        class Fix { public Transform bone; public Quaternion native; }

        static GameObject Assemble(Genome g, Transform parent)
        {
            string torsoId = Part(g.torso, "torso");
            var T = PartsLibrary.Get(torsoId);
            var body = new GameObject("Body");
            body.transform.SetParent(parent, false);
            var torso = Object.Instantiate(PartsLibrary.Prefab(torsoId), body.transform, false);
            torso.name = "torso";
            Paint(torso, g, T);
            var tb = Map(torso.transform);
            var feet = new List<Foot>();
            var fixes = new List<Fix>();
            var mounts = new Dictionary<string, (Transform t, SocketData s)>();
            AddSockets(body.transform, T, tb, mounts);

            string legF = Part(g.front, "leg"), legH = Part(g.hind ?? g.front, "leg");
            // heads: one, or 2-3 (DLC) spread around the neck ring; extra heads get suffixed bones (neckl_*, headl …)
            string headId = Part(g.head, "head"), tailId = Part(g.tail, "tail");
            int nh = g.xhead == "xhead_triple" ? 3 : g.xhead == "xhead_twin" ? 2 : 1;
            int nt = g.xtail == "xtail_triple" ? 3 : g.xtail == "xtail_twin" ? 2 : 1;
            var hj = T.Joint("head"); var tj = T.Joint("tail");
            if (nh == 2 && hj != null)
            {
                Attach(body.transform, torso.transform, tb, T, g, headId, new[] { "head" }, new[] { "head" }, null, feet, fixes, mounts, sockOverride: new[] { Offset(hj, -1, .8f) });
                Attach(body.transform, torso.transform, tb, T, g, headId, new[] { "head" }, new[] { "head" }, "x", feet, fixes, mounts, sockOverride: new[] { Offset(hj, 1, .8f) }, rename: Suffix("r"), addSockets: false);
            }
            else
            {
                Attach(body.transform, torso.transform, tb, T, g, headId, new[] { "head" }, new[] { "head" }, null, feet, fixes, mounts);
                if (nh == 3 && hj != null)
                    foreach (var sd in new[] { -1, 1 })
                        Attach(body.transform, torso.transform, tb, T, g, headId, new[] { "head" }, new[] { "head" }, "x", feet, fixes, mounts,
                               sockOverride: new[] { Offset(hj, sd, .72f) }, rename: Suffix(sd < 0 ? "l" : "r"), addSockets: false);
            }
            if (nt == 2 && tj != null)
            {
                Attach(body.transform, torso.transform, tb, T, g, tailId, new[] { "tail" }, new[] { "tail" }, null, feet, fixes, mounts, sockOverride: new[] { Offset(tj, -1, .85f, 22f) });
                Attach(body.transform, torso.transform, tb, T, g, tailId, new[] { "tail" }, new[] { "tail" }, "x", feet, fixes, mounts, sockOverride: new[] { Offset(tj, 1, .85f, 22f) }, rename: Suffix("r"));
            }
            else
            {
                Attach(body.transform, torso.transform, tb, T, g, tailId, new[] { "tail" }, new[] { "tail" }, null, feet, fixes, mounts);
                if (nt == 3 && tj != null)
                    foreach (var sd in new[] { -1, 1 })
                        Attach(body.transform, torso.transform, tb, T, g, tailId, new[] { "tail" }, new[] { "tail" }, "x", feet, fixes, mounts,
                               sockOverride: new[] { Offset(tj, sd, .75f, 30f) }, rename: Suffix(sd < 0 ? "l" : "r"));
            }
            Attach(body.transform, torso.transform, tb, T, g, legF, new[] { "front_L", "front_R" }, new[] { "front_L", "front_R" }, null, feet, fixes, mounts, true);
            if (T.Joint("mid_L") != null)
                Attach(body.transform, torso.transform, tb, T, g, legF, new[] { "mid_L", "mid_R" }, new[] { "front_L", "front_R" }, "leg_M", feet, fixes, mounts, true);
            Attach(body.transform, torso.transform, tb, T, g, legH, new[] { "hind_L", "hind_R" }, new[] { "front_L", "front_R" }, "leg_B", feet, fixes, mounts, false);

            // ornaments ride on sockets parented to bones, so they follow every later move and the animation
            Ornament(g, g.horn, mounts);
            Ornament(g, g.tusk, mounts);
            Ornament(g, g.frill, mounts);
            Ornament(g, g.back, mounts);
            Ornament(g, g.fin, mounts);
            VirtualSockets(body.transform, mounts);
            Ornament(g, g.wing, mounts);
            Ornament(g, g.gill, mounts);
            Ornament(g, g.shell, mounts);
            Ornament(g, g.antenna, mounts);

            ApplyFixes(body.transform, fixes, .85f);
            if (feet.Count > 0)
            {
                // pitch the torso so front and hind feet reach the same level, then lift onto the ground
                Vector3 F = Avg(body.transform, feet, true), H = Avg(body.transform, feet, false);
                if (!float.IsNaN(F.x) && !float.IsNaN(H.x) && Mathf.Abs(F.z - H.z) > .05f)
                {
                    float slope = (H.y - F.y) / (F.z - H.z);
                    float beta = -Mathf.Asin(Mathf.Clamp(slope, -.33f, .33f)) * Mathf.Rad2Deg;
                    torso.transform.RotateAround(body.transform.position, body.transform.right, beta);
                    ApplyFixes(body.transform, fixes, .85f);
                }
                float lowest = float.MaxValue;
                foreach (var f in feet) lowest = Mathf.Min(lowest, body.transform.InverseTransformPoint(f.bone.TransformPoint(f.local)).y);
                torso.transform.position += body.transform.up * -lowest;
            }
            else
            {
                var bb = BoneBounds(body.transform);
                torso.transform.position += body.transform.up * (body.transform.position.y - bb.min.y);
            }
            return body;
        }

        /// <summary>Creates socket transforms under their bones while the part is still at its bind pose.</summary>
        static void AddSockets(Transform body, PartsData d, Dictionary<string, Transform> bones, Dictionary<string, (Transform, SocketData)> mounts)
        {
            if (d?.sockets == null) return;
            foreach (var s in d.sockets)
            {
                if (!bones.TryGetValue((s.bone ?? "").ToLowerInvariant(), out var bone)) continue;
                var go = new GameObject("socket_" + s.name).transform;
                go.SetParent(bone, false);
                go.position = body.TransformPoint(s.P);
                go.rotation = body.rotation * Quaternion.LookRotation(s.F, s.N);
                mounts[s.name] = (go, s);
            }
        }

        /// <summary>A copy of a torso ring moved sideways (and turned outwards) for extra heads / tails.</summary>
        static JointData Offset(JointData j, int side, float k, float yaw = 18f)
        {
            Vector3 right = Vector3.Cross(j.Up, j.D).normalized;
            Vector3 p = j.P + right * side * j.a * 1.15f - j.D * j.b * .3f;
            Vector3 d = Quaternion.AngleAxis(side * yaw, j.Up) * j.D;
            float[] A(Vector3 v) => new[] { v.x, v.y, v.z };
            return new JointData { name = j.name, slot = j.slot, root = j.root, chain0 = j.chain0, torsoBone = j.torsoBone,
                                   p = A(p), d = A(d), up = j.up, seed = j.seed, a = j.a * k, b = j.b * k };
        }

        /// <summary>Renames an extra head's / tail's bones: neck_0 → neckl_0, head → headl, jaw → jawl, tail_3 → taill_3.</summary>
        static System.Func<string, string> Suffix(string sfx) => n =>
            n.StartsWith("neck_") ? "neck" + sfx + n.Substring(4) :
            n.StartsWith("tail_") ? "tail" + sfx + n.Substring(4) :
            n == "head" ? "head" + sfx : n == "jaw" ? "jaw" + sfx : n;

        /// <summary>Mount points not baked into the parts: wings on the shoulders (from the front back socket),
        /// gills and antennae on the skull (from the frill socket).</summary>
        static void VirtualSockets(Transform body, Dictionary<string, (Transform t, SocketData s)> mounts)
        {
            void Add(string name, (Transform t, SocketData s) from, Vector3 offset, Vector3 n, float size, bool mirror)
            {
                var go = new GameObject("socket_" + name).transform;
                go.SetParent(from.t.parent, false);
                go.position = from.t.position + offset;
                go.rotation = Quaternion.LookRotation(body.forward, n.normalized);
                mounts[name] = (go, new SocketData { name = name, bone = from.s.bone, s = size, mirror = mirror });
            }
            if (mounts.TryGetValue("back_1", out var b1))
                foreach (var sd in new[] { -1, 1 })
                    Add(sd < 0 ? "wing_L" : "wing_R", b1, body.right * sd * b1.s.s * .75f - body.up * b1.s.s * .15f, body.right * sd + body.up * .12f, b1.s.s * 1.25f, sd > 0);   // out = sideways: the wing design lifts itself
            if (mounts.TryGetValue("frill", out var fr))
                foreach (var sd in new[] { -1, 1 })
                    Add(sd < 0 ? "gill_L" : "gill_R", fr, body.right * sd * fr.s.s * .85f - body.up * fr.s.s * .2f, body.right * sd - body.forward * .25f, fr.s.s, sd > 0);
            // 더듬이 gene: on top of the skull, just in front of the frill
            if (mounts.TryGetValue("frill", out var fa))
                foreach (var sd in new[] { -1, 1 })
                    Add(sd < 0 ? "antenna_L" : "antenna_R", fa, body.right * sd * fa.s.s * .35f + body.up * fa.s.s * .35f + body.forward * fa.s.s * .45f,
                        body.up + body.right * sd * .25f, fa.s.s, sd > 0);
        }

        static void Ornament(Genome g, string id, Dictionary<string, (Transform t, SocketData s)> mounts)
        {
            var D = PartsLibrary.Get(id);
            var prefab = PartsLibrary.Prefab(id);
            if (D == null || !prefab) return;
            var names = new List<string>();
            switch (D.mount)
            {
                case "horn_pair": names.Add("horn_L"); names.Add("horn_R"); break;
                case "horn_nose": names.Add("horn_N"); break;
                case "tusk_pair": names.Add("tusk_L"); names.Add("tusk_R"); break;
                case "frill": names.Add("frill"); break;
                case "fin_pair": names.Add("fin_L"); names.Add("fin_R"); break;
                case "back_row": for (int i = 0; i < 16; i++) if (mounts.ContainsKey("back_" + i)) names.Add("back_" + i); break;
                case "back_mid": names.Add("back_3"); break;
                case "wing_pair": names.Add("wing_L"); names.Add("wing_R"); break;
                case "gill_pair": names.Add("gill_L"); names.Add("gill_R"); break;
                case "antenna_pair": names.Add("antenna_L"); names.Add("antenna_R"); break;
                case "shell": names.Add("back_3"); break;
            }
            int n = names.Count;
            for (int i = 0; i < n; i++)
            {
                if (!mounts.TryGetValue(names[i], out var m)) continue;
                float k = m.s.s / Mathf.Max(1e-4f, D.@ref);
                var scale = Vector3.one * k;
                if (D.mount == "back_row")
                {
                    // tallest over the middle of the back; panels stretch to close the gaps between sockets
                    scale *= .55f + .65f * Mathf.Sin(Mathf.PI * (i + .5f) / n);
                    if (D.spacing > 0 && m.s.spacing > 0) scale.z = k * 1.15f * m.s.spacing / D.spacing;
                }
                if (m.s.mirror) scale.x = -scale.x;
                var holder = new GameObject(id).transform;
                holder.SetParent(m.t, false);
                holder.localScale = scale;
                var o = Object.Instantiate(prefab, holder, false);
                Paint(o, g, D);
                if (D.mount == "wing_pair") holder.gameObject.AddComponent<WingFlap>().Init(m.s.mirror ? -1 : 1, 1f);
                if (D.mount == "gill_pair") holder.gameObject.AddComponent<WingFlap>().Init(m.s.mirror ? -1 : 1, .25f);
            }
        }

        static void Attach(Transform body, Transform torso, Dictionary<string, Transform> tb, PartsData T, Genome g,
                           string id, string[] sockets, string[] bases, string renameTo, List<Foot> feet, List<Fix> fixes,
                           Dictionary<string, (Transform t, SocketData s)> mounts, bool front = false,
                           JointData[] sockOverride = null, System.Func<string, string> rename = null, bool addSockets = true)
        {
            if (id == null || (sockOverride == null && T.Joint(sockets[0]) == null)) return;       // this torso has no such socket
            var D = PartsLibrary.Get(id);
            if (D == null || D.Joint(bases[0]) == null) return;
            var part = Object.Instantiate(PartsLibrary.Prefab(id), body, false);
            part.name = renameTo ?? D.kind;
            const string legFrom = "leg_F";
            string Rn(string n) => rename != null ? rename(n) : renameTo != null && n.StartsWith(legFrom) ? renameTo + n.Substring(legFrom.Length) : n;
            if (renameTo != null || rename != null)
                foreach (var tr in part.GetComponentsInChildren<Transform>(true)) tr.name = Rn(tr.name);
            var pb = Map(part.transform);
            if (addSockets) AddSockets(body, D, pb, mounts);           // ornament sockets (head) — before the bones move

            for (int i = 0; i < sockets.Length; i++)
            {
                var sock = sockOverride != null ? sockOverride[i] : T.Joint(sockets[i]); var bas = D.Joint(bases[i]);
                if (sock == null || bas == null) continue;
                if (!pb.TryGetValue(Rn(bas.root).ToLowerInvariant(), out var rb)) continue;
                pb.TryGetValue(Rn(bas.chain0).ToLowerInvariant(), out var c0);
                tb.TryGetValue(sock.torsoBone.ToLowerInvariant(), out var parentBone);
                if (c0) fixes.Add(new Fix { bone = c0, native = Quaternion.Inverse(body.rotation) * c0.rotation });
                if (D.kind == "leg")
                {
                    // the foot = the bone of this leg closest to the part's ground point
                    string prefix = Rn(bas.chain0).Substring(0, Rn(bas.chain0).Length - 1).ToLowerInvariant();   // leg_bl_
                    Vector3 seed = body.TransformPoint(bas.Seed);
                    Transform foot = null; float best = float.MaxValue;
                    foreach (var kv in pb)
                        if (kv.Key.StartsWith(prefix) && !kv.Key.EndsWith("root"))
                        {
                            float dd = (kv.Value.position - seed).sqrMagnitude;
                            if (dd < best) { best = dd; foot = kv.Value; }
                        }
                    if (foot) feet.Add(new Foot { bone = foot, local = foot.InverseTransformPoint(seed), front = front });
                }
                // the ring itself must match exactly; the limb beyond it only grows/shrinks gently
                float kRing = sock.b / Mathf.Max(1e-4f, bas.b);
                float kBody = Mathf.Clamp(Mathf.Pow(kRing, .6f), .5f, 2f);
                var q = Quaternion.LookRotation(sock.D, sock.Up) * Quaternion.Inverse(Quaternion.LookRotation(bas.D, bas.Up));
                rb.SetParent(parentBone ? parentBone : torso, true);
                rb.position = body.TransformPoint(sock.P);
                rb.rotation = body.rotation * q * Quaternion.Inverse(body.rotation) * rb.rotation;
                rb.localScale *= kRing;
                if (c0) c0.localScale *= kBody / kRing;
            }
            foreach (var smr in part.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;
            Paint(part, g, D);
        }

        static void ApplyFixes(Transform body, List<Fix> fixes, float amount)
        {
            foreach (var f in fixes)
                if (f.bone) f.bone.rotation = Quaternion.Slerp(f.bone.rotation, body.rotation * f.native, amount);
        }

        static Vector3 Avg(Transform body, List<Foot> feet, bool front)
        {
            Vector3 s = Vector3.zero; int n = 0;
            foreach (var f in feet) if (f.front == front) { s += body.InverseTransformPoint(f.bone.TransformPoint(f.local)); n++; }
            return n > 0 ? s / n : new Vector3(float.NaN, 0, 0);
        }

        static Dictionary<string, Transform> Map(Transform root)
        {
            var d = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) d[t.name.ToLowerInvariant()] = t;
            return d;
        }

        // ───────────────────────────── genetic palette + skin gene ─────────────────────────────
        static readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        static Vector4 V(float[] c, float k = 1) => c != null && c.Length >= 3 ? new Vector4(c[0] * k, c[1] * k, c[2] * k, 1) : new Vector4(.3f, .3f, .3f, 1);

        static void Paint(GameObject part, Genome g, PartsData d)
        {
            var gene = V(g.glowColor, 3f * g.glow);
            var skinTex = PartsLibrary.Skin(g.skin);
            var look = MonsterDB.SkinLook(g.skin);
            foreach (var r in part.GetComponentsInChildren<Renderer>())
            {
                r.GetPropertyBlock(mpb);
                mpb.SetVector("_Dorsal", V(g.dorsal)); mpb.SetVector("_Ventral", V(g.ventral)); mpb.SetVector("_Accent", V(g.accent));
                mpb.SetFloat("_LumRef", d.lum);
                mpb.SetVector("_GlowColor", gene);
                mpb.SetVector("_VeinGlow", gene * .6f);
                if (skinTex)
                {
                    mpb.SetTexture("_DetailMap", skinTex);
                    mpb.SetFloat("_DetailTiling", d.uvm / look.tile);
                    mpb.SetFloat("_DetailNormal", look.normal);
                    mpb.SetFloat("_DetailCavity", look.cavity);
                    mpb.SetFloat("_DetailSmooth", look.smooth);
                }
                else mpb.SetFloat("_DetailNormal", 0);
                r.SetPropertyBlock(mpb);
            }
        }

        // ───────────────────────────── helpers ─────────────────────────────
        /// <summary>Approximate bounds from the skeleton (skinned bounds are not valid until rendered).</summary>
        public static Bounds BoneBounds(Transform root)
        {
            var b = new Bounds(root.position, Vector3.zero); bool first = true;
            foreach (var t in root.GetComponentsInChildren<Transform>())
            {
                if (first) { b = new Bounds(t.position, Vector3.zero); first = false; }
                else b.Encapsulate(t.position);
            }
            b.Expand(new Vector3(.25f, .2f, .25f) * Mathf.Max(.4f, b.size.magnitude * .25f));
            return b;
        }

        public static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return BoneBounds(go.transform);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        // ───────────── specimen-data hologram (shown until the parts are imported) ─────────────
        static Font font;

        static void Hologram(Transform root, MonsterInst m, float h)
        {
            if (!font) font = Resources.Load<Font>("NotoSansKR");
            var go = new GameObject("SpecimenHologram", typeof(Canvas), typeof(Billboard));
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.up * (h * .5f);
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform; rt.sizeDelta = new Vector2(900, 900 * h / 1.6f); rt.localScale = Vector3.one * (1.6f / 900f);

            var bg = new GameObject("Bg", typeof(Image)); bg.transform.SetParent(go.transform, false);
            var bi = bg.GetComponent<Image>(); bi.color = new Color(.2f, .9f, .8f, .08f);
            var br = (RectTransform)bg.transform; br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = br.offsetMax = Vector2.zero;
            bg.AddComponent<Outline>().effectColor = new Color(.3f, 1f, .9f, .6f);

            var t = new GameObject("Text", typeof(Text)); t.transform.SetParent(go.transform, false);
            var tx = t.GetComponent<Text>(); tx.font = font; tx.alignment = TextAnchor.MiddleCenter; tx.fontSize = 64; tx.supportRichText = true;
            tx.color = new Color(.6f, 1f, .92f, .95f);
            tx.text = $"<size=44>표본 데이터</size>\n<b>{m.S.name}</b>\n<size=36>{m.S.eng}\n\n3D 모델 수신 대기 중</size>";
            var tr = (RectTransform)t.transform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
        }
    }
}
