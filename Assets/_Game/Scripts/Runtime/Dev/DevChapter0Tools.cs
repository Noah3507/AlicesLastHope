using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용: 챕터 0 진행 상태·입력 제한·낙하 복구 검수 키와 진단 표시. Unity Editor와 Development Build에서만 동작한다
    /// (출시 빌드에서는 Awake에서 스스로 꺼진다). 키는 최종 기획 키가 아니며 게임 키(WASD·Shift·Space·1·2·E·C·Enter·F·T·Esc)와
    /// 기존 개발 키(F1~F9, [ ], Home, K, L, Delete, R, M, B)와 겹치지 않게 왼쪽·오른쪽 Ctrl + 기능 키를 쓴다.
    /// Ctrl+F1 진단 표시 · Ctrl+F2/F3 입력 제한 A/B · Ctrl+F5 재시작 · Ctrl+F6 맵 밖 낙하 · Ctrl+F7 높은 곳 맵 밖 낙하(자유 낙하 4초)
    /// · Ctrl+F8 자동 복구 중단 · Ctrl+F9 진행 상태 개발용 설정. (Ctrl+F4는 창 닫기와 겹칠 수 있어 쓰지 않는다.)
    /// 2단계 대사 검수: Ctrl+F10 컷신 샘플 · Ctrl+F11 게임플레이 샘플 · Ctrl+F12 지연 시작(3초) 켜기/끄기.
    /// 지연 시작은 달리는 중 대사 시작을 검수하려고 둔 개발 도구 전용 기능이다(Shift+W와 Ctrl 키 동시 입력이 어려운 키보드 대비). 실제 대사에는 지연이 없다.
    /// 샘플은 개발 검수 전용이며 실제 오프닝·숲·토끼굴 트리거와 진행 상태(OpeningSeen 포함)에 연결하지 않는다.
    /// 3단계 오프닝 보호: 오프닝이 준비(Prepared)부터 종료 처리까지 진행 중이면 Ctrl+F6/F7(맵 밖 이동: 자동 복구가 멈춰 있어 허공에 남을 수 있음)과
    /// Ctrl+F10/F11(샘플 대사: 오프닝 대사를 교체함)을 무시하고, 이미 예약된 지연 샘플은 실행하지 않고 버린다(오프닝 뒤에 갑자기 실행되지 않게).
    /// Ctrl+F5 일반 재시작은 그대로 허용한다.
    /// 3단계 개발용 재시작: Ctrl+Shift+F5 새 게임 재시작(오프닝 다시 재생) · Ctrl+Shift+F9 오프닝 시청 처리 후 재시작(오프닝 생략).
    /// 키 선택 이유: 기능 키 F1~F12가 모두 쓰이고 있어(F4 제외) 같은 재시작 계열 F5와 세션·진행 상태 계열 F9에 Shift를 더했다.
    /// Alt 조합은 OS·그래픽 드라이버 단축키와 겹칠 수 있어 쓰지 않는다. Shift가 눌려 있으면 Ctrl+F5·Ctrl+F9 기존 동작은 실행하지 않는다.
    /// 세션 변경은 디렉터가 실제 씬 로드 요청이 시작될 때만 적용하므로 거부·중복·실패·취소에서는 세션이 바뀌지 않는다.
    /// 5단계 상호작용 검수: Ctrl+Shift+F10 검수 세트 생성(<see cref="DevInteractionTestSet"/>, 다시 누르면 지우고 다시 만듦). Shift가 눌려 있으면 Ctrl+F10 컷신 샘플은 실행하지 않는다
    /// (같은 입력으로 두 기능이 함께 실행되지 않음). 오프닝·입력 제한·낙하 복구·재시작 중, 게임플레이 시작 전에는 생성을 거부한다.
    /// 6단계 토끼굴 연출 보호: 오프닝 보호(Ctrl+F6/F7·F10/F11 무시, 예약된 지연 샘플 버림)를 토끼굴 진입 연출이 진행 중일 때도 똑같이 적용한다.
    /// Ctrl+F5·Ctrl+Shift+F5·Ctrl+Shift+F9 재시작은 허용한다. 새 개발 키는 추가하지 않았다. 진단 표시에 숲·토끼굴 줄을 더했다.
    /// </summary>
    public sealed class DevChapter0Tools : MonoBehaviour
    {
        [SerializeField] Chapter0Director director;
        [SerializeField] FallRecovery recovery;
        [SerializeField] PlayerInputReader reader;
        [SerializeField] DialogueRunner dialogueRunner;
        [Tooltip("상호작용 검수 세트(Ctrl+Shift+F10)와 진단 표시에 쓰는 플레이어 상호작용.")]
        [SerializeField] PlayerInteractor interactor;
        [Tooltip("숲 진입 대사 판정(진단 표시용).")]
        [SerializeField] Chapter0ForestEntryTrigger forestTrigger;
        [Tooltip("개발 검수용 컷신 샘플(C0-OP-01~04).")]
        [SerializeField] DialogueSequence cutsceneSample;
        [Tooltip("개발 검수용 게임플레이 샘플(C0-FR-01).")]
        [SerializeField] DialogueSequence gameplaySample;
        [Tooltip("지연 시작 모드의 지연 시간 s(개발 도구 전용).")]
        [SerializeField] float delayedStartSeconds = 3f;
        [Tooltip("시작할 때 진단 표시를 켤지.")]
        [SerializeField] bool showOverlay = true;

        readonly object blockA = new DevToken("Dev block A");
        readonly object blockB = new DevToken("Dev block B");
        readonly object suspendToken = new DevToken("Dev recovery suspend");
        GUIStyle style;
        string lastAction = "-";
        bool delayedStart;
        DialogueSequence pendingSample;
        float pendingTime;

        sealed class DevToken
        {
            readonly string name;
            public DevToken(string name) => this.name = name;
            public override string ToString() => name;
        }

        public bool ShowOverlay { get => showOverlay; set => showOverlay = value; }
        /// <summary>마지막 개발 동작·거부 이유(진단 표시와 같은 문구).</summary>
        public string LastAction => lastAction;
        GameplayInputGate Gate => director != null ? director.InputGate : null;

        public void Configure(Chapter0Director stageDirector, FallRecovery fallRecovery, PlayerInputReader inputReader)
        {
            director = stageDirector;
            recovery = fallRecovery;
            reader = inputReader;
        }

        void Awake()
        {
            if (!Debug.isDebugBuild) enabled = false; // 출시 빌드에서는 키와 표시 모두 끈다.
        }

        void OnDisable()
        {
            pendingSample = null;
            if (Gate != null) { Gate.Unblock(blockA); Gate.Unblock(blockB); }
            if (recovery != null) recovery.Resume(suspendToken);
        }

        /// <summary>오프닝이 준비부터 종료 처리까지 진행 중인지(개발 기능 일부를 막는다).</summary>
        public bool OpeningActive => director != null && director.Opening != null && director.Opening.IsRunning;
        /// <summary>토끼굴 진입 연출이 수락부터 종료 처리까지 진행 중인지(6단계, 오프닝과 같은 개발 기능을 막는다).</summary>
        public bool RabbitHoleActive => director != null && director.RabbitHoleEntry != null && director.RabbitHoleEntry.IsRunning;
        /// <summary>보호 대상 연출(오프닝·토끼굴)이 진행 중인지. 막힌 이유 문구.</summary>
        string ProtectedReason => OpeningActive ? "opening running" : RabbitHoleActive ? "rabbit hole sequence running" : null;

        void Update()
        {
            if (pendingSample != null && ProtectedReason != null)
            {
                // 예약된 지연 샘플은 오프닝·토끼굴 대사를 교체하지 않고, 연출이 끝난 뒤 갑자기 실행되지도 않도록 버린다.
                lastAction = $"{pendingSample.sequenceId} delayed start dropped ({ProtectedReason})";
                pendingSample = null;
            }
            if (pendingSample != null && Time.unscaledTime >= pendingTime)
            {
                var sample = pendingSample;
                pendingSample = null;
                PlaySample(sample);
            }
            var k = Keyboard.current;
            if (k == null) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed)) return;
            bool shift = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
            if (k.f1Key.wasPressedThisFrame) showOverlay = !showOverlay;
            if (k.f2Key.wasPressedThisFrame) ToggleBlock(blockA);
            if (k.f3Key.wasPressedThisFrame) ToggleBlock(blockB);
            if (k.f5Key.wasPressedThisFrame)
            {
                if (shift) Restart(Chapter0RestartSession.NewGame);
                else Restart();
            }
            if (k.f6Key.wasPressedThisFrame) DropOffMap(2f);
            if (k.f7Key.wasPressedThisFrame) DropOffMap(200f);
            if (k.f8Key.wasPressedThisFrame) ToggleSuspend();
            if (k.f9Key.wasPressedThisFrame)
            {
                if (shift) Restart(Chapter0RestartSession.MarkOpeningSeen);
                else MarkProgress();
            }
            if (k.f10Key.wasPressedThisFrame)
            {
                if (shift) SpawnInteractionTestSet();
                else RequestSample(cutsceneSample);
            }
            if (k.f11Key.wasPressedThisFrame) RequestSample(gameplaySample);
            if (k.f12Key.wasPressedThisFrame)
            {
                delayedStart = !delayedStart;
                lastAction = $"dialogue delayed start ({delayedStartSeconds:F0}s) -> {(delayedStart ? "ON" : "OFF")}";
            }
        }

        /// <summary>상호작용 검수 세트를 플레이어 앞에 만든다(이전 세트는 지움). 부적절한 상태에서는 거부하고 이유를 남긴다.</summary>
        public bool SpawnInteractionTestSet()
        {
            string refuse =
                !Debug.isDebugBuild ? "development builds only" :
                interactor == null ? "no PlayerInteractor" :
                director == null ? "no director" :
                ProtectedReason != null ? ProtectedReason :
                !director.HasGameplayStarted ? "gameplay not started" :
                director.IsRestarting || director.IsLoadRequested ? "restarting" :
                Gate != null && Gate.IsBlocked ? "input blocked" :
                recovery != null && recovery.IsRecovering ? "fall recovery running" : null;
            if (refuse != null) { lastAction = $"interaction test set refused ({refuse})"; return false; }
            var set = DevInteractionTestSet.Spawn(interactor.transform, interactor.ViewCamera, out string error);
            lastAction = set != null ? "interaction test set spawned ahead (A..F)" : $"interaction test set failed ({error})";
            return set != null;
        }

        void RequestSample(DialogueSequence sample)
        {
            if (ProtectedReason != null) { lastAction = $"dialogue sample ignored ({ProtectedReason})"; return; }
            if (sample == null || dialogueRunner == null) { lastAction = "dialogue sample not configured"; return; }
            if (!delayedStart) { PlaySample(sample); return; }
            pendingSample = sample;
            pendingTime = Time.unscaledTime + Mathf.Max(0f, delayedStartSeconds);
            lastAction = $"{sample.sequenceId} starts in {delayedStartSeconds:F0}s";
        }

        void PlaySample(DialogueSequence sample)
        {
            if (dialogueRunner == null || sample == null) return;
            if (ProtectedReason != null) { lastAction = $"{sample.sequenceId} ignored ({ProtectedReason})"; return; }
            bool ok = dialogueRunner.Play(sample, sample.defaultMode, reason => lastAction = $"{sample.sequenceId} ended: {reason}");
            lastAction = ok ? $"{sample.sequenceId} playing ({sample.defaultMode})" : $"{sample.sequenceId} rejected: {dialogueRunner.LastError}";
        }

        public void ToggleBlock(object token)
        {
            var gate = Gate;
            if (gate == null) return;
            if (gate.IsBlockedBy(token)) gate.Unblock(token); else gate.Block(token);
            lastAction = $"{token} -> {(gate.IsBlockedBy(token) ? "ON" : "OFF")}";
        }

        void Restart(Chapter0RestartSession session = Chapter0RestartSession.Keep)
        {
            if (director == null) return;
            string what = session switch
            {
                Chapter0RestartSession.NewGame => "new game restart",
                Chapter0RestartSession.MarkOpeningSeen => "opening-seen restart",
                _ => "restart",
            };
            lastAction = director.RequestRestart(session)
                ? what + " requested"
                : $"{what} ignored ({(director.IsRestarting ? "already restarting" : director.LastRestartError ?? "rejected")})";
        }

        void ToggleSuspend()
        {
            if (recovery == null) return;
            if (recovery.IsSuspendedBy(suspendToken)) recovery.Resume(suspendToken); else recovery.Suspend(suspendToken);
            lastAction = $"recovery suspend -> {(recovery.IsSuspendedBy(suspendToken) ? "ON" : "OFF")}";
        }

        void MarkProgress()
        {
            if (director == null) return;
            var p = director.Progress;
            p.MarkMoveTutorialDone();
            p.MarkInteractTutorialDone();
            p.MarkForestLineDone();
            p.MarkRabbitHoleEntered();
            p.SetObjective("dev.test_objective");
            lastAction = "progress set (restart should clear it)";
        }

        /// <summary>플레이어를 맵 밖 허공(아래에 아무 콜라이더도 없는 곳)으로 옮겨 떨어뜨린다. height = 현재 높이에서 더할 높이.</summary>
        void DropOffMap(float height)
        {
            if (ProtectedReason != null) { lastAction = $"fall off map ignored ({ProtectedReason}: auto recovery is suspended)"; return; }
            if (recovery == null || recovery.Player == null) return;
            var player = recovery.Player;
            Vector3 origin = player.transform.position;
            for (float r = 20f; r <= 400f; r += 20f)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI / 8f;
                    Vector3 p = origin + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (Physics.Raycast(new Vector3(p.x, 500f, p.z), Vector3.down, 1000f, Physics.AllLayers, QueryTriggerInteraction.Ignore)) continue;
                    p.y = origin.y + height;
                    player.Teleport(p, player.FacingYaw);
                    lastAction = $"dropped off map at {p:F0} (+{height:F0}m)";
                    return;
                }
            }
            lastAction = "no empty spot found off map";
        }

        string OpeningLine()
        {
            if (director == null) return "";
            var opening = director.Opening;
            string state = opening != null ? $"{opening.State} result {opening.Result}{(opening.LastIssue != null ? " (" + opening.LastIssue + ")" : "")}" : "(none)";
            return $"Start mode: {director.StartMode}   Opening: {state}   GameplayStarted: {director.HasGameplayStarted}{(director.IsGameplayStartPending ? " (pending)" : "")}\n";
        }

        string ForestAndRabbitHoleLines()
        {
            string text = "";
            if (forestTrigger != null)
            {
                bool done = forestTrigger.IsDone;
                string dist = float.IsInfinity(forestTrigger.CurrentDistance) ? "-" : forestTrigger.CurrentDistance.ToString("F1");
                text += $"Forest line: distance {dist} m / threshold {forestTrigger.EntryThreshold:F1} m   done: {done}   attempts {forestTrigger.PlayAttempts}" +
                        $"{(forestTrigger.LastIssue != null ? "   issue: " + forestTrigger.LastIssue : "")}\n";
            }
            var rabbit = director != null ? director.RabbitHoleEntry : null;
            if (rabbit != null)
                text += $"Rabbit hole: {rabbit.State}   result {rabbit.Result}{(rabbit.LastIssue != null ? "   issue: " + rabbit.LastIssue : "")}\n";
            return text;
        }

        void OnGUI()
        {
            if (!showOverlay) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = true, wordWrap = false };
            var gate = Gate;
            var progress = director != null ? director.Progress : null;
            string text =
                "<b>[DEV] Chapter 0 game flow</b>  (Ctrl+F1 hide)\n" +
                $"Input blocked: {(gate != null && gate.IsBlocked ? "<color=#ff8080>YES</color>" : "no")}  owners: {(gate != null ? gate.DescribeOwners() : "(no gate)")}\n" +
                $"Jump suppressed until Space released: {(reader != null && reader.JumpSuppressed ? "YES" : "no")}\n" +
                $"OpeningSeen (session): {GameSessionState.OpeningSeen}   Restarting: {(director != null && director.IsRestarting)}\n" +
                OpeningLine() +
                ForestAndRabbitHoleLines() +
                $"Progress: {(progress != null ? progress.ToString() : "-")}\n";
            if (recovery != null)
            {
                var m = recovery.Monitor;
                text +=
                    $"Safe position: {(recovery.HasSafePosition ? recovery.SafePosition.ToString("F2") + $" yaw {recovery.SafeYaw:F0}" : "none")}\n" +
                    $"Ground {m.StableGroundTimer:F2}s  Free fall {m.FreeFallTimer:F2}s  Feet y {recovery.Player.transform.position.y:F2}\n" +
                    $"Auto recovery suspended: {recovery.IsSuspended} ({recovery.SuspensionCount})   Recovering: {recovery.IsRecovering}\n" +
                    $"Recoveries: {recovery.RecoveryCount}  last: {recovery.LastReason}{(recovery.LastUsedSpawn ? " -> spawn" : "")}" +
                    $"{(recovery.LastFallbackReason != null ? " (" + recovery.LastFallbackReason + ")" : "")}\n" +
                    (recovery.HasFailed ? $"<color=#ff8080>FAILED: {recovery.LastFailure}</color>\n" : "");
            }
            if (dialogueRunner != null)
            {
                var line = dialogueRunner.CurrentLine;
                text += $"Dialogue: {dialogueRunner.State}{(dialogueRunner.IsPlaying ? $" {dialogueRunner.CurrentMode} line {dialogueRunner.LineIndex} ({line?.id}) chars {dialogueRunner.VisibleCharacters}" : "")}" +
                        $"   advance suppressed: {(dialogueRunner.AdvanceSuppressed ? "YES" : "no")}   delayed start: {(delayedStart ? "ON" : "off")}{(pendingSample != null ? $" ({pendingTime - Time.unscaledTime:F1}s)" : "")}\n";
            }
            if (interactor != null)
            {
                var shown = interactor.DisplayedTarget;
                var set = DevInteractionTestSet.Current;
                text += $"Interaction: prompt {(shown != null ? "\"" + shown.PromptText + "\"" : "-")}   last F: {interactor.LastResult}   success {interactor.SuccessCount}" +
                        $"   F held-guard: {(interactor.PressSuppressed ? "YES" : "no")}\n" +
                        (set != null ? $"Test set: {set.Describe()}\n" : "");
            }
            text +=
                $"Last dev action: {lastAction}\n" +
                "Ctrl+F2/F3 block A/B · F5 restart · F6 fall off map · F7 high fall · F8 suspend recovery · F9 set progress\n" +
                "Ctrl+F10 cutscene sample · F11 gameplay sample · F12 delayed start · Ctrl+Shift+F10 interaction test set\n" +
                "Ctrl+Shift+F5 new game restart (replay opening) · Ctrl+Shift+F9 mark opening seen + restart (skip opening)\n" +
                "During the opening and the rabbit hole sequence: Ctrl+F6/F7/F10/F11 are ignored";
            var size = style.CalcSize(new GUIContent(text));
            // 대사창(화면 아래 가운데)을 가리지 않도록 왼쪽 위에 그린다.
            GUI.Box(new Rect(10f, 10f, size.x + 8f, size.y), text, style);
        }
    }
}
