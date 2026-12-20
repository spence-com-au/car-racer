using System.Collections.Generic;
using CarRacer.Core.Audio;
using CarRacer.Core.Track;
using CarRacer.Game.Audio;
using UnityEngine;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// Every track's gorillas (design doc §13), built once from primitives and put out only on the current track while
    /// an event's rules have them. Each swings its hammer on the host's clock, lights up the patch of road it is about
    /// to hit, and thumps when it lands. Who gets squashed is each car's own business (<c>FaceGorillas</c>); this only
    /// draws the gorillas, so nothing here collides.
    /// </summary>
    public sealed class GorillasView : MonoBehaviour
    {
        /// <summary>
        /// The hammer held up, past straight up so it is drawn back over the gorilla's head, in degrees of pitch.
        /// </summary>
        private const float RaisedPitch = -110f;

        private const float HeadRadius = 0.8f;
        private const float HeadLength = 2.4f;
        private const float WarningPulsesPerSecond = 3f;

        /// <summary>How far a lake gorilla's rock stands out of the water.</summary>
        private const float RockAboveWater = 0.6f;

        private static readonly Color FurColour = new Color(0.22f, 0.2f, 0.21f);
        private static readonly Color FaceColour = new Color(0.52f, 0.41f, 0.34f);
        private static readonly Color HandleColour = new Color(0.45f, 0.3f, 0.18f);
        private static readonly Color HammerColour = new Color(0.42f, 0.44f, 0.5f);
        private static readonly Color WarningColour = new Color(1f, 0.25f, 0.15f);
        private static readonly Color RockColour = new Color(0.36f, 0.33f, 0.31f);

        private readonly List<GameObject> _tracks = new List<GameObject>();
        private readonly List<List<Rig>> _rigs = new List<List<Rig>>();
        private int _shown = -1;
        private long? _lastMs;

        /// <summary>The track whose gorillas are out, or -1 for none.</summary>
        public int Shown => _shown;

        public static GorillasView Build(Transform parent)
        {
            var view = new GameObject("Gorillas").AddComponent<GorillasView>();
            view.transform.SetParent(parent, false);
            foreach (var layout in TrackCatalog.Layouts)
            {
                var root = new GameObject(layout.Definition.DisplayName);
                root.transform.SetParent(view.transform, false);
                root.SetActive(false);
                var rigs = new List<Rig>();
                foreach (var gorilla in layout.Gorillas.All)
                {
                    rigs.Add(BuildRig(root.transform, gorilla, layout.Definition.Setting));
                }

                view._tracks.Add(root);
                view._rigs.Add(rigs);
            }

            return view;
        }

        /// <summary>
        /// Puts out track <paramref name="track"/>'s gorillas and takes in every other's; -1 takes them all in.
        /// </summary>
        public void Show(int track)
        {
            if (track == _shown)
            {
                return;
            }

            for (int i = 0; i < _tracks.Count; i++)
            {
                _tracks[i].SetActive(i == track);
            }

            _shown = track;
        }

        /// <summary>
        /// Moves the shown gorillas' hammers to where they are with the host's clock at <paramref name="hostMs"/>,
        /// thumping for each that has landed since the last call.
        /// </summary>
        public void Pose(long hostMs)
        {
            long? before = _lastMs;
            _lastMs = hostMs;
            if (_shown < 0)
            {
                return;
            }

            foreach (var rig in _rigs[_shown])
            {
                long swing = Gorillas.SwingMs(rig.Gorilla, hostMs);
                float pitch = Mathf.Lerp(rig.DownPitch, RaisedPitch, Gorillas.Lift(swing));
                rig.Hammer.localRotation = Quaternion.Euler(pitch, 0f, 0f);

                bool warning = Gorillas.Warning(swing);
                rig.Warning.gameObject.SetActive(warning);
                if (warning)
                {
                    float pulse = 0.85f + 0.15f * Mathf.Sin(swing / 1000f * WarningPulsesPerSecond * 2f * Mathf.PI);
                    float diameter = rig.WarningDiameter * pulse;
                    rig.Warning.localScale = new Vector3(diameter, 0.02f, diameter);
                }

                if (before.HasValue && Gorillas.Landed(rig.Gorilla, before.Value, hostMs))
                {
                    GameAudio.PlayAt(Sfx.CrunchHeavy, rig.Gorilla.Strike.ToUnity(), 0.9f);
                }
            }
        }

        /// <summary>
        /// A gorilla standing at <see cref="Gorilla.Stand"/> facing the road, on an asteroid in space where there is no
        /// ground or on a rock out of the lake, its hammer swinging from its shoulders so that, pitched down, the
        /// hammer's head rests on <see cref="Gorilla.Strike"/>; and the warning disc there.
        /// </summary>
        private static Rig BuildRig(Transform parent, Gorilla gorilla, TrackSetting setting)
        {
            var fur = SimpleMaterials.Get(FurColour);
            var face = SimpleMaterials.Get(FaceColour);
            var body = new GameObject("Gorilla").transform;
            body.SetParent(parent, false);
            var facing = Quaternion.LookRotation(gorilla.Facing.ToUnity());
            float perch = setting == TrackSetting.Water ? RockAboveWater : 0f;
            body.SetLocalPositionAndRotation(gorilla.Stand.ToUnity() + Vector3.up * perch, facing);

            // Legs, then the body and its chest, then the head and its face.
            void Ball(PrimitiveType shape, float x, float y, float z, Vector3 size, Material material) =>
                SimpleMaterials.Part(shape, body, new Vector3(x, y, z), size, material);

            Ball(PrimitiveType.Capsule, -0.55f, 0.6f, 0f, new Vector3(0.7f, 0.65f, 0.7f), fur);
            Ball(PrimitiveType.Capsule, 0.55f, 0.6f, 0f, new Vector3(0.7f, 0.65f, 0.7f), fur);
            Ball(PrimitiveType.Sphere, 0f, 2f, 0f, new Vector3(2.3f, 2.4f, 1.7f), fur);
            Ball(PrimitiveType.Sphere, 0f, 2.1f, 0.55f, new Vector3(1.3f, 1.4f, 0.8f), face);
            Ball(PrimitiveType.Sphere, 0f, 3.55f, 0.15f, new Vector3(1.1f, 1.05f, 1.05f), fur);
            Ball(PrimitiveType.Sphere, 0f, 3.45f, 0.55f, new Vector3(0.75f, 0.55f, 0.4f), face);
            if (setting != TrackSetting.Earth)
            {
                var rock = SimpleMaterials.Get(RockColour);
                Ball(PrimitiveType.Sphere, 0f, -1.1f, -0.4f, new Vector3(3.2f, 2.2f, 3.2f), rock);
            }

            // The hammer swings about the shoulders. Modelled pointing along +z, so its pitch down to the strike point
            // is the angle below the flat from the shoulders to where the head's middle sits on the road.
            var shoulders = new Vector3(0f, Gorillas.ShoulderHeight, 0.3f);
            var strike = body.InverseTransformPoint(gorilla.Strike.ToUnity() + Vector3.up * HeadRadius);
            var reach = strike - shoulders;
            float length = new Vector2(reach.z, reach.y).magnitude;
            var hammer = new GameObject("Hammer").transform;
            hammer.SetParent(body, false);
            hammer.localPosition = shoulders;
            foreach (float side in new[] { -1f, 1f })
            {
                // Arms from each shoulder in to the handle.
                var shoulder = new Vector3(side * 0.6f, 0f, 0.9f);
                var armSize = new Vector3(0.5f, 1f, 0.5f);
                var arm = SimpleMaterials.Part(PrimitiveType.Capsule, hammer, shoulder, armSize, fur);
                arm.localRotation = Quaternion.Euler(90f, -side * 25f, 0f);
            }

            var handle = SimpleMaterials.Part(
                PrimitiveType.Cylinder,
                hammer,
                new Vector3(0f, 0f, (length + 0.6f) / 2f),
                new Vector3(0.3f, (length - 0.6f) / 2f, 0.3f),
                SimpleMaterials.Get(HandleColour));
            handle.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var head = SimpleMaterials.Part(
                PrimitiveType.Cylinder,
                hammer,
                new Vector3(0f, 0f, length),
                new Vector3(2f * HeadRadius, HeadLength / 2f, 2f * HeadRadius),
                SimpleMaterials.Get(HammerColour));
            head.localRotation = Quaternion.Euler(0f, 0f, 90f);

            var glow = SimpleMaterials.Get(WarningColour);
            var warning = SimpleMaterials.Part(PrimitiveType.Cylinder, parent, Vector3.zero, Vector3.one, glow);
            warning.name = "Hammer warning";
            var onRoad = (gorilla.Strike + gorilla.Up * 0.06f).ToUnity();
            warning.SetLocalPositionAndRotation(onRoad, Quaternion.FromToRotation(Vector3.up, gorilla.Up.ToUnity()));
            warning.gameObject.SetActive(false);

            return new Rig
            {
                Gorilla = gorilla,
                Hammer = hammer,
                DownPitch = Mathf.Atan2(-reach.y, reach.z) * Mathf.Rad2Deg,
                Warning = warning,
                WarningDiameter = 2f * Gorillas.StrikeRadius,
            };
        }

        private sealed class Rig
        {
            public Gorilla Gorilla;
            public Transform Hammer;
            public float DownPitch;
            public Transform Warning;
            public float WarningDiameter;
        }
    }
}
