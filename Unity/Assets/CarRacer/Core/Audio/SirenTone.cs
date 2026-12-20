using System;

namespace CarRacer.Core.Audio
{
    /// <summary>
    /// Tag's siren on It's car (design doc §7.0), made in code as the menu ticks are: a hi-lo two-tone, half a second on
    /// each note, as a one-second loop. Each note's tones fit a whole number of cycles into its half second, so the loop
    /// never clicks where the notes change or where it wraps. Odd harmonics give it a horn's edge.
    /// </summary>
    public static class SirenTone
    {
        public const int SampleRate = 22050;
        public const float Peak = 0.5f;
        public const float High = 960f;
        public const float Low = 770f;
        public const float NoteSeconds = 0.5f;

        public static float[] Make()
        {
            int note = (int)Math.Round(NoteSeconds * SampleRate);
            var samples = new float[2 * note];
            float peak = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                double phase = 2.0 * Math.PI * (i < note ? High : Low) * (i % note) / SampleRate;
                samples[i] = (float)(Math.Sin(phase) + Math.Sin(3.0 * phase) / 3.0 + Math.Sin(5.0 * phase) / 5.0);
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }

            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= Peak / peak;
            }

            return samples;
        }
    }
}
