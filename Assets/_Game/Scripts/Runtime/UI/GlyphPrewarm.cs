using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using TMPro;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 동적 글꼴 아틀라스에 글자를 미리 만든다(7-2 사용자 검수: 쿠키 상호작용 순간 렉).
    /// 측정 결과 첫 등장 글자의 글리프 생성·아틀라스 갱신이 한 프레임 60~110ms를 차지했다(반복 실행에서는 없음).
    /// 스테이지 시작 암전 중에 그 스테이지에서 쓸 문구의 글자를 한 번에 만들어 플레이 중 끊김을 없앤다. 표시·연출 시간은 바꾸지 않는다.
    /// </summary>
    public static class GlyphPrewarm
    {
        /// <summary>마지막 실행 결과(진단): 대상 글자 수, 새로 만든 글자 수, 걸린 시간 ms.</summary>
        public static (int characters, int added, double ms) LastResult { get; private set; }

        /// <summary>
        /// 글꼴 순서(주 글꼴 → 대체 글꼴)대로, 아직 어느 글꼴에도 없는 글자만 동적 글꼴에 추가한다.
        /// 에디터 플레이에서는 대사 표시와 마찬가지로 글꼴 에셋에 글자가 남는다(빌드 때 비움 설정 `ClearDynamicDataOnBuild`).
        /// </summary>
        public static void Prewarm(IEnumerable<TMP_FontAsset> fonts, IEnumerable<string> texts)
        {
            var sw = Stopwatch.StartNew();
            string chars = new string(texts.Where(t => !string.IsNullOrEmpty(t)).SelectMany(t => t)
                .Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).Distinct().ToArray());
            int added = 0;
            var visited = new HashSet<TMP_FontAsset>();
            // 주 글꼴마다(본문·제목) 따로: 그 글꼴 → 대체 글꼴 순서로, 앞 글꼴에 이미 있거나 방금 넣은 글자는 뒤 글꼴에 넣지 않는다.
            foreach (var root in fonts)
            {
                if (root == null) continue;
                string remaining = chars;
                var chain = new Queue<TMP_FontAsset>();
                var seen = new HashSet<TMP_FontAsset>();
                chain.Enqueue(root);
                while (chain.Count > 0 && remaining.Length > 0)
                {
                    var font = chain.Dequeue();
                    if (font == null || !seen.Add(font)) continue;
                    if (font.fallbackFontAssetTable != null)
                        foreach (var f in font.fallbackFontAssetTable) if (f != null) chain.Enqueue(f);
                    var current = font;
                    remaining = new string(remaining.Where(c => !current.HasCharacter(c)).ToArray());
                    if (remaining.Length == 0) break;
                    if (visited.Contains(font)) continue; // 같은 글꼴에 두 번 넣지 않는다(이미 넣을 수 있는 글자는 넣었다)
                    visited.Add(font);
                    if (font.atlasPopulationMode == AtlasPopulationMode.Dynamic || font.atlasPopulationMode == AtlasPopulationMode.DynamicOS)
                    {
                        font.TryAddCharacters(remaining, out string stillMissing);
                        added += remaining.Length - (stillMissing?.Length ?? 0);
                        remaining = stillMissing ?? string.Empty;
                    }
                }
            }
            sw.Stop();
            LastResult = (chars.Length, added, sw.Elapsed.TotalMilliseconds);
        }
    }
}
