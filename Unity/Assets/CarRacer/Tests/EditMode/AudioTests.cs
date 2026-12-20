using System;
using System.IO;
using System.Linq;
using System.Text;
using CarRacer.Core.Audio;
using CarRacer.Game.Audio;
using NUnit.Framework;
using UnityEngine;

namespace CarRacer.Tests
{
    /// <summary>The sound effects import as audio, and every clip the game asks for is there.</summary>
    public class AudioTests
    {
        private static readonly Sfx[] AllClips = (Sfx[])Enum.GetValues(typeof(Sfx));

        private static string AudioFolder => Path.Combine(Application.dataPath, "CarRacer/Resources/Audio");

        [Test]
        public void EveryClipLoads()
        {
            foreach (var sfx in AllClips)
            {
                var clip = GameAudio.Clip(sfx);
                Assert.IsNotNull(clip, sfx.ToString());
                Assert.Greater(clip.length, 0f, sfx.ToString());
            }
        }

        [Test]
        public void EveryFileInTheFolderIsAKnownClip()
        {
            var files = Directory.GetFiles(AudioFolder)
                .Where(path => Path.GetExtension(path) != ".meta")
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(n => n);
            CollectionAssert.AreEqual(AllClips.Select(sfx => sfx.FileName()).OrderBy(n => n), files);
        }

        [Test]
        public void EveryTuneLoadsAndStreams()
        {
            foreach (string name in MusicChoice.All)
            {
                var clip = MusicPlayer.Clip(name);
                Assert.IsNotNull(clip, name);
                Assert.AreEqual(AudioClipLoadType.Streaming, clip.loadType, name);
                Assert.Greater(clip.length, 20f, name);
            }

            var files = Directory.GetFiles(Path.Combine(Application.dataPath, "CarRacer/Resources/Music"), "*.ogg")
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(n => n);
            CollectionAssert.AreEqual(MusicChoice.All.OrderBy(n => n), files);
        }

        /// <summary>
        /// The engine loop is crossfaded to wrap from its last sample straight back into its first, so the import must
        /// keep exactly the file's samples: one more or fewer would click every time it wraps.
        /// </summary>
        [Test]
        public void TheEngineLoopKeepsEverySample()
        {
            var clip = GameAudio.Clip(Sfx.Engine);
            Assert.AreEqual(1, clip.channels);
            Assert.AreEqual(WavSamples(Path.Combine(AudioFolder, "engine.wav")), clip.samples);
        }

        [Test]
        public void EveryMenuTickIsMadeInCode()
        {
            foreach (UiSound sound in System.Enum.GetValues(typeof(UiSound)))
            {
                var clip = GameAudio.UiClip(sound);
                Assert.AreEqual(1, clip.channels, sound.ToString());
                Assert.AreEqual(UiTone.Make(sound).Length, clip.samples, sound.ToString());
            }
        }

        /// <summary>The number of samples in a 16-bit mono WAV file: its <c>data</c> chunk's size over two bytes.</summary>
        private static int WavSamples(string path)
        {
            byte[] wav = File.ReadAllBytes(path);
            for (int at = 12; at + 8 <= wav.Length;)
            {
                int size = BitConverter.ToInt32(wav, at + 4);
                if (Encoding.ASCII.GetString(wav, at, 4) == "data")
                {
                    return size / 2;
                }

                // Chunks are padded to an even length.
                at += 8 + size + (size & 1);
            }

            throw new InvalidDataException(path + " has no data chunk");
        }
    }
}
