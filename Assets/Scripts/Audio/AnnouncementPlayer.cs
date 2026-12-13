using System;
using System.Collections.Generic;
using UnityEngine;

namespace KaohsiungSim.Audio
{
    /// <summary>
    /// 語音播報：下一站/到站/終點/車門。真人錄音優先（使用者規格，錄音檔待提供），
    /// 目前以字幕常駐呈現；錄音檔到位後以 RegisterClip 掛入即自動播放，不改呼叫端。
    /// 不使用合成語音冒充真人錄音。
    /// </summary>
    public class AnnouncementPlayer : MonoBehaviour
    {
        /// <summary>字幕回呼（App 接到 HUD）。</summary>
        public event Action<string> Subtitle;

        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        AudioSource source;

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
        }

        public void RegisterClip(string key, AudioClip clip)
        {
            if (!string.IsNullOrEmpty(key) && clip != null) clips[key] = clip;
        }

        public void Announce(string clipKey, string subtitleText)
        {
            if (Subtitle != null) Subtitle(subtitleText);
            AudioClip clip;
            if (clipKey != null && clips.TryGetValue(clipKey, out clip) && source != null)
            {
                source.clip = clip;
                source.Play();
            }
        }

        public void AnnounceNextStop(string name)
        {
            Announce("next_" + name, "下一站：" + name);
        }

        public void AnnounceArriving(string name)
        {
            Announce("arrive_" + name, "到站：" + name + "，請由後門下車");
        }

        public void AnnounceTerminus(string name)
        {
            Announce("terminus_" + name, "終點站：" + name + "，請全部下車");
        }
    }
}
