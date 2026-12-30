// 물에 뜬 배처럼 천천히 오르내리고 기우뚱거림
using UnityEngine;
namespace AliceProto
{
    public class FloatBob : MonoBehaviour
    {
        public float height = .14f, tilt = 2.5f, speed = .7f; Vector3 p0; Quaternion q0; float s;
        void Awake() { p0 = transform.localPosition; q0 = transform.localRotation; s = p0.x * 1.3f + p0.z * .7f; }
        void Update() { float t = Time.time * speed + s; transform.localPosition = p0 + Vector3.up * Mathf.Sin(t) * height; transform.localRotation = q0 * Quaternion.Euler(Mathf.Sin(t * .8f + 1f) * tilt, 0f, Mathf.Sin(t * 1.1f) * tilt); }
    }
}
