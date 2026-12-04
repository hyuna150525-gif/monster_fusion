using UnityEngine;

namespace MonsterFusion
{
    /// <summary>Slow suspended drift and rotation for a creature floating in a tank.</summary>
    public class TankFloat : MonoBehaviour
    {
        float seed;
        void Start() => seed = Random.value * 10;
        void Update()
        {
            float t = Time.time + seed;
            transform.localPosition = new Vector3(Mathf.Sin(t * .31f) * .05f, .25f + Mathf.Sin(t * .6f) * .08f, Mathf.Cos(t * .27f) * .05f);
            transform.localRotation = Quaternion.Euler(Mathf.Sin(t * .4f) * 3, t * 8f, Mathf.Cos(t * .35f) * 3);
        }
    }
}
