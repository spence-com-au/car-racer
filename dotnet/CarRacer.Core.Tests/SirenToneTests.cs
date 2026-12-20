using System;
using System.Linq;
using CarRacer.Core.Audio;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SirenToneTests
    {
        private static readonly float[] Siren = SirenTone.Make();
        private static readonly int Note = Siren.Length / 2;

        [Fact]
        public void ItIsASecondLongAndPeaksAtTheSetLevel()
        {
            Assert.Equal(SirenTone.SampleRate, Siren.Length);
            Assert.Equal(SirenTone.Peak, Siren.Max(Math.Abs), 4);
        }

        [Fact]
        public void TheHighNoteComesFirstThenTheLowOne()
        {
            Assert.InRange(Pitch(Siren.Take(Note).ToArray()), SirenTone.High * 0.99f, SirenTone.High * 1.01f);
            Assert.InRange(Pitch(Siren.Skip(Note).ToArray()), SirenTone.Low * 0.99f, SirenTone.Low * 1.01f);
        }

        [Fact]
        public void NeitherTheChangeOfNoteNorTheWrapClicks()
        {
            float step = 0f;
            for (int i = 1; i < Siren.Length; i++)
            {
                if (i != Note)
                {
                    step = Math.Max(step, Math.Abs(Siren[i] - Siren[i - 1]));
                }
            }

            Assert.True(Math.Abs(Siren[Note] - Siren[Note - 1]) <= step, "the change of note");
            Assert.True(Math.Abs(Siren[0] - Siren[Siren.Length - 1]) <= step, "the wrap");
        }

        /// <summary>Upward zero crossings per second: the fundamental, as the odd harmonics add none.</summary>
        private static float Pitch(float[] samples)
        {
            int crossings = 0;
            for (int i = 1; i < samples.Length; i++)
            {
                if (samples[i - 1] < 0f && samples[i] >= 0f)
                {
                    crossings++;
                }
            }

            return crossings * (float)SirenTone.SampleRate / samples.Length;
        }
    }
}
