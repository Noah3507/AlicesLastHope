using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 돌진과 패링의 연결. 패링 기능(<see cref="PlayerParry"/>)이 있는 프로젝트에만 넣는다.
    /// 퍼펙트는 피해 없이 인형을 무방비로 만들고, 일반은 줄어든 피해만 주고 인형은 공격을 이어 간다(<see cref="BabyDollController.TrySwingHit"/>과 같은 규칙).
    /// </summary>
    public sealed partial class WindupChargeMover
    {
        readonly WindupChargeFlash flash = new();
        PlayerParry targetParry;
        Transform chest;

        partial void ParryTargetChanged() => targetParry = target != null ? target.GetComponent<PlayerParry>() : null;

        partial void ParryImpact(ref bool handled)
        {
            var tier = targetParry != null ? targetParry.Judge(gameObject) : ParryTier.None;
            if (tier == ParryTier.None) return;
            handled = true;
            ParriedCount++;
            if (tier == ParryTier.Perfect)
            {
                motion.Cancel("parried");
                controller.Brain.BreakGuard(targetParry.GuardBreakDuration);
                return;
            }
            target.TryApplyDamage(new DamageInfo(targetParry.Reduce(ImpactDamage), gameObject, transform.position, attackId, 0f, guarded: true));
            motion.Impact();
        }

        /// <summary>부딪히기 직전에 기존 1타와 같은 시점, 같은 모양의 패링 섬광을 가슴 앞에서 한 번 켠다.</summary>
        partial void ParrySignalTick(WindupChargePhase before)
        {
            var phase = motion.Phase;
            if (phase != WindupChargePhase.Wind && phase != WindupChargePhase.Aim && phase != WindupChargePhase.Dash) { flash.Stop(); return; }
            if (phase != before && phase != WindupChargePhase.Dash) flash.Rearm();
            if (flash.Shown || targetParry == null || !targetParry.CanParry) return;
            var parryTuning = targetParry.Tuning;
            if (motion.TimeToImpact(Preset, Sense()) > parryTuning.firstFlashLead) return;
            flash.Show(parryTuning.hideFlashWhileInvulnerable && target.IsHitInvulnerable ? null : targetParry.Flash.prefab, parryTuning.firstFlashScale);
        }

        partial void ParrySignalFollow()
        {
            if (chest == null)
            {
                var animator = driver != null ? driver.Animator : null;
                chest = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
                if (chest == null) chest = transform;
            }
            flash.Follow(chest.position + transform.forward * 0.3f);
        }

        partial void ParrySignalStop() => flash.Stop();
        partial void ParrySignalDispose() => flash.Dispose();
    }
}
