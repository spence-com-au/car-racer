using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using CarRacer.Game;
using CarRacer.Game.Bots;
using CarRacer.Game.Menu;
using CarRacer.Game.Net;
using CarRacer.Game.Screens;
using CarRacer.Game.Ui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CarRacer.Tests
{
    /// <summary>
    /// The demo (design doc §7.3) on the real track screen: bots race offline with the camera on one of them, and a
    /// tap goes back to the menu. Which race comes next and which car is watched is tested by `dotnet test`.
    /// </summary>
    public class DemoTests
    {
        private readonly Dictionary<string, int> _settings = new Dictionary<string, int>();

        [SetUp]
        public void SetUp()
        {
            _settings.Clear();
            foreach (string key in HostLobby.SettingKeys)
            {
                _settings[key] = PlayerPrefs.GetInt(key, int.MinValue);
            }
        }

        [UnityTearDown]
        public IEnumerator DestroyTheScreens()
        {
            foreach (var screen in Object.FindObjectsByType<TrackScreen>(FindObjectsSortMode.None))
            {
                Object.Destroy(screen.gameObject);
            }

            foreach (var menu in Object.FindObjectsByType<MainMenu>(FindObjectsSortMode.None))
            {
                Object.Destroy(menu.gameObject);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator BotsRaceOfflineWithTheCameraOnOneAndNobodyDriving()
        {
            var screen = TrackScreen.CreateDemo();
            yield return WaitUntil(() => screen.CameraRig.Target != null, 2f);

            var session = screen.Session;
            Assert.IsTrue(session.IsDemo);
            Assert.IsFalse(session.TryGetLocalPlayerId(out _), "the demo has no player of its own");
            Assert.IsNull(screen.Car, "nobody drives in the demo");
            Assert.IsNull(screen.PlayerInput, "the demo has no controls");
            Assert.IsNull(screen.GetComponent<RaceHud>());
            Assert.IsNull(screen.GetComponent<SessionOverlay>(), "the demo has no lobby");
            Assert.IsNotNull(screen.GetComponent<DemoOverlay>());

            var race = (HostRace)session.Race;
            Assert.AreEqual(RacePhase.Countdown, race.Phase);
            Assert.AreEqual(GameMode.Race, race.Mode);
            Assert.AreEqual(race.TrackIndex, screen.TrackIndex, "the screen moves to the demo's track");
            Assert.AreEqual(LobbyRoster.MaxPlayers, session.Players.Count);
            Assert.IsTrue(session.Players.All(p => p.IsBot), "every car is a bot");

            var bots = screen.GetComponent<BotCars>();
            var reel = screen.GetComponent<DemoDirector>().Reel;
            Assert.AreEqual(race.GridOrder[0], reel.Watched, "the camera starts on the pole sitter");
            var watched = bots.CarOf(reel.Watched);
            Assert.AreSame(watched, screen.CameraRig.Target, "the camera is on the car the demo watches");

            yield return new WaitForSeconds((HostRace.StartLeadMs + HostRace.CountdownMs) / 1000f + 3f);
            Assert.AreEqual(RacePhase.Racing, race.Phase);
            foreach (var player in session.Players)
            {
                int passed = race.Tracker.Get(player.PlayerId).CheckpointsPassed;
                Assert.GreaterOrEqual(passed, 1, "the bots drive off the grid");
            }

            foreach (string key in HostLobby.SettingKeys)
            {
                int now = PlayerPrefs.GetInt(key, int.MinValue);
                Assert.AreEqual(_settings[key], now, $"the demo leaves the saved lobby settings alone ({key})");
            }
        }

        [UnityTest]
        public IEnumerator ATapAnywhereGoesBackToTheMenu()
        {
            Bootstrap.ShowDemo();
            yield return null;
            var screen = Object.FindAnyObjectByType<TrackScreen>();
            Assert.IsNotNull(screen);

            // A tap on the race's results, which are a panel of their own over the backdrop, leaves too.
            var layer = screen.transform.Find("Demo").GetComponent<UiRoot>();
            Assert.AreEqual(PickingMode.Position, layer.Full.Q("backdrop").pickingMode, "the whole screen takes a tap");
            var panel = UiKit.Panel();
            layer.Safe.Add(panel);
            using (var tap = PointerDownEvent.GetPooled())
            {
                tap.target = panel;
                panel.SendEvent(tap);
            }

            yield return null;
            Assert.IsTrue(screen == null, "leaving takes the demo down");
            Assert.IsNotNull(Object.FindAnyObjectByType<MainMenu>(), "and goes back to the menu");
        }

        private static IEnumerator WaitUntil(System.Func<bool> condition, float seconds)
        {
            float giveUp = Time.time + seconds;
            while (!condition() && Time.time < giveUp)
            {
                yield return null;
            }
        }
    }
}
