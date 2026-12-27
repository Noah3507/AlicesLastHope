using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>돌진의 패링 신호 섬광 하나. 언제 켤지는 <see cref="WindupChargeMover"/>가 정한다. 한 돌진에 한 번만 켠다.</summary>
    sealed class WindupChargeFlash
    {
        /// <summary>몸에 가리지 않게 카메라 쪽으로 당기는 거리 m(아기 인형 손 섬광과 같다).</summary>
        const float TowardCamera = 0.25f;

        ParticleSystem effect, source;

        /// <summary>이번 돌진에서 신호 시점이 이미 지났는지(무적이라 숨긴 경우 포함).</summary>
        public bool Shown { get; private set; }

        public void Rearm() => Shown = false;

        /// <summary>신호를 켠다. prefab이 null이면 켜지 않고 이번 돌진의 신호만 끝낸다.</summary>
        public void Show(ParticleSystem prefab, float scale)
        {
            Shown = true;
            if (prefab == null) return;
            if (effect == null || source != prefab)
            {
                Dispose();
                effect = Object.Instantiate(prefab);
                source = prefab;
            }
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.transform.localScale = Vector3.one * scale;
            effect.Play(true);
        }

        public void Stop()
        {
            if (effect != null) effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void Follow(Vector3 point)
        {
            if (effect == null) return;
            var cam = Camera.main;
            effect.transform.position = cam != null ? Vector3.MoveTowards(point, cam.transform.position, TowardCamera) : point;
        }

        public void Dispose()
        {
            if (effect != null) Object.Destroy(effect.gameObject);
            effect = null;
        }
    }
}
