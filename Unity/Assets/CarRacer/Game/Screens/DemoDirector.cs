using CarRacer.Core.Race;
using CarRacer.Core.Session;
using CarRacer.Core.Track;
using CarRacer.Game.Bots;
using CarRacer.Game.Net;
using UnityEngine;

namespace CarRacer.Game.Screens
{
    /// <summary>
    /// Runs the demo on the track screen (design doc §7.3): its <see cref="DemoReel"/> starts each race of bots (the
    /// first on a track picked at random) and the chase camera cuts to whichever car the reel watches. A
    /// <see cref="DemoOverlay"/> says what is going on.
    /// </summary>
    public sealed class DemoDirector : MonoBehaviour
    {
        private TrackScreen _screen;
        private BotCars _bots;

        public DemoReel Reel { get; private set; }

        public void Initialise(TrackScreen screen)
        {
            _screen = screen;
            _bots = GetComponent<BotCars>();
            var session = screen.Session;
            int firstTrack = Random.Range(0, TrackCatalog.Count);
            Reel = new DemoReel(session.HostSide, (HostRace)session.Race, () => NetworkSession.NowMs, firstTrack);
            gameObject.AddComponent<DemoOverlay>().Initialise(screen, Reel);
        }

        private void Update()
        {
            Reel.Tick();

            // Each race's bots get new cars, perhaps under the same ids, so the camera goes by the car. A car is built
            // on BotCars' next update after its bot joins the roster.
            var car = _bots.CarOf(Reel.Watched);
            if (car != null && _screen.CameraRig.Target != car)
            {
                _screen.CameraRig.Target = car;
                _screen.CameraRig.Snap();
            }
        }
    }
}
