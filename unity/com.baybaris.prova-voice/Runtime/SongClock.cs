using System;
using UnityEngine;

namespace ProvaVoice
{
    /// <summary>Şarkıyı çalar ve o an kulağa gelen saniyeyi verir; oyunun tek saati budur.</summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class SongClock : MonoBehaviour
    {
        const double Ahead = 0.1;

        /// <summary>Ses düzeyi, 0 ile 1 arası. Karesi uygulanır, çünkü kulak sesi doğrusal duymaz.</summary>
        [Range(0, 1)] public float volume = 0.4f;

        /// <summary>Oyuncunun basışlarının sese göre gecikmesi, saniye; saat bu kadar geriden gelir.</summary>
        public double lag;

        AudioSource source;
        double startedAt, drift, delay, stoppedAt;

        public bool Playing { get; private set; }

        /// <summary>O an kulağa gelen saniye; şarkı durmuşsa durduğu yer.</summary>
        public double Now => Playing ? At(Time.realtimeSinceStartupAsDouble) : stoppedAt;

        void Awake()
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            AudioSettings.OnAudioConfigurationChanged += Measure;
            Measure(false);
        }

        void OnDestroy() => AudioSettings.OnAudioConfigurationChanged -= Measure;

        /// <summary>Şarkıyı verilen saniyesinden başlatır; eksi saniye, şarkıdan önce o kadar sessizlik demektir.</summary>
        public void Play(AudioClip clip, double from = 0)
        {
            source.Stop();
            source.clip = clip;
            var place = from + lag;
            var start = AudioSettings.dspTime + Ahead + Math.Max(0, -place);
            source.timeSamples = Math.Min(clip.samples - 1, (int)(Math.Max(0, place) * clip.frequency));
            source.volume = volume * volume;
            source.PlayScheduled(start);
            startedAt = start - Math.Max(0, place);
            Playing = true;
        }

        /// <summary>Şarkıyı olduğu yerde durdurur.</summary>
        public void Pause()
        {
            if (!Playing) return;
            stoppedAt = Now;
            source.Stop();
            Playing = false;
        }

        /// <summary>Durduğu yerden sürdürür.</summary>
        public void Resume()
        {
            if (!Playing && source.clip != null) Play(source.clip, stoppedAt);
        }

        /// <summary>Verilen gerçek zamanda (Time.realtimeSinceStartupAsDouble) kulağa gelen saniye; tuş basışları bununla çevrilir.</summary>
        public double At(double realtime) => realtime + drift - delay - startedAt - lag;

        /// <summary>Şarkının verilen saniyesinin ses saatindeki yeri; şarkıyla aynı anda duyulacak ses PlayScheduled ile buna kurulur.</summary>
        public double ScheduleOf(double seconds) => startedAt + seconds;

        void Measure(bool deviceChanged)
        {
            AudioSettings.GetDSPBufferSize(out var length, out var count);
            delay = (count - 0.5) * length / AudioSettings.outputSampleRate;
            drift = AudioSettings.dspTime - Time.realtimeSinceStartupAsDouble;
        }

        void Update()
        {
            // Ses saati tampon tampon ilerler; oyun saati aradaki farkın ortalamasını izler.
            var gap = AudioSettings.dspTime - Time.realtimeSinceStartupAsDouble;
            drift = Math.Abs(gap - drift) > 0.1 ? gap : drift + (gap - drift) * (1 - Math.Exp(-Time.unscaledDeltaTime * 2));
            source.volume = volume * volume;
            if (Playing && Now > source.clip.length) Pause();
        }
    }
}
