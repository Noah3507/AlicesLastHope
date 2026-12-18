using System.Collections.Generic;
using AlicesLastHope.Dialogue;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 숲 진입 대사(6단계, DD-037): 플레이어가 숲 어둠 효과가 시작되는 지점에 들어서면 C0-FR-01을 게임플레이 대사로 한 번 출력한다.
    ///
    /// 판정 [임시 T-07/Q-045]: 숲 볼륨(Forest_DarkVolume)과 같은 GameObject의 활성 Collider 전체에 대한 플레이어 루트 위치의
    /// 최근접 거리(Collider.ClosestPoint, 상자 안이면 0)가 Volume.blendDistance + entryDistanceOffset 이하이면 진입이다.
    /// Volume이 가중치를 계산하는 방식과 같지만 기준점은 카메라가 아니라 플레이어다(카메라 회전만으로는 발생하지 않음). blendDistance는 실행 중 Volume에서 읽는다.
    /// 진입 이벤트가 아니라 위치 상태로 매 프레임 판정하므로, 제한·다른 대사 때문에 기다렸다가 풀렸을 때 아직 범위 안이면 재생한다.
    ///
    /// 기록: 재생이 받아들여지거나(Play true) 종료 콜백이 오면 즉시 ForestLineDone(재생 수락 = 출력 시작). 이후 중단·교체돼도 다시 재생하지 않는다.
    /// 거부되면 기록하지 않고 retryDelaySeconds 뒤 다시 시도한다(경고는 범위 안에서 한 번).
    /// 자기 재생 식별: 게임플레이 대사는 GateToken이 null이라 종료 콜백과 CurrentSequence·CurrentMode로 식별한다.
    /// 비활성화돼도 진행 중인 숲 대사는 끊지 않는다(입력 제한을 잡지 않으므로 정리할 소유권이 없다).
    /// 같은 프레임 F 수락: PlayerInteractor(-90)가 먼저 실행되어 토끼굴 연출이 게이트를 잡으므로 이 컴포넌트(기본 순서)는 시작하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Chapter0ForestEntryTrigger : MonoBehaviour
    {
        [SerializeField] Chapter0Director director;
        [Tooltip("판정 기준(플레이어 루트, 발 위치).")]
        [SerializeField] Transform player;
        [Tooltip("숲 어둠 볼륨 GameObject(Forest_DarkVolume). 같은 GameObject의 Collider를 Awake에서 모은다.")]
        [SerializeField] GameObject forestVolume;
        [SerializeField] DialogueRunner dialogueRunner;
        [Tooltip("숲 진입 대사(C0-FOREST).")]
        [SerializeField] DialogueSequence sequence;
        [Tooltip("토끼굴 진입 연출. 진행 중에는 숲 대사를 시작하지 않는다.")]
        [SerializeField] Chapter0RabbitHoleEntry rabbitHole;
        [Tooltip("볼륨 blendDistance에 더하는 진입 여유 거리 m [임시 0, 직접 플레이 후 조정].")]
        [SerializeField] float entryDistanceOffset = 0f;
        [Tooltip("재생이 거부됐을 때 다시 시도할 간격 s.")]
        [SerializeField, Min(0f)] float retryDelaySeconds = 1f;

        readonly List<Collider> colliders = new();
        Volume volume;
        float retryAt = float.NegativeInfinity;
        bool warned;

        /// <summary>마지막으로 잰 최근접 거리 m(완료 뒤에는 갱신하지 않음). 재기 전이면 무한대.</summary>
        public float CurrentDistance { get; private set; } = float.PositiveInfinity;
        /// <summary>진입 경계 거리 m(blendDistance + entryDistanceOffset).</summary>
        public float EntryThreshold => BlendDistance + entryDistanceOffset;
        public float BlendDistance => volume != null ? volume.blendDistance : 0f;
        public float EntryDistanceOffset { get => entryDistanceOffset; set => entryDistanceOffset = value; }
        public float RetryDelaySeconds { get => retryDelaySeconds; set => retryDelaySeconds = Mathf.Max(0f, value); }
        /// <summary>마지막 문제(거부 이유 등, 진단용). 정상이면 null.</summary>
        public string LastIssue { get; private set; }
        /// <summary>재생 시도 횟수(진단·테스트용).</summary>
        public int PlayAttempts { get; private set; }
        /// <summary>재생이 받아들여진 순간의 최근접 거리(진단·테스트용). 없으면 무한대.</summary>
        public float DistanceAtPlay { get; private set; } = float.PositiveInfinity;
        public int ColliderCount => colliders.Count;
        public DialogueSequence Sequence => sequence;
        public bool IsDone => director != null && director.Progress.ForestLineDone;

        internal void Configure(Chapter0Director stageDirector, Transform playerRoot, GameObject volumeObject, DialogueRunner runner, DialogueSequence forest, Chapter0RabbitHoleEntry rabbitHoleEntry)
        {
            director = stageDirector;
            player = playerRoot;
            forestVolume = volumeObject;
            dialogueRunner = runner;
            sequence = forest;
            rabbitHole = rabbitHoleEntry;
            Collect();
        }

        void Awake() => Collect();

        void Collect()
        {
            colliders.Clear();
            volume = null;
            if (forestVolume == null) return;
            volume = forestVolume.GetComponent<Volume>();
            forestVolume.GetComponents(colliders);
        }

        /// <summary>플레이어 루트 위치에서 볼륨의 활성 Collider까지의 최근접 거리(상자 안이면 0). 활성 Collider가 없으면 무한대.</summary>
        public float DistanceTo(Vector3 position)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < colliders.Count; i++)
            {
                var c = colliders[i];
                if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                float d = Vector3.Distance(c.ClosestPoint(position), position);
                if (d < best) best = d;
                if (best <= 0f) break;
            }
            return best;
        }

        void Update()
        {
            if (director == null) return;
            var progress = director.Progress;
            if (progress.ForestLineDone) return; // 완료 뒤에는 거리도 재지 않는다
            if (player != null) CurrentDistance = DistanceTo(player.position); // 진단 표시용(대기 중에도 보인다)

            if (!director.isActiveAndEnabled || !director.HasGameplayStarted) return;
            if (director.IsRestarting || director.IsLoadRequested) return;
            var gate = director.InputGate;
            if (gate != null && gate.IsBlocked) return; // 오프닝·컷신·낙하 복구·토끼굴 연출 포함
            if (rabbitHole != null && rabbitHole.IsRunning) return;
            if (dialogueRunner == null || sequence == null || player == null || volume == null)
            {
                LastIssue = "not configured (" + (dialogueRunner == null ? "runner " : "") + (sequence == null ? "sequence " : "") + (player == null ? "player " : "") + (volume == null ? "volume" : "") + ")";
                return;
            }
            if (dialogueRunner.IsPlaying) return; // 다른 대사를 끊지 않고 끝나기를 기다린다
            if (Time.unscaledTime < retryAt) return;
            if (CurrentDistance > EntryThreshold) return;

            PlayAttempts++;
            float distance = CurrentDistance;
            bool endedDuringPlay = false;
            bool played = dialogueRunner.Play(sequence, DialoguePlayMode.Gameplay, _ =>
            {
                endedDuringPlay = true;
                if (director != null) director.Progress.MarkForestLineDone();
            });
            if (played || endedDuringPlay)
            {
                progress.MarkForestLineDone();
                DistanceAtPlay = distance;
                LastIssue = null;
                return;
            }
            retryAt = Time.unscaledTime + retryDelaySeconds;
            LastIssue = "forest line Play rejected: " + dialogueRunner.LastError;
            if (!warned)
            {
                warned = true;
                Debug.LogWarning("[Chapter0ForestEntryTrigger] " + LastIssue + $" (retrying every {retryDelaySeconds:F1}s)", this);
            }
        }
    }
}
