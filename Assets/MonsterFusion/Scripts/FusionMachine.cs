using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>
    /// Drives the fusion lab: donors float in the two lower tanks, their genes flow as light through
    /// the pipes into the console, arcs crackle in the result tank and the new creature forms.
    /// Deliveries from the order room drop through the delivery pipe into the same result tank.
    /// </summary>
    public class FusionMachine : MonoBehaviour
    {
        public Transform tankA, tankB, tankOut;          // MF_TankA / MF_TankB / MF_TankOut anchors
        public Renderer liqA, liqB, liqOut, glowA, glowB, glowOut;
        public Light lightA, lightB, lightOut;
        public Renderer[] consoleScreens;
        public Transform gateDoor;
        public Light gateAlarm;

        public bool Busy { get; private set; }
        public string Status { get; private set; } = "대기 중";
        public float Progress { get; private set; }
        public MonsterInst InA { get; private set; }
        public MonsterInst InB { get; private set; }

        readonly Queue<IEnumerator> jobs = new Queue<IEnumerator>();
        MaterialPropertyBlock mpb;
        static readonly Color LiquidIdle = new Color(.05f, .35f, .28f);

        /// <summary>Blender (x, y, z) → Unity, matching the FBX import of Lab.fbx.</summary>
        public static Vector3 B2U(float x, float y, float z) => new Vector3(-x, z, -y);

        static readonly Vector3[] PathA = { B2U(4.3f, -9.5f, .32f), B2U(3.6f, -9.5f, .32f), B2U(3.6f, -2.2f, .32f), B2U(7.65f, -2.2f, .32f) };
        static readonly Vector3[] PathB = { B2U(15.7f, -9.5f, .32f), B2U(16.4f, -9.5f, .32f), B2U(16.4f, -2.2f, .32f), B2U(12.35f, -2.2f, .32f) };
        static readonly Vector3[] PathUp = { B2U(10f, -1.5f, .32f), B2U(10f, 2.3f, .32f), B2U(10f, 2.7f, .6f) };
        static readonly Vector3[] PathDelivery = { B2U(10f, 10.8f, 1.4f), B2U(10f, 10.8f, 6.0f), B2U(10f, 4.2f, 6.0f), B2U(10f, 4.2f, 5.0f) };

        void Start()
        {
            mpb = new MaterialPropertyBlock();
            var gm = GameManager.I;
            gm.Fused += (a, b, r) => jobs.Enqueue(FuseJob(a, b, r));
            gm.Delivered += m => jobs.Enqueue(DeliveryJob(m));
            gm.Released += m => StartCoroutine(GateCycle(m.S.IsFinal));
            SetLiquid(liqA, LiquidIdle, .5f); SetLiquid(liqB, LiquidIdle, .5f); SetLiquid(liqOut, LiquidIdle, .5f);
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            while (true)
            {
                if (jobs.Count > 0) { Busy = true; yield return StartCoroutine(jobs.Dequeue()); Busy = false; Status = "대기 중"; Progress = 0; }
                yield return null;
            }
        }

        // ───────────── helpers ─────────────
        void SetLiquid(Renderer r, Color c, float emit)
        {
            if (!r) return;
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", new Color(c.r, c.g, c.b, .38f));
            mpb.SetColor("_EmissionColor", c * emit);
            r.SetPropertyBlock(mpb);
        }

        void SetGlow(Renderer r, Color c, float k)
        {
            if (!r) return;
            r.GetPropertyBlock(mpb); mpb.SetColor("_EmissionColor", c * k); r.SetPropertyBlock(mpb);
        }

        GameObject Float(MonsterInst m, Transform tank, float h, float rad)
        {
            var go = MonsterFactory.Build(m, tank, h, rad);
            go.transform.localPosition = Vector3.zero;
            var rig = go.GetComponentInChildren<CreatureRig>(); if (rig) rig.inTank = true;
            go.AddComponent<TankFloat>();
            return go;
        }

        IEnumerator Scale(Transform t, float from, float to, float dur)
        {
            if (!t) yield break;
            Vector3 b = t.localScale;
            for (float e = 0; e < dur; e += Time.deltaTime)
            {
                if (!t) yield break;
                float k = Mathf.SmoothStep(from, to, e / dur);
                t.localScale = b * k; yield return null;
            }
            if (t) t.localScale = b * to;
        }

        IEnumerator Orbs(Vector3[] path, Color c, float dur, int count)
        {
            var orbs = new List<GameObject>();
            for (int i = 0; i < count; i++)
            {
                var o = new GameObject("GeneOrb"); o.transform.SetParent(transform);
                var l = o.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = 1.6f; l.intensity = 2.5f; l.shadows = LightShadows.None;
                var tr = o.AddComponent<TrailRenderer>(); tr.time = .35f; tr.startWidth = .12f; tr.endWidth = 0;
                tr.material = OrbMaterial(); tr.startColor = c * 2f; tr.endColor = new Color(c.r, c.g, c.b, 0);
                orbs.Add(o);
            }
            float total = 0; for (int i = 1; i < path.Length; i++) total += Vector3.Distance(path[i - 1], path[i]);
            for (float e = 0; e < dur; e += Time.deltaTime)
            {
                for (int i = 0; i < orbs.Count; i++)
                {
                    float u = Mathf.Repeat(e / dur * 1.6f - i * .12f, 1f);
                    orbs[i].transform.position = Along(path, total, u) + Vector3.up * .32f;
                }
                yield return null;
            }
            foreach (var o in orbs) Destroy(o);
        }

        static Vector3 Along(Vector3[] p, float total, float u)
        {
            float d = u * total;
            for (int i = 1; i < p.Length; i++)
            {
                float seg = Vector3.Distance(p[i - 1], p[i]);
                if (d <= seg) return Vector3.Lerp(p[i - 1], p[i], seg > 0 ? d / seg : 0);
                d -= seg;
            }
            return p[p.Length - 1];
        }

        static Material orbMat;
        static Material OrbMaterial()
        {
            if (!orbMat)
            {
                var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                orbMat = new Material(sh);
                orbMat.SetFloat("_Surface", 1); orbMat.SetFloat("_Blend", 2); // additive
                orbMat.SetColor("_BaseColor", Color.white);
                orbMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); orbMat.EnableKeyword("_BLENDMODE_ADD");
                orbMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                orbMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                orbMat.SetFloat("_ZWrite", 0);
                orbMat.renderQueue = 3100;
            }
            return orbMat;
        }

        IEnumerator Arcs(Transform tank, float radius, float height, float dur)
        {
            var arcs = new List<LineRenderer>();
            for (int i = 0; i < 4; i++)
            {
                var o = new GameObject("Arc"); o.transform.SetParent(tank, false);
                var lr = o.AddComponent<LineRenderer>(); lr.positionCount = 10; lr.useWorldSpace = true;
                lr.widthMultiplier = .035f; lr.material = OrbMaterial();
                lr.startColor = lr.endColor = new Color(.6f, 1f, .95f, 1f) * 2.5f;
                arcs.Add(lr);
            }
            for (float e = 0; e < dur; e += Time.deltaTime)
            {
                foreach (var lr in arcs)
                {
                    bool on = Random.value < .55f; lr.enabled = on; if (!on) continue;
                    float a0 = Random.value * Mathf.PI * 2, a1 = a0 + Random.Range(1.5f, 3.5f);
                    float y0 = Random.Range(.1f, height), y1 = Random.Range(.1f, height);
                    for (int k = 0; k < lr.positionCount; k++)
                    {
                        float t = k / (lr.positionCount - 1f);
                        float a = Mathf.Lerp(a0, a1, t), y = Mathf.Lerp(y0, y1, t);
                        float r = radius * (1 - Mathf.Sin(t * Mathf.PI) * .55f);
                        lr.SetPosition(k, tank.position + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r) + Random.insideUnitSphere * .07f);
                    }
                }
                if (lightOut) lightOut.intensity = Random.Range(12f, 40f);
                yield return new WaitForSeconds(.05f);
            }
            foreach (var lr in arcs) Destroy(lr.gameObject);
        }

        IEnumerator Bubbles(Transform tank, float radius, float height, float dur, Color c)
        {
            var go = new GameObject("Bubbles"); go.transform.SetParent(tank, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.startLifetime = height / .9f; main.startSpeed = .9f; main.startSize = new ParticleSystem.MinMaxCurve(.02f, .07f);
            main.startColor = new Color(c.r + .4f, c.g + .4f, c.b + .4f, .55f); main.maxParticles = 300; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 70;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = radius * .85f; sh.rotation = new Vector3(-90, 0, 0);
            var noise = ps.noise; noise.enabled = true; noise.strength = .15f; noise.frequency = 1.5f;
            var r = go.GetComponent<ParticleSystemRenderer>(); r.material = OrbMaterial();
            yield return new WaitForSeconds(dur);
            em.rateOverTime = 0;
            Destroy(go, height / .9f + .5f);
        }

        // ───────────── jobs ─────────────
        IEnumerator FuseJob(MonsterInst a, MonsterInst b, MonsterInst r)
        {
            InA = a; InB = b; Status = "유전자 추출 중"; Progress = 0;
            var ca = a.S.tint; var cb = b.S.tint;
            var goA = Float(a, tankA, 2.4f, 1.05f); var goB = Float(b, tankB, 2.4f, 1.05f);
            StartCoroutine(Scale(goA.transform, .2f, 1f, 1.2f)); StartCoroutine(Scale(goB.transform, .2f, 1f, 1.2f));
            SetLiquid(liqA, Color.Lerp(LiquidIdle, ca, .6f), 2.5f); SetLiquid(liqB, Color.Lerp(LiquidIdle, cb, .6f), 2.5f);
            SetGlow(glowA, ca, 6); SetGlow(glowB, cb, 6);
            StartCoroutine(Bubbles(tankA, 1.1f, 3.3f, 5f, ca)); StartCoroutine(Bubbles(tankB, 1.1f, 3.3f, 5f, cb));
            if (lightA) lightA.color = ca; if (lightB) lightB.color = cb;
            yield return new WaitForSeconds(2f);

            // donors dissolve; genes stream along the pipes into the console
            Status = "유전자 서열 전송 중"; Progress = .25f;
            StartCoroutine(Scale(goA.transform, 1f, 0f, 2.5f)); StartCoroutine(Scale(goB.transform, 1f, 0f, 2.5f));
            StartCoroutine(Orbs(PathA, Color.Lerp(ca, Color.cyan, .4f), 3f, 6));
            yield return StartCoroutine(Orbs(PathB, Color.Lerp(cb, Color.cyan, .4f), 3f, 6));
            Destroy(goA); Destroy(goB); InA = InB = null;
            SetLiquid(liqA, LiquidIdle, .5f); SetLiquid(liqB, LiquidIdle, .5f); SetGlow(glowA, new Color(.25f, 1f, .85f), 3); SetGlow(glowB, new Color(.25f, 1f, .85f), 3);

            // console → result tank, arcs
            Status = "유전자 재조합 중"; Progress = .55f;
            var mix = Color.Lerp(ca, cb, .5f);
            StartCoroutine(Orbs(PathUp, mix * 1.5f, 2f, 8));
            SetLiquid(liqOut, Color.Lerp(LiquidIdle, mix, .7f), 4f); SetGlow(glowOut, mix, 9);
            StartCoroutine(Bubbles(tankOut, 1.35f, 3.7f, 7f, mix));
            yield return StartCoroutine(Arcs(tankOut, 1.35f, 3.6f, 3.2f));

            // birth
            Status = "새 생명체 형성"; Progress = .85f;
            if (lightOut) { lightOut.intensity = 60; lightOut.color = Color.white; }
            var goR = Float(r, tankOut, 2.9f, 1.3f);
            yield return StartCoroutine(Scale(goR.transform, .05f, 1f, 2.5f));
            if (lightOut) { lightOut.intensity = 12; lightOut.color = r.S.tint * 1.4f; }
            Status = string.IsNullOrEmpty(GameManager.I.LastMutation) ? "합성 완료" : "돌연변이 감지"; Progress = 1f;
            yield return new WaitForSeconds(4.5f);

            yield return StartCoroutine(TransferOut(goR, r));
        }

        IEnumerator DeliveryJob(MonsterInst m)
        {
            Status = "배송 캡슐 수신"; Progress = .3f;
            yield return StartCoroutine(Orbs(PathDelivery, new Color(1f, .8f, .45f), 1.6f, 4));
            if (lightOut) { lightOut.intensity = 40; lightOut.color = new Color(1f, .85f, .6f); }
            SetLiquid(liqOut, Color.Lerp(LiquidIdle, m.S.tint, .5f), 2.5f);
            StartCoroutine(Bubbles(tankOut, 1.35f, 3.7f, 3f, m.S.tint));
            var go = Float(m, tankOut, 2.9f, 1.3f);
            yield return StartCoroutine(Scale(go.transform, .3f, 1f, 1f));
            if (lightOut) lightOut.intensity = 12;
            Status = "검역 완료"; Progress = 1f;
            yield return new WaitForSeconds(3.5f);
            yield return StartCoroutine(TransferOut(go, m));
        }

        IEnumerator TransferOut(GameObject go, MonsterInst m)
        {
            Status = "생물 거주구로 이송";
            if (go) yield return StartCoroutine(Scale(go.transform, 1f, 0f, 1.2f));
            if (go) Destroy(go);
            SetLiquid(liqOut, LiquidIdle, .5f); SetGlow(glowOut, new Color(.25f, 1f, .85f), 3);
            if (lightOut) { lightOut.color = new Color(.4f, 1f, .9f); lightOut.intensity = 9; }
            GameManager.I.Transfer(m);
        }

        IEnumerator GateCycle(bool final)
        {
            if (!gateDoor) yield break;
            Vector3 closed = gateDoor.localPosition, open = closed + Vector3.up * 3.4f;
            for (float e = 0; e < 1.6f; e += Time.deltaTime)
            {
                gateDoor.localPosition = Vector3.Lerp(closed, open, Mathf.SmoothStep(0, 1, e / 1.6f));
                if (gateAlarm) gateAlarm.intensity = (Mathf.Sin(e * 12) > 0 ? 20 : 3);
                yield return null;
            }
            yield return new WaitForSeconds(final ? 8f : 3f);
            for (float e = 0; e < 1.6f; e += Time.deltaTime)
            {
                gateDoor.localPosition = Vector3.Lerp(open, closed, Mathf.SmoothStep(0, 1, e / 1.6f));
                if (gateAlarm) gateAlarm.intensity = (Mathf.Sin(e * 12) > 0 ? 20 : 3);
                yield return null;
            }
            gateDoor.localPosition = closed;
            if (gateAlarm) gateAlarm.intensity = 5f;
        }
    }
}
