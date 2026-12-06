using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>
    /// Atmosphere: drifting dust in the light, a failing fluorescent tube, pulsing tank lights and
    /// the biodome's sun panels shifting slowly like clouds passing.
    /// </summary>
    public class LabAmbience : MonoBehaviour
    {
        public List<Light> flicker = new List<Light>();
        public List<Light> pulse = new List<Light>();
        public Light sun;
        public Transform[] dustVolumes;   // box transforms (position + scale)

        float[] baseFlicker, basePulse;
        float sunBase;

        void Start()
        {
            baseFlicker = flicker.ConvertAll(l => l ? l.intensity : 0).ToArray();
            basePulse = pulse.ConvertAll(l => l ? l.intensity : 0).ToArray();
            if (sun) sunBase = sun.intensity;
            if (dustVolumes != null) foreach (var v in dustVolumes) if (v) Dust(v);
        }

        void Update()
        {
            float t = Time.time;
            for (int i = 0; i < flicker.Count; i++)
            {
                if (!flicker[i]) continue;
                // mostly steady, occasionally stutters
                float n = Mathf.PerlinNoise(t * 3f, i * 7.1f);
                float k = n > .78f ? (Mathf.PerlinNoise(t * 40f, i) > .5f ? 1f : .08f) : 1f;
                flicker[i].intensity = baseFlicker[i] * k;
            }
            for (int i = 0; i < pulse.Count; i++)
                if (pulse[i] && pulse[i].intensity < basePulse[i] * 1.3f) pulse[i].intensity = basePulse[i] * (.8f + .2f * Mathf.Sin(t * 1.4f + i * 2f));
            if (sun) sun.intensity = sunBase * (.85f + .15f * Mathf.PerlinNoise(t * .05f, 3.3f));
        }


        static Material dustMat;
        static void Dust(Transform v)
        {
            var go = new GameObject("Dust"); go.transform.SetParent(v, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.startLifetime = 14; main.startSpeed = 0.02f;
            main.startSize = new ParticleSystem.MinMaxCurve(.004f, .012f); main.maxParticles = 500;
            main.startColor = new Color(1f, .95f, .85f, .18f); main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true; main.scalingMode = ParticleSystemScalingMode.Shape;
            var em = ps.emission; em.rateOverTime = 40;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = Vector3.one;
            var noise = ps.noise; noise.enabled = true; noise.strength = .08f; noise.frequency = .3f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .3f), new GradientAlphaKey(1, .7f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            if (!dustMat)
            {
                dustMat = new Material(Fx.FindShader("Universal Render Pipeline/Particles/Unlit"));
                dustMat.SetFloat("_Surface", 1); dustMat.SetFloat("_Blend", 2);
                dustMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                dustMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                dustMat.SetFloat("_ZWrite", 0); dustMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); dustMat.renderQueue = 3050;
            }
            go.GetComponent<ParticleSystemRenderer>().material = dustMat;
        }
    }
}
