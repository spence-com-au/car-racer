using System.Collections.Generic;
using CarRacer.Game.Arenas;
using CarRacer.Game.Driving;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Items
{
    /// <summary>
    /// The black scorches explosions leave on the ground (design doc §8): each lies on the ground under the blast,
    /// tilted with it on a hill or banking, darkens it in streaks flung out from the middle, and fades away after a
    /// while. A few at a time: a new one takes the oldest's place.
    /// </summary>
    public sealed class ScorchMarks
    {
        private const int Most = 12;
        private const float Seconds = 12f;
        private const float FadeSeconds = 4f;

        /// <summary>How far above the ground each lies, so the ground doesn't show through it.</summary>
        private const float Lift = 0.03f;

        /// <summary>How far below a blast the ground may be for it to leave a scorch.</summary>
        private const float Reach = 2.5f;

        /// <summary>The soot each darkens the ground towards, and how far at its darkest.</summary>
        private static readonly Color Soot = new Color(0.1f, 0.09f, 0.08f, 0.9f);

        private readonly Transform _parent;
        private readonly List<Mark> _marks = new List<Mark>();
        private int _oldest;

        public ScorchMarks(Transform parent)
        {
            _parent = parent;
        }

        /// <summary>
        /// Where the ground is under <paramref name="above"/>, and which way it faces; false if there is none near.
        /// </summary>
        public static bool FindGround(Vector3 above, out Vector3 ground, out Vector3 normal)
        {
            var ray = new Ray(above + Vector3.up * 0.5f, Vector3.down);
            var triggers = QueryTriggerInteraction.Ignore;
            if (Physics.Raycast(ray, out var hit, Reach + 0.5f, CarController.GroundLayers, triggers))
            {
                ground = hit.point;
                normal = hit.normal;
                return true;
            }

            ground = above;
            normal = Vector3.up;
            return false;
        }

        /// <summary>
        /// Scorches the ground under a blast at <paramref name="centre"/>, <paramref name="radius"/> metres each way.
        /// </summary>
        public void Leave(Vector3 centre, float radius)
        {
            if (!FindGround(centre, out var ground, out var normal))
            {
                return;
            }

            Mark mark;
            if (_marks.Count < Most)
            {
                mark = new Mark(_parent);
                _marks.Add(mark);
            }
            else
            {
                mark = _marks[_oldest];
                _oldest = (_oldest + 1) % Most;
            }

            var turn = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            mark.Lay(ground + normal * Lift, turn * Vector3.right * radius, turn * Vector3.forward * radius);
        }

        public void Tick(float deltaSeconds)
        {
            foreach (var mark in _marks)
            {
                mark.Age(deltaSeconds);
            }
        }

        /// <summary>One scorch: a square of the scorch texture, its corners' colour fading it out as it ages.</summary>
        private sealed class Mark
        {
            private readonly Mesh _mesh;
            private readonly MeshRenderer _renderer;
            private readonly Vector3[] _corners = new Vector3[4];
            private readonly Color[] _colours = new Color[4];
            private float _age = Seconds;

            public Mark(Transform parent)
            {
                var square = new GameObject("Scorch");
                square.transform.SetParent(parent, false);
                _mesh = new Mesh { name = "Scorch" };
                _mesh.MarkDynamic();
                _mesh.vertices = _corners;
                _mesh.colors = _colours;
                _mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
                _mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                square.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _renderer = square.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial = Surfaces.Scorch();
                _renderer.shadowCastingMode = ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
                _renderer.enabled = false;
            }

            /// <summary>
            /// Lays it at <paramref name="middle"/>, reaching <paramref name="across"/> and <paramref name="along"/>
            /// each way from it.
            /// </summary>
            public void Lay(Vector3 middle, Vector3 across, Vector3 along)
            {
                _corners[0] = middle - across - along;
                _corners[1] = middle + across - along;
                _corners[2] = middle + across + along;
                _corners[3] = middle - across + along;
                _mesh.vertices = _corners;
                _mesh.RecalculateBounds();
                _age = 0f;
                Show();
            }

            public void Age(float deltaSeconds)
            {
                if (_age < Seconds)
                {
                    _age += deltaSeconds;
                    Show();
                }
            }

            private void Show()
            {
                float left = Mathf.Clamp01((Seconds - _age) / FadeSeconds);
                var colour = Soot;
                colour.a *= left;
                for (int i = 0; i < _colours.Length; i++)
                {
                    _colours[i] = colour;
                }

                _mesh.colors = _colours;
                _renderer.enabled = left > 0f;
            }
        }
    }
}
