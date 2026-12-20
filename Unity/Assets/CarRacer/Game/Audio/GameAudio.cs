using System.Collections.Generic;
using CarRacer.Core.Audio;
using CarRacer.Game.Platform;
using UnityEngine;

namespace CarRacer.Game.Audio
{
    /// <summary>
    /// Sound effects (design doc §13): CC0 clips in <c>Resources/Audio</c> (<c>docs/credits.md</c>), played
    /// where they happen or, for this phone's own car, straight to the speaker; the engine's note
    /// and the menu ticks made in code (<see cref="EngineTone"/>, <see cref="UiTone"/>); and the
    /// sound-effects volume, remembered.
    /// </summary>
    public static class GameAudio
    {
        public const string VolumeKey = "effectsVolume";

        private static readonly Dictionary<Sfx, AudioClip> Clips = new Dictionary<Sfx, AudioClip>();
        private static readonly Dictionary<UiSound, AudioClip> UiClips = new Dictionary<UiSound, AudioClip>();
        private static AudioClip _engine;
        private static AudioSource _speaker;
        private static int? _volumeStep;

        public static int VolumeStep
        {
            get => SoundRules.ClampVolumeStep(Accessibility.Get(ref _volumeStep, VolumeKey, SoundRules.DefaultVolumeStep));
            private set => Accessibility.Set(ref _volumeStep, VolumeKey, value);
        }

        /// <summary>The sound-effects volume, 0 (off) to 1.</summary>
        public static float Volume => SoundRules.VolumeSteps[VolumeStep];

        /// <summary>For the menu button, e.g. "Sound: High".</summary>
        public static string Label => $"Sound: {SoundRules.VolumeName(VolumeStep)}";

        public static void CycleVolume() => VolumeStep = SoundRules.NextVolumeStep(VolumeStep);

        public static AudioClip Clip(Sfx sfx)
        {
            if (!Clips.TryGetValue(sfx, out var clip))
            {
                clip = Resources.Load<AudioClip>("Audio/" + sfx.FileName());
                Clips[sfx] = clip;
            }

            return clip;
        }

        /// <summary>The engine's looping note, made once.</summary>
        public static AudioClip EngineClip()
        {
            if (_engine == null)
            {
                float[] samples = EngineTone.Loop();
                _engine = AudioClip.Create("Engine", samples.Length, 1, EngineTone.SampleRate, false);
                _engine.SetData(samples, 0);
            }

            return _engine;
        }

        /// <summary>Plays a clip in the world at <paramref name="position"/>, quieter the further it is from the camera.</summary>
        public static void PlayAt(Sfx sfx, Vector3 position, float volume = 1f)
        {
            var clip = Clip(sfx);
            if (clip != null && Volume > 0f)
            {
                AudioSource.PlayClipAtPoint(clip, position, volume * Volume);
            }
        }

        /// <summary>Plays a clip straight to the speaker, for what happens to this phone's own car.</summary>
        public static void Play(Sfx sfx, float volume = 1f)
        {
            var clip = Clip(sfx);
            if (clip != null && Volume > 0f)
            {
                Speaker().PlayOneShot(clip, volume * Volume);
            }
        }

        /// <summary>Plays a menu control's tick, at the sound-effects volume.</summary>
        public static void Play(UiSound sound)
        {
            if (Volume > 0f)
            {
                Speaker().PlayOneShot(UiClip(sound), Volume);
            }
        }

        /// <summary>A menu tick's clip, made once.</summary>
        public static AudioClip UiClip(UiSound sound)
        {
            if (!UiClips.TryGetValue(sound, out var clip) || clip == null)
            {
                float[] samples = UiTone.Make(sound);
                clip = AudioClip.Create(sound.ToString(), samples.Length, 1, UiTone.SampleRate, false);
                clip.SetData(samples, 0);
                UiClips[sound] = clip;
            }

            return clip;
        }

        private static AudioSource Speaker()
        {
            if (_speaker == null)
            {
                var host = new GameObject("Speaker");
                Object.DontDestroyOnLoad(host);
                _speaker = host.AddComponent<AudioSource>();
                _speaker.playOnAwake = false;
                _speaker.spatialBlend = 0f;
            }

            return _speaker;
        }
    }
}
