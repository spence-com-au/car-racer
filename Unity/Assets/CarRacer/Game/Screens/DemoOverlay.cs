using CarRacer.Core.Audio;
using CarRacer.Core.Net;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using CarRacer.Game.Audio;
using CarRacer.Game.Driving;
using CarRacer.Game.Net;
using CarRacer.Game.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CarRacer.Game.Screens
{
    /// <summary>
    /// What the demo shows over the race (design doc §7.3): "Demo" and the race in the top-left corner, the car the
    /// camera is on with its place and lap in the top right, the 3-2-1-GO, each race's results, and a line saying that
    /// a tap anywhere goes back to the menu, which it does.
    /// </summary>
    public sealed class DemoOverlay : MonoBehaviour
    {
        private TrackScreen _screen;
        private DemoReel _reel;
        private UiRoot _layer;
        private Label _race;
        private VisualElement _dot;
        private Label _watching;
        private Label _status;
        private Label _countdown;
        private VisualElement _results;
        private RaceResultsMessage _shownResults;

        public void Initialise(TrackScreen screen, DemoReel reel)
        {
            _screen = screen;
            _reel = reel;
            _layer = UiRoot.Create(transform, "Demo", order: 10);
            _layer.Restyle += Build;
            Build();
        }

        private void Build()
        {
            _layer.Safe.Clear();
            _layer.Full.Clear();

            // Under everything else, the whole screen takes the tap that leaves.
            var leave = UiKit.Fill(new VisualElement { name = "leave" });
            leave.pickingMode = PickingMode.Position;
            leave.RegisterCallback<PointerDownEvent>(_ => Leave());
            _layer.Full.Add(leave);
            _layer.Full.Add(_layer.Safe);

            var title = UiKit.Text("Demo", 34, UiKit.Accent, bold: true);
            Place(title, top: 20f, left: true);
            _race = UiKit.Text(string.Empty, 22, Color.white);
            Place(_race, top: 68f, left: true);

            var watching = UiKit.Row();
            _dot = new VisualElement();
            _dot.style.width = _dot.style.height = 22f;
            _dot.pickingMode = PickingMode.Ignore;
            UiKit.Round(_dot, 5f);
            watching.Add(_dot);
            watching.Add(UiKit.Space(12f));
            _watching = UiKit.Text(string.Empty, 34, Color.white, bold: true);
            watching.Add(_watching);
            Place(watching, top: 20f, left: false);
            _status = UiKit.Text(string.Empty, 26, Color.white);
            _status.style.unityTextAlign = TextAnchor.UpperRight;
            Place(_status, top: 68f, left: false);

            _countdown = UiKit.Centred(UiKit.Text(string.Empty, 96, Color.white, bold: true));
            _countdown.style.position = Position.Absolute;
            _countdown.style.left = _countdown.style.right = 0f;
            _countdown.style.top = 200f;
            _countdown.style.height = 140f;
            _layer.Full.Add(_countdown);

            _results = UiKit.Row();
            _results.style.position = Position.Absolute;
            _results.style.top = 120f;
            _results.style.left = _results.style.right = 0f;
            _results.style.justifyContent = Justify.Center;
            _layer.Safe.Add(_results);
            _shownResults = null;

            var hint = UiKit.Centred(UiKit.Hint("Tap anywhere to go back to the menu"));
            hint.style.position = Position.Absolute;
            hint.style.left = hint.style.right = 0f;
            hint.style.bottom = 20f;
            _layer.Safe.Add(hint);
        }

        /// <summary>
        /// Puts <paramref name="element"/> in the top-left or top-right corner, <paramref name="top"/> pixels down.
        /// </summary>
        private void Place(VisualElement element, float top, bool left)
        {
            element.style.position = Position.Absolute;
            element.style.top = top;
            if (left)
            {
                element.style.left = 24f;
            }
            else
            {
                element.style.right = 24f;
            }

            _layer.Safe.Add(element);
        }

        private static void Leave()
        {
            GameAudio.Play(UiSound.Back);
            Bootstrap.ShowMainMenu();
        }

        private void Update()
        {
            var race = _screen.Session.Race;
            bool racing = race.Phase == RacePhase.Countdown || race.Phase == RacePhase.Racing;
            var settings = _screen.Session.Settings;
            Set(_race, race.Phase == RacePhase.Lobby ? string.Empty : EventText.SettingsSummary(settings));

            long msToGo = race.StartAtLocalMs - NetworkSession.NowMs;
            string countdown = EventText.Countdown(race.Phase, msToGo);
            _countdown.style.display = countdown != null ? DisplayStyle.Flex : DisplayStyle.None;
            Set(_countdown, countdown ?? string.Empty);

            var car = default(RosterEntry);
            bool watching = racing && TryFind(_reel.Watched, out car);
            _dot.style.display = watching ? DisplayStyle.Flex : DisplayStyle.None;
            if (watching)
            {
                _dot.style.backgroundColor = CarColours.ForIndex(car.ColourIndex);
                int laps = LapsCompleted(race, car.PlayerId);
                var (place, lap, _) = EventText.PhoneStatus(race, car.PlayerId, laps, -msToGo);
                Set(_watching, car.Name);
                Set(_status, place.Length > 0 ? $"{place}    {lap}" : lap);
            }
            else
            {
                Set(_watching, string.Empty);
                Set(_status, string.Empty);
            }

            ShowResults(race);
        }

        /// <summary>The laps <paramref name="playerId"/>'s car has done, as the latest standings say.</summary>
        private static int LapsCompleted(IRaceView race, byte playerId)
        {
            if (race.Standings != null)
            {
                foreach (var entry in race.Standings.Order)
                {
                    if (entry.PlayerId == playerId)
                    {
                        return entry.LapsCompleted;
                    }
                }
            }

            return 0;
        }

        /// <summary>The race's results while they are up, built once for each race.</summary>
        private void ShowResults(IRaceView race)
        {
            var results = race.Phase == RacePhase.Results ? race.Results : null;
            if (results == _shownResults)
            {
                return;
            }

            _shownResults = results;
            _results.Clear();
            if (results == null)
            {
                return;
            }

            var panel = UiKit.Panel(560f);
            panel.Add(UiKit.Heading("Results"));
            foreach (var result in results.Results)
            {
                var line = UiKit.Row();
                var dot = new VisualElement();
                dot.style.width = dot.style.height = 18f;
                dot.style.flexShrink = 0f;
                int colour = TryFind(result.PlayerId, out var car) ? car.ColourIndex : result.PlayerId;
                dot.style.backgroundColor = CarColours.ForIndex(colour);
                dot.pickingMode = PickingMode.Ignore;
                UiKit.Round(dot, 4f);
                line.Add(dot);
                line.Add(UiKit.Space(10f));
                var name = UiKit.Text($"{RaceFormat.Ordinal(result.Position)}  {result.Name}", 20, Color.white);
                name.style.flexGrow = 1f;
                line.Add(name);
                line.Add(UiKit.Text(EventText.ResultDetail(race.Mode, result), 20, Color.white));
                panel.Add(line);
            }

            _results.Add(panel);
        }

        private bool TryFind(byte playerId, out RosterEntry player)
        {
            foreach (var p in _screen.Session.Players)
            {
                if (p.PlayerId == playerId)
                {
                    player = p;
                    return true;
                }
            }

            player = default;
            return false;
        }

        private static void Set(Label label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }
    }
}
