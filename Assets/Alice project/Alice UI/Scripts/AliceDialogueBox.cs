using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace AliceUISystem
{
    /// <summary>화면 아래 대사 창. 직접 한 줄씩 다루거나(ShowLine/Hide), Say 로 자동 대사를 줄줄이 넣을 수 있음</summary>
    public class AliceDialogueBox : MonoBehaviour
    {
        public AliceFade fade; public TMP_Text speaker, line; public TMP_Text[] echoes;
        public GameObject nextMark; public AliceFade hint;
        [Tooltip("한 글자씩 나오는 속도 (글자/초)")] public float charsPerSecond = 28f;
        [Tooltip("자동 대사: 글자당 읽는 시간 (초). 보이스를 넣으면 보이스 길이로 계산")] public float readPerChar = 0.05f;
        [Tooltip("자동 대사: 다 읽은 뒤 사라질 때까지 (초)")] public float autoHold = 1f;
        [Tooltip("보스 체력 막대가 떠 있을 때 위로 올리는 거리")] public float raised = 150f;

        public bool IsTyping { get; private set; }
        public bool IsTalking { get { return queue.Count > 0 || running != null; } }
        /// <summary>대사가 새로 나올 때 (이름, 대사)</summary>
        public event Action<string, string> LineShown;

        struct Q { public string who, text; public AudioClip voice; public Action done; }
        readonly Queue<Q> queue = new Queue<Q>(); Coroutine running, typing; bool echo; Vector2 home; bool homeSet; AudioSource voice;

        void Home() { if (!homeSet) { homeSet = true; home = fade.Home; } }
        public void Raise(bool on) { Home(); fade.MoveHome(home + (on ? Vector2.up * raised : Vector2.zero)); }

        public void ShowLine(string who, string text, bool isEcho = false)
        {
            fade.Show(); echo = isEcho; speaker.text = who ?? ""; string s = Balance(text ?? "");
            line.text = s; line.maxVisibleCharacters = 0; line.fontStyle = isEcho ? FontStyles.Italic : FontStyles.Normal;
            foreach (var e in echoes) { e.gameObject.SetActive(isEcho); e.text = s; e.maxVisibleCharacters = 0; }
            ShowNext(false); if (typing != null) StopCoroutine(typing); typing = StartCoroutine(Type());
            if (LineShown != null) LineShown(who, text);
        }
        IEnumerator Type()
        {
            IsTyping = true; line.ForceMeshUpdate(); int n = line.textInfo.characterCount; float t = 0f;
            while (t < n) { t += Time.deltaTime * charsPerSecond * (echo ? .6f : 1f); Visible(Mathf.FloorToInt(t)); yield return null; }
            Finish();
        }
        void Visible(int n) { line.maxVisibleCharacters = n; foreach (var e in echoes) e.maxVisibleCharacters = n; }
        void Finish() { Visible(99999); IsTyping = false; typing = null; }
        public void CompleteTyping() { if (typing != null) StopCoroutine(typing); Finish(); }
        public void ShowNext(bool on) { if (nextMark) nextMark.SetActive(on); }
        public void ShowHint(bool on) { if (hint) { if (on) hint.Show(); else hint.Hide(); } }
        public void Hide() { if (typing != null) StopCoroutine(typing); typing = null; IsTyping = false; fade.Hide(); }

        /// <summary>자동 대사. 앞 대사가 있으면 끝난 뒤에 이어서 나옴</summary>
        public void Say(string who, string text, Action done = null, AudioClip clip = null)
        {
            queue.Enqueue(new Q { who = who, text = text, voice = clip, done = done }); if (running == null) { gameObject.SetActive(true); running = StartCoroutine(Run()); }
        }
        /// <summary>남은 자동 대사를 모두 지움</summary>
        public void Clear() { queue.Clear(); if (running != null) StopCoroutine(running); running = null; Hide(); ShowHint(false); }
        IEnumerator Run()
        {
            while (queue.Count > 0)
            {
                var q = queue.Dequeue(); ShowLine(q.who, q.text); float len = 0f;
                if (q.voice) { if (!voice) { voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; } voice.clip = q.voice; voice.Play(); len = q.voice.length; }
                float t0 = Time.time; while (IsTyping) yield return null;
                float read = len > 0f ? Mathf.Max(0f, len - (Time.time - t0)) : Mathf.Max(.7f, q.text.Length * readPerChar);
                yield return new WaitForSeconds(read + autoHold);
                if (queue.Count == 0) Hide(); if (q.done != null) q.done(); if (queue.Count > 0) continue; yield return new WaitForSeconds(.15f);
            }
            running = null;
        }

        /// <summary>긴 대사는 가운데 가까운 띄어쓰기에서 두 줄로 고르게 나눔 (단어 중간에서 끊기지 않게)</summary>
        string Balance(string s)
        {
            if (s.IndexOf('\n') >= 0) return s; float w = line.rectTransform.rect.width; if (w <= 0f) w = 1400f;
            float full = line.GetPreferredValues(s, 99999f, 0f).x; int rows = Mathf.CeilToInt(full / (w * .96f)); if (rows <= 1) return s;
            int from = 0; var sb = new System.Text.StringBuilder();
            for (int r = 1; r < rows; r++)
            {
                int want = s.Length * r / rows, best = -1;
                for (int i = from + 1; i < s.Length - 1; i++) if (s[i] == ' ') { int d = Mathf.Abs(i - want) - (".,?!…".IndexOf(s[i - 1]) >= 0 ? 4 : 0); if (best < 0 || d < Mathf.Abs(best - want) - (".,?!…".IndexOf(s[best - 1]) >= 0 ? 4 : 0)) best = i; }
                if (best < 0) break; sb.Append(s, from, best - from).Append('\n'); from = best + 1;
            }
            sb.Append(s, from, s.Length - from); return sb.ToString();
        }

        void Update()
        {
            if (!echo) return; float t = Time.time; line.alpha = .78f + .2f * Mathf.Sin(t * 3f);
            for (int i = 0; i < echoes.Length; i++) { float k = (i + 1) * 5f; echoes[i].rectTransform.anchoredPosition = line.rectTransform.anchoredPosition + new Vector2(Mathf.Sin(t * (1.3f + i)) * k, -Mathf.Abs(Mathf.Cos(t * .9f)) * k * .3f); echoes[i].alpha = .16f / (i + 1); }
        }
        void LateUpdate() { if (!echo && line.alpha != 1f) line.alpha = 1f; }
    }
}
