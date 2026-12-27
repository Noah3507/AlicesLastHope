using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 화면 흔들림을 한 곳에서 더한다. 그리는 순간에만 메인 카메라를 옮겼다가 되돌리므로 카메라 조작과 조준에 쌓이지 않는다.
    /// 여러 연출이 동시에 흔들어도 합쳐서 한 번만 옮기고 한 번만 되돌린다.
    /// </summary>
    public static class RenderCameraOffset
    {
        static readonly List<Func<Transform, Vector3>> sources = new();
        static Transform moved;
        static Vector3 from;

        /// <param name="source">카메라를 받아 지금 옮길 거리(월드, m)를 주는 함수. 끝날 때 <see cref="Remove"/>로 뺀다.</param>
        public static void Add(Func<Transform, Vector3> source)
        {
            if (sources.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering += Begin;
                RenderPipelineManager.endCameraRendering += End;
            }
            sources.Add(source);
        }

        public static void Remove(Func<Transform, Vector3> source)
        {
            if (!sources.Remove(source) || sources.Count > 0) return;
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            Restore();
        }

        static void Begin(ScriptableRenderContext context, Camera cam)
        {
            Restore();
            if (cam.cameraType != CameraType.Game || cam != Camera.main) return;
            Vector3 offset = Vector3.zero;
            foreach (var source in sources) offset += source(cam.transform);
            if (offset == Vector3.zero) return;
            moved = cam.transform;
            from = moved.position;
            moved.position = from + offset;
        }

        static void End(ScriptableRenderContext context, Camera cam)
        {
            if (moved != null && cam.transform == moved) Restore();
        }

        static void Restore()
        {
            if (moved != null) moved.position = from;
            moved = null;
        }

        /// <summary>점점 작아지는 흔들림. t는 시작 뒤 지난 시간 s.</summary>
        public static Vector3 Shake(Transform cam, float t, float duration, float size, float frequency)
        {
            if (!(duration > 0f) || !(size > 0f) || t < 0f || t >= duration) return Vector3.zero;
            float left = 1f - t / duration, s = size * left * left, phase = t * frequency * 2f * Mathf.PI;
            return cam.up * (s * Mathf.Cos(phase)) + cam.right * (0.6f * s * Mathf.Sin(phase * 1.37f));
        }
    }
}
