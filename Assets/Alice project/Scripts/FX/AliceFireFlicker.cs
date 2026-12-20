// 벽난로 불빛 깜빡임 (거인방). 빛 세기와 위치를 펄린 노이즈로 살짝 흔듦.
using UnityEngine;

namespace AliceFX
{
    [RequireComponent(typeof(Light))]
    public class AliceFireFlicker : MonoBehaviour
    {
        public float baseIntensity = 6f;
        [Range(0, 1)] public float flicker = 0.25f;
        public float speed = 7f;
        public float jitter = 0.08f;           // m
        Light lt; Vector3 home; float seed;

        void Awake() { lt = GetComponent<Light>(); home = transform.localPosition; seed = Random.value * 100f; }

        void Update()
        {
            float t = Time.time * speed + seed;
            float n = Mathf.PerlinNoise(t, 0.3f) * 0.7f + Mathf.PerlinNoise(t * 2.7f, 5.1f) * 0.3f;
            lt.intensity = baseIntensity * (1f - flicker + flicker * 2f * n);
            transform.localPosition = home + new Vector3(Mathf.PerlinNoise(t * 0.8f, 9f) - 0.5f, Mathf.PerlinNoise(t * 0.8f, 13f) - 0.5f, 0f) * jitter * 2f;
        }
    }
}
