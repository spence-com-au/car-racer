using System.Collections.Generic;
using CarRacer.Core.Track;
using UnityEngine;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// Every track's ramps and boost pads (design doc §13), built once and put out only on the current track while an
    /// event's rules have them: the ramps as one solid mesh, the pads as a strip with chevrons (for show; the car's own
    /// <c>RideBoostPads</c> finds them), and invisible fences over the walls where cars land from a ramp.
    /// </summary>
    public sealed class RampsAndBoostsView : MonoBehaviour
    {
        private const float FenceThickness = 0.3f;

        private static readonly Color RampColour = new Color(1f, 0.62f, 0.12f);
        private static readonly Color StripColour = new Color(0.1f, 0.22f, 0.55f);
        private static readonly Color ChevronColour = new Color(0.3f, 0.95f, 1f);

        private readonly List<GameObject> _tracks = new List<GameObject>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private int _shown = -1;

        /// <summary>The track whose ramps and pads are out, or -1 for none.</summary>
        public int Shown => _shown;

        public static RampsAndBoostsView Build(Transform parent)
        {
            var view = new GameObject("Ramps and boosts").AddComponent<RampsAndBoostsView>();
            view.transform.SetParent(parent, false);
            foreach (var layout in TrackCatalog.Layouts)
            {
                view._tracks.Add(view.BuildTrack(layout));
            }

            return view;
        }

        /// <summary>
        /// Puts out track <paramref name="track"/>'s ramps and pads and takes in every other's; -1 takes them all in.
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

        private GameObject BuildTrack(TrackLayout layout)
        {
            var extras = layout.RampsAndBoosts;
            var root = new GameObject(layout.Definition.DisplayName);
            root.transform.SetParent(transform, false);
            root.SetActive(false);
            if (extras.Ramps.Count > 0)
            {
                var ramps = RampsAndBoostsMeshBuilder.Ramps(extras.Ramps);
                AddMesh(root.transform, "Ramps", ramps, RampColour, solid: true);
            }

            if (extras.Pads.Count > 0)
            {
                var (strip, chevrons) = RampsAndBoostsMeshBuilder.Pads(extras.Pads);
                AddMesh(root.transform, "Boost pads", strip, StripColour, solid: false);
                AddMesh(root.transform, "Boost pad chevrons", chevrons, ChevronColour, solid: false);
            }

            foreach (var fence in extras.Fences)
            {
                AddFence(root.transform, fence);
            }

            return root;
        }

        private void AddMesh(Transform parent, string name, MeshData data, Color colour, bool solid)
        {
            var mesh = data.ToUnityMesh(name);
            _meshes.Add(mesh);
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = SimpleMaterials.Get(colour);
            if (solid)
            {
                part.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }

        /// <summary>
        /// A wall-thick box standing upright on the wall from <see cref="CatchFence.Start"/> to its end, with nothing
        /// drawn.
        /// </summary>
        private static void AddFence(Transform parent, CatchFence fence)
        {
            var start = fence.Start.ToUnity();
            var end = fence.End.ToUnity();
            var along = end - start;
            along.y = 0f;
            var part = new GameObject("Catch fence");
            part.transform.SetParent(parent, false);
            var middle = (start + end) / 2f + Vector3.up * (RampsAndBoosts.FenceHeight / 2f);
            part.transform.SetLocalPositionAndRotation(middle, Quaternion.LookRotation(along));
            var size = new Vector3(FenceThickness, RampsAndBoosts.FenceHeight, along.magnitude + FenceThickness);
            part.AddComponent<BoxCollider>().size = size;
        }

        private void OnDestroy()
        {
            foreach (var mesh in _meshes)
            {
                Destroy(mesh);
            }
        }
    }
}
