using BMC.Core;
using BMC.Patch.Core;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.Cutscene
{

    /// <summary>遊戲端接線：片名表與亂數（不得引用遊戲型別）。</summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class CutsceneHooks
    {
        /// <summary>片是否在遊戲表裡（接 TbCutscene）；null＝不檢查。</summary>
        public static System.Func<string, bool> IsKnownClip;

        /// <summary>抽路線亂數；null＝new Random()。</summary>
        public static System.Func<System.Random> GetRng;
    }

    /// <summary>
    /// 小動畫的 manifest（美術產線 build_cutscene.py 產出的 ArtProject~/Cutscene/{名}/manifest.json，原樣匯入）。
    /// 只取播放要用的欄位，其餘（action、fx、patch、total_ms、report 用的欄位）忽略。
    /// 兩種格式：一般（beats）與分支（segments＋routes，wiki art_cutscene_branch）；有 segments 就當分支讀。
    /// </summary>
    public sealed class CutsceneManifest
    {
        public string name;
        public int[] size;
        public List<FrameDef> frames;
        public List<BeatDef> beats;
        /// <summary>分支：段落名 → 這段的 beats。</summary>
        public Dictionary<string, List<BeatDef>> segments;
        /// <summary>分支：路線名 → 段落與結果。</summary>
        public Dictionary<string, RouteDef> routes;

        public sealed class FrameDef
        {
            public string id;
            public string file;
        }

        public sealed class BeatDef
        {
            public string frame;
            public int ms;
            public List<SfxDef> sfx;
        }

        public sealed class SfxDef
        {
            public string id;
            public int offset_ms;
            public float gain = 1f;
        }

        public sealed class RouteDef
        {
            public List<string> segments;
            public string outcome;
            public bool reversal;
            /// <summary>沒寫當 1。</summary>
            public float weight = 1f;
        }
    }

    /// <summary>
    /// 一條演出路線：照順序播的拍子（一般格式只有一條，分支格式＝段落接起來）。
    /// </summary>
    public sealed class CutsceneRoute
    {
        public const string OutcomeSuccess = "success", OutcomeFail = "fail";

        /// <summary>路線名；一般格式是空字串。</summary>
        public readonly string Name;
        /// <summary>success／fail；一般格式是 null（不分結果）。</summary>
        public readonly string Outcome;
        public readonly bool Reversal;
        public readonly float Weight;
        /// <summary>段落名（一般格式是空陣列）。</summary>
        public readonly string[] Segments;
        /// <summary>每拍放第幾張（CutsceneClip.FrameSprites 的索引）。同一張可以重複出現（來回重播）。</summary>
        public readonly int[] BeatFrames;
        /// <summary>每拍多長（毫秒）。</summary>
        public readonly int[] BeatMs;
        /// <summary>每拍從第幾毫秒開始（第 0 拍＝0），長度＝拍數。</summary>
        public readonly int[] BeatStartMs;
        public readonly int TotalMs;
        /// <summary>這條路線有沒有任何一拍寫了 sfx：有才去找音軌。</summary>
        public readonly bool HasSfx;
        /// <summary>音軌資源名：一般 {名}_sfx，分支 {名}_{路線}_sfx（同 build_cutscene.py 的輸出檔名）。</summary>
        public readonly string SfxTrackAsset;

        internal CutsceneRoute(string clipName, string name, string outcome, bool reversal, float weight, string[] segments,
            int[] beatFrames, int[] beatMs, bool hasSfx)
        {
            Name = name;
            Outcome = outcome;
            Reversal = reversal;
            Weight = weight;
            Segments = segments;
            BeatFrames = beatFrames;
            BeatMs = beatMs;
            HasSfx = hasSfx;
            SfxTrackAsset = string.IsNullOrEmpty(name) ? clipName + "_sfx" : $"{clipName}_{name}_sfx";
            BeatStartMs = new int[beatMs.Length];
            int t = 0;
            for (int i = 0; i < beatMs.Length; i++)
            {
                BeatStartMs[i] = t;
                t += beatMs[i];
            }
            TotalMs = t;
        }
    }

    /// <summary>
    /// 一段全螢幕逐幀小動畫（規格見 wiki art_cutscene〈播放〉、art_cutscene_branch〈播放〉）。
    ///
    /// 【讀 manifest，不寫成程式常數】manifest 是美術產線的輸出、時間表的唯一來源：幀 id 不再是 00～NN
    /// （衍生幀 04s、05d…），一段動畫二三十拍，每拍還帶 sfx。寫成常數要人工抄、容易抄錯，改節拍還要重出 DLL；
    /// 讀 TextAsset 則美術重產後 Code Master 換檔即可，資源熱更就能修。
    ///
    /// 【分支】有 segments＋routes 時每條路線各是一條 <see cref="CutsceneRoute"/>，播放前用 <see cref="PickRoute"/> 照結果抽；
    /// 只有 beats 的舊格式（起床）當成唯一一條、不分結果的路線。
    ///
    /// 【資源】全部以檔名定址（YooAsset AddressByFileName），所以檔名要全專案唯一：
    ///   - manifest：Audio/Cutscene/{名}_cutscene.json（TextAsset。不放 Config：那是 Luban 的產出目錄，重產可能被清；Sprite 收集器只收圖）
    ///   - 幀圖：Sprite/UI/Cutscene/ 底下 manifest frames[].file 那些 png（例 wakeup_00.png）
    ///   - 音軌：Audio/Cutscene/{名}_sfx.wav，分支每條路線 {名}_{路線}_sfx.wav（只有那條路線有 sfx 時才找）
    /// </summary>
    public sealed class CutsceneClip
    {
/// <summary>成功時走逆轉路線的機率（wiki art_cutscene_branch〈演出路線怎麼抽〉，暫定）。</summary>
        public const double ReversalChance = 0.15;
public readonly string Name;
        public readonly int Width, Height;
        /// <summary>每張幀圖的資源名（frames[].file 去掉副檔名）。</summary>
        public readonly string[] FrameSprites;
        /// <summary>所有路線（manifest 的順序）；一般格式只有一條。</summary>
        public readonly CutsceneRoute[] Routes;
        /// <summary>是不是分支格式（segments＋routes）。</summary>
        public readonly bool IsBranching;

        public static string ManifestAsset(string name) => name + "_cutscene";

        CutsceneClip(string name, int w, int h, string[] sprites, CutsceneRoute[] routes, bool branching)
        {
            Name = name;
            Width = w;
            Height = h;
            FrameSprites = sprites;
            Routes = routes;
            IsBranching = branching;
        }

        /// <summary>照名字找路線；找不到回 null。一般格式的唯一路線名是空字串。</summary>
        public CutsceneRoute Route(string routeName)
        {
            foreach (var r in Routes)
                if (r.Name == (routeName ?? ""))
                    return r;
            return null;
        }

        /// <summary>
        /// 照結果抽一條路線（wiki art_cutscene_branch〈演出路線怎麼抽〉）：
        /// 成功＝<see cref="ReversalChance"/> 走逆轉路線、其餘在一般成功路線裡照 weight 抽（只有其中一種時就用那種）；
        /// 失敗＝在失敗路線裡照 weight 抽。一般格式不分結果，回唯一一條。沒有符合的路線回 null。
        /// rng 給 null 用 Game.normalRand（遊戲的一般亂數）；測試傳固定種子的 Random。
        /// <paramref name="successRoute"/>：成功且沒抽到逆轉時改播這條（例：釣魚照釣到的東西選大魚／小魚），找不到就照 weight 抽。
        /// </summary>
        public CutsceneRoute PickRoute(bool success, System.Random rng = null, string successRoute = null)
        {
            if (!IsBranching)
                return Routes[0];
            if (rng == null)
                rng = CutsceneHooks.GetRng?.Invoke() ?? new System.Random();
            var normal = new List<CutsceneRoute>();
            var reversal = new List<CutsceneRoute>();
            foreach (var r in Routes)
            {
                if (success && r.Outcome == CutsceneRoute.OutcomeSuccess)
                    (r.Reversal ? reversal : normal).Add(r);
                else if (!success && r.Outcome == CutsceneRoute.OutcomeFail)
                    normal.Add(r);
            }
            if (success && reversal.Count > 0 && (normal.Count == 0 || rng.NextDouble() < ReversalChance))
                return PickWeighted(reversal, rng);
            if (success && successRoute != null)
                foreach (var r in normal)
                    if (r.Name == successRoute)
                        return r;
            return PickWeighted(normal, rng);
        }

        static CutsceneRoute PickWeighted(List<CutsceneRoute> pool, System.Random rng)
        {
            if (pool.Count == 0)
                return null;
            double sum = 0;
            foreach (var r in pool)
                sum += Math.Max(0f, r.Weight);
            if (sum <= 0)
                return pool[rng.Next(pool.Count)];
            double x = rng.NextDouble() * sum;
            foreach (var r in pool)
            {
                x -= Math.Max(0f, r.Weight);
                if (x < 0)
                    return r;
            }
            return pool[pool.Count - 1];
        }

        /// <summary>解析並檢查 manifest；不合格回 null 並給原因（不丟例外）。</summary>
        public static CutsceneClip Parse(string json, out string error)
        {
            error = null;
            CutsceneManifest m;
            try { m = JsonConvert.DeserializeObject<CutsceneManifest>(json); }
            catch (Exception e)
            {
                error = "manifest 不是合法 JSON：" + e.Message;
                return null;
            }
            if (m == null || string.IsNullOrEmpty(m.name))
            {
                error = "manifest 沒有 name";
                return null;
            }
            if (m.size == null || m.size.Length != 2 || m.size[0] <= 0 || m.size[1] <= 0)
            {
                error = "manifest 的 size 不是 [寬, 高]";
                return null;
            }
            if (m.frames == null || m.frames.Count == 0)
            {
                error = "manifest 沒有 frames";
                return null;
            }
            var index = new Dictionary<string, int>();
            var sprites = new string[m.frames.Count];
            for (int i = 0; i < m.frames.Count; i++)
            {
                var f = m.frames[i];
                if (f == null || string.IsNullOrEmpty(f.id) || string.IsNullOrEmpty(f.file) || index.ContainsKey(f.id))
                {
                    error = $"frames[{i}] 缺 id／file 或 id 重複";
                    return null;
                }
                index[f.id] = i;
                sprites[i] = System.IO.Path.GetFileNameWithoutExtension(f.file);
            }

            bool branching = m.segments != null && m.segments.Count > 0;
            var routes = new List<CutsceneRoute>();
            if (!branching)
            {
                var r = BuildRoute(m.name, "", null, false, 1f, Array.Empty<string>(), m.beats, index, out error);
                if (r == null)
                    return null;
                routes.Add(r);
            }
            else
            {
                if (m.routes == null || m.routes.Count == 0)
                {
                    error = "有 segments 但沒有 routes";
                    return null;
                }
                string first = null;
                foreach (var kv in m.routes)
                {
                    var def = kv.Value;
                    if (def == null || def.segments == null || def.segments.Count == 0)
                    {
                        error = $"路線 {kv.Key} 沒有段落";
                        return null;
                    }
                    if (def.outcome != CutsceneRoute.OutcomeSuccess && def.outcome != CutsceneRoute.OutcomeFail)
                    {
                        error = $"路線 {kv.Key} 的 outcome 要是 success 或 fail";
                        return null;
                    }
                    if (def.reversal && def.outcome != CutsceneRoute.OutcomeSuccess)
                    {
                        error = $"逆轉路線 {kv.Key} 的 outcome 要是 success";
                        return null;
                    }
                    if (first == null)
                        first = def.segments[0];
                    else if (def.segments[0] != first)
                    {
                        error = $"路線 {kv.Key} 的第一段不是共同開頭 {first}";
                        return null;
                    }
                    var beats = new List<CutsceneManifest.BeatDef>();
                    foreach (var sg in def.segments)
                    {
                        if (!m.segments.TryGetValue(sg, out var segBeats) || segBeats == null)
                        {
                            error = $"路線 {kv.Key} 用到不存在的段落 {sg}";
                            return null;
                        }
                        beats.AddRange(segBeats);
                    }
                    var r = BuildRoute(m.name, kv.Key, def.outcome, def.reversal, def.weight, def.segments.ToArray(), beats, index, out error);
                    if (r == null)
                        return null;
                    routes.Add(r);
                }
            }
            return new CutsceneClip(m.name, m.size[0], m.size[1], sprites, routes.ToArray(), branching);
        }

        static CutsceneRoute BuildRoute(string clipName, string name, string outcome, bool reversal, float weight, string[] segments,
            List<CutsceneManifest.BeatDef> beats, Dictionary<string, int> index, out string error)
        {
            error = null;
            string where = string.IsNullOrEmpty(name) ? "beats" : $"路線 {name}";
            if (beats == null || beats.Count == 0)
            {
                error = $"{where} 沒有拍子";
                return null;
            }
            var beatFrames = new int[beats.Count];
            var beatMs = new int[beats.Count];
            bool hasSfx = false;
            for (int i = 0; i < beats.Count; i++)
            {
                var b = beats[i];
                if (b == null || b.frame == null || !index.TryGetValue(b.frame, out int fi))
                {
                    error = $"{where} 第 {i} 拍的 frame 不在 frames 裡";
                    return null;
                }
                if (b.ms <= 0)
                {
                    error = $"{where} 第 {i} 拍的 ms 要大於 0";
                    return null;
                }
                beatFrames[i] = fi;
                beatMs[i] = b.ms;
                if (b.sfx != null && b.sfx.Count > 0)
                    hasSfx = true;
            }
            return new CutsceneRoute(clipName, name, outcome, reversal, weight, segments, beatFrames, beatMs, hasSfx);
        }
    }

    /// <summary>
    /// 播放的時間規則（純邏輯，Edit Mode 測試 CutsceneTimelineTests 直接測這裡）。
    ///
    /// 【每拍至少顯示 1 幀】每一幀最多前進一拍：t（從第一拍開始的毫秒）＋半幀 ≥ 下一拍的開始，就換下一拍。
    /// 所以 40 ms 的閃白、重複出現的來回幀在 60 fps（16.7 ms）都看得到，掉到 20 fps 也至少一幀。
    /// 【不累積延遲】判斷用的是「每拍的絕對開始時間」，不是「上一拍顯示了多久」：短拍被撐長一幀，
    /// 下一拍照原本的開始時間比，晚了就少停一點，碰到比一幀長的拍就追回來。連續好幾拍都比一幀短時才會暫時落後，
    /// 落後最多（連續短拍數）幀。
    /// 【半幀】換圖點取最接近的那一幀（不是一律下一幀），平均誤差從半幀降到接近 0。
    /// </summary>
    public static class CutsceneTimeline
    {
        /// <summary>這一幀該顯示哪一拍。cur＝上一幀顯示的拍；tMs＝現在的動畫時間；halfFrameMs＝半幀。</summary>
        public static int Advance(int cur, double tMs, double halfFrameMs, int[] beatStartMs)
        {
            int next = cur + 1;
            if (next < beatStartMs.Length && tMs + halfFrameMs >= beatStartMs[next])
                return next;
            return cur;
        }

        /// <summary>正常播完後音軌最多再響多久（毫秒）。</summary>
        public const int TailMaxMs = 1000;
        /// <summary>尾音的最後這麼多毫秒線性淡出。</summary>
        public const int TailFadeMs = 200;

        /// <summary>播完後 msAfterEnd 毫秒時尾音的音量倍率：0～800 ms 為 1，800～1000 ms 線性降到 0，之後 0（＝停）。</summary>
        public static float TailGain(double msAfterEnd)
        {
            if (msAfterEnd <= TailMaxMs - TailFadeMs)
                return 1f;
            if (msAfterEnd >= TailMaxMs)
                return 0f;
            return (float)((TailMaxMs - msAfterEnd) / TailFadeMs);
        }

        /// <summary>最後一拍顯示到時間、可以收了。</summary>
        public static bool Finished(int cur, double tMs, double halfFrameMs, int[] beatStartMs, int totalMs)
            => cur >= beatStartMs.Length - 1 && tMs + halfFrameMs >= totalMs;

        /// <summary>固定幀率模擬：回傳每個畫面幀顯示的拍（第 k 幀在 k×1000/fps 毫秒）。測試用。</summary>
        public static List<int> Simulate(CutsceneRoute clip, double fps)
        {
            var shown = new List<int>();
            double frameMs = 1000.0 / fps, half = frameMs / 2;
            int cur = 0;
            for (int k = 0; k < 100000; k++)
            {
                double t = k * frameMs;
                if (k > 0)
                {
                    if (Finished(cur, t, half, clip.BeatStartMs, clip.TotalMs))
                        break;
                    cur = Advance(cur, t, half, clip.BeatStartMs);
                }
                shown.Add(cur);
            }
            return shown;
        }
    }

    /// <summary>
    /// 播一段 <see cref="CutsceneClip"/> 的 UIT 元素：鋪滿父層（透明，底色由面板決定），圖置中、包在基本框裡（UIT_CutsceneFrame.uxml）。
    /// 【不滿版】（使用者 12/05）1 原圖像素＝1 個介面美術像素（點數由專案提供，預設 <see cref="UiPx"/>），跟其他介面同一個像素大小（PanelSettings 是整數倍 ConstantPixelSize，
    /// 所以每個原圖像素都剛好落在整數個實體像素上）。框的樣板缺了就只放圖、不包框，照樣播。
    ///
    /// 逐張換圖、不補間、不縮放鏡頭；圖不染色（UIT 不吃 SceneLight 的環境色，tint 固定白）。
    /// 圖的大小以 UI 點計；Gate 開場可要求雙倍，換解析度時只在整數倍率間切換。
    ///
    /// 【音效：整條音軌】beats 有 sfx 時，美術的 cutscene_sfx.py 已經把每拍的音效（專案 SFX 與 synth 合成）
    /// 照 offset、gain 混成一條 {名}_sfx.wav，檔案第 0 個取樣＝第一拍開始。遊戲只播這一條，不逐拍觸發：
    /// 音效彼此的間隔是取樣精準的、峰值與限幅美術端已處理、synth 本來就只有音軌，也只有一個延遲要補。
    /// 用 PlayScheduled 排在 DSP 時鐘上，畫面時鐘對齊同一個起點；<see cref="AvSyncOffsetMs"/> 補輸出延遲。
    /// 音量照遊戲音效設定（AudioMgr 的 SFX 音量、SFX 靜音、全域靜音），播放中每幀跟著更新。
    /// 跳過、中斷、面板被關（元素離開面板）時立刻停掉並銷毀音源。
    /// 【尾音保險】正常播完後音軌最多再響 <see cref="CutsceneTimeline.TailMaxMs"/>，最後 <see cref="CutsceneTimeline.TailFadeMs"/> 淡出後停
    /// （企劃裁定）。尾音在畫面結束前收完、或延長最後一拍是美術端的責任，這裡只防拖到黑幕關。
    /// beats 沒有 sfx 就不找音軌（起床動畫）；有 sfx 但缺音軌只記 Warning，照樣無聲播。
    /// 分支：每條路線各一條音軌 {名}_{路線}_sfx，只載抽到的那條，播法與停法同上。
    /// </summary>
    public sealed class CutsceneView : VisualElement
    {
        /// <summary>
        /// 音畫偏移（毫秒）：正值＝聲音比畫面早排這麼多，補聲音輸出比畫面上屏慢的那段。
        /// 實機量測後調（量法見 wiki art_cutscene〈播放〉）；未量之前是 0。
        /// </summary>
        public const int AvSyncOffsetMs = 0;

        /// <summary>有音軌時起點排在多久之後（秒），讓 PlayScheduled 排得準；必須大於偏移。</summary>
        const double ScheduleLeadSeconds = 0.1;

        readonly string clipName;
        readonly Image image;
        readonly int requestedPixelMultiplier;
        readonly int artPixelPoints;
        VisualElement frameBox;
        int appliedPixelMultiplier;
        CutsceneClip clip;
        CutsceneRoute route;
        Sprite[] frames;
        AudioClip track;
        AudioSource source;
        /// <summary>尾音淡出的倍率（播放中是 1）。</summary>
        float tailGain = 1f;

        public CutsceneView(string clipName, int pixelMultiplier = 1)
            : this(clipName, pixelMultiplier, UiPx) { }

        /// <summary>Use the calling project's art pixel size in UI points.</summary>
        public CutsceneView(string clipName, int pixelMultiplier, int artPixelPoints)
        {
            if (artPixelPoints < 1)
                throw new ArgumentOutOfRangeException(nameof(artPixelPoints));
            this.clipName = clipName;
            requestedPixelMultiplier = Math.Clamp(pixelMultiplier, 1, GateIntroMultiplier);
            this.artPixelPoints = artPixelPoints;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            style.alignItems = Align.Center;
            style.justifyContent = Justify.Center;
            style.display = DisplayStyle.None;

            image = new Image
            {
                pickingMode = PickingMode.Ignore,
                scaleMode = ScaleMode.StretchToFill,
                tintColor = Color.white,
            };
            image.style.flexShrink = 0;
            image.style.backgroundColor = Color.black;
            Add(image);

            // 面板被關、元素被拿掉：聲音一起收
            RegisterCallback<GeometryChangedEvent>(_ => Fit());
            RegisterCallback<DetachFromPanelEvent>(_ => StopAudio());
        }

        /// <summary>這次抽到的路線名（一般格式是空字串；還沒載入是 null）。</summary>
        public string RouteName => route?.Name;

        /// <summary>
        /// 載 manifest、選路線，再載這條路線用到的幀圖與（有 sfx 時）音軌。manifest 或任何一張圖缺就整段不播（流程照走，不卡）。
        /// <paramref name="success"/>：遊戲已判定的結果（分支格式照它抽路線，一般格式不看）。
        /// <paramref name="routeName"/>：指定路線（測試、除錯用），給了就不抽。<paramref name="rng"/>：亂數來源，null＝Game.normalRand。
        /// <paramref name="successRoute"/>：見 <see cref="CutsceneClip.PickRoute"/>。
        /// </summary>
        public async UniTask<bool> LoadAsync(bool success = true, string routeName = null, System.Random rng = null, string successRoute = null)
        {
            // 表裡沒有這部片＝當缺檔（遊戲接 IsKnownClip → TbCutscene）
            if (CutsceneHooks.IsKnownClip != null && !CutsceneHooks.IsKnownClip(clipName))
            {
                Log.Warning($"[Cutscene] {clipName} 未註冊，不播");
                return false;
            }
            string manifestName = CutsceneClip.ManifestAsset(clipName);
            if (!ResMgr.Instance.Check(manifestName))
            {
                Log.Warning($"[Cutscene] {clipName} 缺 manifest {manifestName}，不播");
                return false;
            }
            var text = await ResMgr.Instance.LoadUIAssetAsync<TextAsset>(manifestName);
            string error = null;
            var parsed = text != null ? CutsceneClip.Parse(text.text, out error) : null;
            if (parsed == null)
            {
                Log.Warning($"[Cutscene] {clipName} manifest 讀不到或不合格（{error ?? "TextAsset 是空的"}），不播");
                return false;
            }

            var picked = routeName != null ? parsed.Route(routeName) : parsed.PickRoute(success, rng, successRoute);
            if (picked == null)
            {
                Log.Warning($"[Cutscene] {clipName} 沒有符合的路線（{(routeName != null ? "指定 " + routeName : success ? "成功" : "失敗")}），不播");
                return false;
            }

            // 只載這條路線用到的圖（索引照 FrameSprites，沒用到的格留 null）
            var names = new string[parsed.FrameSprites.Length];
            foreach (int fi in picked.BeatFrames)
                names[fi] = parsed.FrameSprites[fi];
            foreach (var n in names)
            {
                if (n == null)
                    continue;
                if (!ResMgr.Instance.Check(n))
                {
                    Log.Warning($"[Cutscene] {clipName} 缺圖 {n}，不播");
                    return false;
                }
            }
            var tasks = new UniTask<Sprite[]>[names.Length];
            for (int i = 0; i < names.Length; i++)
                tasks[i] = names[i] != null ? ResMgr.Instance.LoadSprite(names[i]) : UniTask.FromResult<Sprite[]>(null);
            var results = await UniTask.WhenAll(tasks);
            var loaded = new Sprite[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] == null)
                    continue;
                if (results[i] == null || results[i].Length == 0)
                    return false;
                loaded[i] = results[i][0];
                if (loaded[i].texture != null)
                    loaded[i].texture.filterMode = FilterMode.Point;
            }

            if (picked.HasSfx)
                track = await LoadTrackAsync(picked.SfxTrackAsset);

            clip = parsed;
            route = picked;
            frames = loaded;
            await WrapInFrameAsync();
            Fit();
            return true;
        }

        /// <summary>框的樣板（只有一個 .bmc-frame 的 box，樣式在 UIT_Game.uss .bmc-cutscene-box）。</summary>
        const string FrameAsset = "UIT_CutsceneFrame";

        /// <summary>把圖搬進基本框。樣板缺或讀不到就照舊只放圖（只記 Warning）。</summary>
        async UniTask WrapInFrameAsync()
        {
            if (image.parent != this)
                return;
            if (!ResMgr.Instance.Check(FrameAsset))
            {
                Log.Warning($"[Cutscene] 缺框樣板 {FrameAsset}，不包框");
                return;
            }
            var vta = await ResMgr.Instance.LoadUIAssetAsync<VisualTreeAsset>(FrameAsset);
            var tree = vta != null ? vta.Instantiate() : null;
            var box = tree?.Q("box");
            if (box == null)
            {
                Log.Warning($"[Cutscene] 框樣板 {FrameAsset} 讀不到或沒有 box，不包框");
                return;
            }
            tree.pickingMode = PickingMode.Ignore;
            tree.style.flexShrink = 0;
            frameBox = box;
            frameBox.style.flexShrink = 0;
            frameBox.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            box.Add(image);
            Add(tree);
        }

        async UniTask<AudioClip> LoadTrackAsync(string name)
        {
            if (!ResMgr.Instance.Check(name))
            {
                Log.Warning($"[Cutscene] {clipName} 有 sfx 但缺音軌 {name}，無聲播放");
                return null;
            }
            var a = await ResMgr.Instance.LoadUIAssetAsync<AudioClip>(name);
            if (a == null)
                return null;
            if (a.loadState != AudioDataLoadState.Loaded)
            {
                a.LoadAudioData();
                float waited = 0f;
                while (a.loadState == AudioDataLoadState.Loading && waited < 2f)
                {
                    await UniTask.Yield();
                    waited += Time.unscaledDeltaTime;
                }
            }
            return a.loadState == AudioDataLoadState.Loaded ? a : null;
        }

        /// <summary>
        /// 套件的預設美術像素點數。使用不同像素規格的專案可在建立播放器時指定。
        /// </summary>
        public const int UiPx = 4;

        /// <summary>只有 Gate 自動片頭要求雙倍；一般播放與鑑賞維持單倍。</summary>
        public const int GateIntroMultiplier = 2;
        public const int ViewportMargin = 8;

        /// <summary>包含實際框線／內距後仍放得下才用雙倍，絕不以小數倍率塞進去。</summary>
        public static int PixelMultiplierFor(int requested, int width, int height,
            float availableWidth, float availableHeight, float frameWidth, float frameHeight)
            => PixelMultiplierFor(requested, width, height, availableWidth, availableHeight, frameWidth, frameHeight, UiPx);

        public static int PixelMultiplierFor(int requested, int width, int height,
            float availableWidth, float availableHeight, float frameWidth, float frameHeight, int artPixelPoints)
        {
            if (artPixelPoints < 1)
                throw new ArgumentOutOfRangeException(nameof(artPixelPoints));
            requested = Math.Clamp(requested, 1, GateIntroMultiplier);
            if (requested == 1 || width <= 0 || height <= 0
                || !(availableWidth > 0) || !(availableHeight > 0))
                return 1;
            return width * (float)artPixelPoints * requested + frameWidth + ViewportMargin * 2 <= availableWidth
                && height * (float)artPixelPoints * requested + frameHeight + ViewportMargin * 2 <= availableHeight
                ? requested : 1;
        }

        /// <summary>原圖與整數像素倍率；外框隨內容計算，解析度變動重新判斷能否放雙倍。</summary>
        void Fit()
        {
            if (clip == null)
                return;
            float extraWidth = 0, extraHeight = 0;
            if (frameBox != null)
            {
                var rs = frameBox.resolvedStyle;
                extraWidth = rs.paddingLeft + rs.paddingRight + rs.borderLeftWidth + rs.borderRightWidth;
                extraHeight = rs.paddingTop + rs.paddingBottom + rs.borderTopWidth + rs.borderBottomWidth;
                if (float.IsNaN(extraWidth)) extraWidth = 0;
                if (float.IsNaN(extraHeight)) extraHeight = 0;
            }
            int multiplier = PixelMultiplierFor(requestedPixelMultiplier, clip.Width, clip.Height,
                contentRect.width, contentRect.height, extraWidth, extraHeight, artPixelPoints);
            if (appliedPixelMultiplier == multiplier)
                return;
            appliedPixelMultiplier = multiplier;
            image.style.width = clip.Width * artPixelPoints * multiplier;
            image.style.height = clip.Height * artPixelPoints * multiplier;
        }

        void Show(int beat) => image.sprite = frames[route.BeatFrames[beat]];

        /// <summary>
        /// 照節拍逐張播（規則見 <see cref="CutsceneTimeline"/>）。<paramref name="skip"/> 回 true 就停掉音軌、直接停在最後一拍；
        /// <paramref name="abort"/> 回 true 就立刻收（面板被關、換圖）。
        /// 正常播完時尾音照 <see cref="CutsceneTimeline.TailGain"/> 再響最多 1 秒、末 200 ms 淡出後停（面板先關就跟著停）。
        /// </summary>
        /// <returns>false＝被 abort 中斷。</returns>
        public async UniTask<bool> PlayAsync(Func<bool> skip, Func<bool> abort)
        {
            if (frames == null || clip == null || route == null)
                return true;
            style.display = DisplayStyle.Flex;
            Fit();

            bool finished = false;
            try
            {
                int cur = 0;
                Show(cur);
                // 畫面時鐘的起點（unscaledTime 秒）。有音軌時兩邊都排在 lead 之後的同一刻
                double start = Time.unscaledTimeAsDouble;
                if (track != null)
                {
                    start += ScheduleLeadSeconds;
                    StartAudio(ScheduleLeadSeconds - AvSyncOffsetMs / 1000.0);
                }
                int last = route.BeatStartMs.Length - 1;
                while (true)
                {
                    await UniTask.Yield();
                    if (abort != null && abort())
                        return false;
                    if (skip != null && skip())
                    {
                        StopAudio();
                        Show(last);
                        CutsceneUnlockStore.MarkWatchedGlobal(clipName, route.Name);
                        finished = true;
                        return true;
                    }
                    SyncVolume();
                    double t = (Time.unscaledTimeAsDouble - start) * 1000.0;
                    double half = Mathf.Min(Time.unscaledDeltaTime, 1f / 15f) * 500.0;
                    if (CutsceneTimeline.Finished(cur, t, half, route.BeatStartMs, route.TotalMs))
                        break;
                    int next = CutsceneTimeline.Advance(cur, t, half, route.BeatStartMs);
                    if (next != cur)
                    {
                        cur = next;
                        Show(cur);
                    }
                }
                finished = abort == null || !abort();
                if (finished)
                {
                    CutsceneUnlockStore.MarkWatchedGlobal(clipName, route.Name);
                    if (source != null)
                        TailAsync(start + route.TotalMs / 1000.0).Forget();
                }
                return finished;
            }
            finally
            {
                // 中斷或例外：聲音不能留著
                if (!finished)
                    StopAudio();
            }
        }

        /// <summary>尾音保險：畫面結束（endTime，unscaledTime 秒）後照 TailGain 淡出，到 0 就停掉音源。</summary>
        async UniTaskVoid TailAsync(double endTime)
        {
            var mine = source;
            while (source != null && source == mine)
            {
                tailGain = CutsceneTimeline.TailGain((Time.unscaledTimeAsDouble - endTime) * 1000.0);
                if (tailGain <= 0f)
                {
                    StopAudio();
                    return;
                }
                SyncVolume();
                await UniTask.Yield();
            }
        }

        void StartAudio(double delaySeconds)
        {
            StopAudio();
            tailGain = 1f;
            var go = new GameObject($"[Cutscene {clipName}]");
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.clip = track;
            SyncVolume();
            source.PlayScheduled(AudioSettings.dspTime + Math.Max(0.0, delaySeconds));
        }

        /// <summary>音量照遊戲音效設定（GameAudio.ApplyVolume 寫進 AudioMgr 的那幾個值）。</summary>
        void SyncVolume()
        {
            if (source == null)
                return;
            var audio = AudioMgr.Instance;
            source.volume = audio.SfxVolume * tailGain;
            source.mute = audio.IsGlobalMuted || audio.IsSfxMuted;
        }

        /// <summary>停掉並銷毀音源（重複呼叫無害）。</summary>
        public void StopAudio()
        {
            if (source != null)
            {
                source.Stop();
                UnityEngine.Object.Destroy(source.gameObject);
            }
            source = null;
        }
    }

    /// <summary>
    /// 動畫鑑賞的全域看過紀錄（wiki plan_cutscene_db〈動畫鑑賞〉）：
    /// 存在 {persistentDataPath}/global/cutscene_watched.json，獨立於各存檔槽之外；
    /// 標題畫面還沒讀檔前也能讀寫，任一存檔槽看過都算解鎖，刪存檔槽不會清掉。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class CutsceneUnlockStore
    {
        sealed class SaveData
        {
            public Dictionary<string, List<string>> clips = new Dictionary<string, List<string>>();
        }

        static CutsceneUnlockStore global;
        readonly string filePath;
        readonly Dictionary<string, List<string>> clips = new Dictionary<string, List<string>>();

        public static string DefaultPath
        {
            get
            {
                string root = null;
#if UNITY_EDITOR
                root = SaveMgr.EditorRoot;   // 沒在 Play 時專案會導到暫存資料夾
#endif
                return System.IO.Path.Combine(root ?? Application.persistentDataPath, "global", "cutscene_watched.json");
            }
        }

        public static CutsceneUnlockStore Global => global ??= new CutsceneUnlockStore(DefaultPath);

        public CutsceneUnlockStore(string path = null)
        {
            filePath = path;
            Reload();
        }

        public void Reload()
        {
            clips.Clear();
            if (string.IsNullOrEmpty(filePath) || !System.IO.File.Exists(filePath))
                return;
            try { LoadFromJson(System.IO.File.ReadAllText(filePath)); }
            catch (Exception e) { Log.Warning($"[CutsceneUnlockStore] 讀取全域紀錄失敗：{e.Message}"); }
        }

        public void LoadFromJson(string json)
        {
            clips.Clear();
            if (string.IsNullOrEmpty(json))
                return;
            var data = JsonConvert.DeserializeObject<SaveData>(json);
            if (data?.clips == null)
                return;
            foreach (var kv in data.clips)
            {
                if (string.IsNullOrEmpty(kv.Key))
                    continue;
                var list = new List<string>();
                if (kv.Value != null)
                {
                    foreach (var r in kv.Value)
                    {
                        var rn = r ?? "";
                        if (!list.Contains(rn))
                            list.Add(rn);
                    }
                }
                clips[kv.Key] = list;
            }
        }

        public string ToJson() => JsonConvert.SerializeObject(new SaveData { clips = clips });

        public bool MarkWatched(string clipKey, string routeName = null)
        {
            if (string.IsNullOrEmpty(clipKey))
                return false;
            string route = routeName ?? "";
            if (!clips.TryGetValue(clipKey, out var list))
            {
                list = new List<string>();
                clips[clipKey] = list;
            }
            bool changed = list.Count == 0 || !list.Contains(route);
            if (!list.Contains(route))
                list.Add(route);
            if (changed)
                Save();
            return changed;
        }

        public bool IsClipUnlocked(string clipKey, bool isPromo)
            => !string.IsNullOrEmpty(clipKey) && (isPromo || clips.ContainsKey(clipKey));

        public bool IsRouteUnlocked(string clipKey, string routeName)
            => !string.IsNullOrEmpty(clipKey) && clips.TryGetValue(clipKey, out var list) && list.Contains(routeName ?? "");

        public int WatchedRouteCount(string clipKey)
        {
            if (string.IsNullOrEmpty(clipKey) || !clips.TryGetValue(clipKey, out var list))
                return 0;
            int n = 0;
            foreach (var r in list)
                if (!string.IsNullOrEmpty(r))
                    n++;
            return n;
        }

        void Save()
        {
            if (string.IsNullOrEmpty(filePath))
                return;
            try
            {
                string dir = System.IO.Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir))
                    System.IO.Directory.CreateDirectory(dir);
                string tmp = filePath + ".tmp";
                System.IO.File.WriteAllText(tmp, ToJson());
                if (System.IO.File.Exists(filePath))
                    System.IO.File.Replace(tmp, filePath, null);
                else
                    System.IO.File.Move(tmp, filePath);
            }
            catch (Exception e)
            {
                Log.Warning($"[CutsceneUnlockStore] 寫入全域紀錄失敗：{e.Message}");
            }
        }

        public static void MarkWatchedGlobal(string clipKey, string routeName = null)
        {
            try { Global.MarkWatched(clipKey, routeName); }
            catch (Exception e) { Log.Warning($"[CutsceneUnlockStore] 寫入失敗：{e.Message}"); }
        }

        public static bool IsUnlockedGlobal(string clipKey, bool isPromo) => Global.IsClipUnlocked(clipKey, isPromo);
        public static bool IsRouteUnlockedGlobal(string clipKey, string routeName) => Global.IsRouteUnlocked(clipKey, routeName);
        public static int WatchedRouteCountGlobal(string clipKey) => Global.WatchedRouteCount(clipKey);
    }
}
