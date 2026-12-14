using System;
using System.Collections;
using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace KaohsiungSim.Audio
{
    /// <summary>
    /// 語音播報：下一站/到站/終點。真人錄音優先（使用者提供高雄捷運廣播，
    /// 切出 44 段紅線北上片段，見 Docs/AUDIO_MAPPING.md），字幕常駐同步。
    /// 片段置於 Resources/Audio/*.mp3 非同步載入並快取（不上公開 GitHub）；
    /// 缺段（R3、R10/R11 到站、R15 下一站）只顯示字幕，不用合成語音冒充。
    /// 南下無錄音，拼用同站北上片段（站名相同，轉乘敘述可能不符，誠實標註）。
    /// 公車 83 無真人錄音，僅字幕。
    /// </summary>
    public class AnnouncementPlayer : MonoBehaviour
    {
        public event Action<string> Subtitle;

        readonly Dictionary<string, AudioClip> clips =
            new Dictionary<string, AudioClip>();
        readonly HashSet<string> loading = new HashSet<string>();
        readonly HashSet<string> missing = new HashSet<string>();
        AudioSource source;

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.volume = 1f;
        }

        public void RegisterClip(string key, AudioClip clip)
        {
            if (!string.IsNullOrEmpty(key) && clip != null) clips[key] = clip;
        }

        public void Announce(string clipKey, string subtitleText)
        {
            if (Subtitle != null) Subtitle(subtitleText);
            if (string.IsNullOrEmpty(clipKey)) return;
            AudioClip clip;
            if (clips.TryGetValue(clipKey, out clip) && clip != null)
            {
                Play(clip);
                return;
            }
            if (missing.Contains(clipKey) || loading.Contains(clipKey)) return;
            loading.Add(clipKey);
            StartCoroutine(LoadClip(clipKey, true));
        }

        void Play(AudioClip clip)
        {
            if (source == null || clip == null) return;
            source.Stop();
            source.clip = clip;
            source.Play();
            Debug.Log("[Audio] 播放廣播 " + clip.name
                      + " " + clip.length.ToString("0.0") + "s");
        }

        IEnumerator LoadClip(string clipKey, bool playWhenLoaded)
        {
            // v41 增量更新：已下載音檔包優先，缺失 fallback 內建 Resources
            string downloaded = DataPackPaths.ResolveDownloaded(
                "Audio/" + clipKey + ".mp3");
            if (downloaded != null)
            {
                using (var web = UnityWebRequestMultimedia.GetAudioClip(
                           "file://" + downloaded, AudioType.MPEG))
                {
                    yield return web.SendWebRequest();
                    loading.Remove(clipKey);
                    AudioClip dlClip = web.result == UnityWebRequest.Result.Success
                        ? DownloadHandlerAudioClip.GetContent(web) : null;
                    if (dlClip != null)
                    {
                        dlClip.name = clipKey;
                        clips[clipKey] = dlClip;
                        if (playWhenLoaded) Play(dlClip);
                        yield break;
                    }
                    Debug.Log("[Audio] 資料包片段載入失敗 " + clipKey
                              + ": " + web.error + "，改用內建");
                    loading.Add(clipKey);
                }
            }
            ResourceRequest req = Resources.LoadAsync<AudioClip>("Audio/" + clipKey);
            yield return req;
            loading.Remove(clipKey);
            AudioClip clip = req.asset as AudioClip;
            if (clip != null)
            {
                clips[clipKey] = clip;
                if (playWhenLoaded) Play(clip);
                yield break;
            }
            missing.Add(clipKey);
            Debug.Log("[Audio] 無廣播片段 " + clipKey + "（僅字幕）");
        }

        public void Preload(string clipKey)
        {
            if (string.IsNullOrEmpty(clipKey) || clips.ContainsKey(clipKey)
                || loading.Contains(clipKey) || missing.Contains(clipKey)) return;
            loading.Add(clipKey);
            StartCoroutine(LoadClip(clipKey, false));
        }

        static string ClipKeyFor(string stationCode, bool arriving)
        {
            if (string.IsNullOrEmpty(stationCode)) return null;
            string code = stationCode.ToLowerInvariant();
            if (code == "rk1")
                return arriving ? "rk1_arrive_terminal" : "rk1_next_terminal";
            if (code == "r3") return null;
            if (arriving && (code == "r10" || code == "r11")) return null;
            if (!arriving && code == "r15") return null;
            // 片段檔名個位數補零：r04_next、r4a_next、r22a_next
            if (code.Length == 2) code = "r0" + code.Substring(1);
            return code + (arriving ? "_arrive" : "_next");
        }

        public void AnnounceMetroNext(string stationCode, string name)
        {
            Announce(ClipKeyFor(stationCode, false), "下一站：" + name);
        }

        public void AnnounceMetroArriving(string stationCode, string name)
        {
            Announce(ClipKeyFor(stationCode, true),
                "到站：" + name + "，請注意月台間隙");
        }

        public void AnnounceMetroTerminus(string stationCode, string name)
        {
            Announce(ClipKeyFor(stationCode, true),
                "終點站：" + name + "，請全部下車");
        }

        public void PreloadMetro(string stationCode)
        {
            Preload(ClipKeyFor(stationCode, false));
            Preload(ClipKeyFor(stationCode, true));
        }

        public void AnnounceNextStop(string name)
        {
            Announce(null, "下一站：" + name);
        }

        public void AnnounceArriving(string name)
        {
            Announce(null, "到站：" + name + "，請由後門下車");
        }

        public void AnnounceTerminus(string name)
        {
            Announce(null, "終點站：" + name + "，請全部下車");
        }
    }
}
