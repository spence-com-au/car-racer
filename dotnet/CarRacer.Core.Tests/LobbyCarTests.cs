using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Art;
using CarRacer.Core.Net;
using CarRacer.Core.Session;
using Xunit;

namespace CarRacer.Core.Tests
{
    /// <summary>Changing car in the lobby (design doc §11).</summary>
    public class LobbyCarTests
    {
        private const ushort Version = 17;

        [Fact]
        public void APlayerCanChangeBodyAndToAFreeColour()
        {
            var roster = new LobbyRoster();
            var host = roster.Add("Host", isHost: true, new CarChoice(0, 0));
            var alice = roster.Add("Alice", car: new CarChoice(1, 1));

            Assert.True(roster.ChangeCar(alice.PlayerId, new CarChoice(4, 5)));
            Assert.Equal(4, alice.BodyIndex);
            Assert.Equal(5, alice.ColourIndex);
            Assert.False(roster.ChangeCar(alice.PlayerId, new CarChoice(4, 5)));
            Assert.True(roster.ChangeCar(host.PlayerId, new CarChoice(2, 0)));
            Assert.Equal(2, host.BodyIndex);
        }

        [Fact]
        public void SomeoneElsesColourIsNotTakenButTheBodyStillChanges()
        {
            var roster = new LobbyRoster();
            roster.Add("Host", isHost: true, new CarChoice(0, 0));
            var alice = roster.Add("Alice", car: new CarChoice(1, 1));

            Assert.True(roster.ChangeCar(alice.PlayerId, new CarChoice(3, 0)));
            Assert.Equal(3, alice.BodyIndex);
            Assert.Equal(1, alice.ColourIndex);
            Assert.False(roster.ChangeCar(alice.PlayerId, new CarChoice(3, 0)));
        }

        [Fact]
        public void StrayIndicesWrapAndBotsKeepTheirCars()
        {
            var roster = new LobbyRoster();
            var host = roster.Add("Host", isHost: true);
            var bot = roster.AddBot();
            Assert.False(roster.ChangeCar(bot.PlayerId, new CarChoice(5, 7)));
            Assert.True(roster.ChangeCar(host.PlayerId, new CarChoice(LobbyRoster.BodyCount + 2, LobbyRoster.ColourCount + 6)));
            Assert.Equal(2, host.BodyIndex);
            Assert.Equal(6, host.ColourIndex);
            Assert.False(roster.ChangeCar(99, new CarChoice(1, 1)));
        }

        [Fact]
        public void APlayerCanPickAnySillyVehicleOrTheirOwnCar()
        {
            var roster = new LobbyRoster();
            var host = roster.Add("Host", isHost: true, new CarChoice(2, 0));
            var bot = roster.AddBot();

            Assert.True(roster.ChangeCar(host.PlayerId, new CarChoice(2, 0, 3)));
            Assert.Equal(3, host.SillyVehicle);
            Assert.True(roster.ChangeCar(host.PlayerId, new CarChoice(2, 0, CarChoice.OwnCar)));
            Assert.Equal(CarChoice.OwnCar, host.SillyVehicle);
            Assert.False(roster.ChangeCar(host.PlayerId, new CarChoice(2, 0, CarChoice.OwnCar)));
            Assert.True(roster.ChangeCar(host.PlayerId, new CarChoice(2, 0, LobbyRoster.SillyVehicleCount + 2)));
            Assert.Equal(2, host.SillyVehicle);
            var ownCar = new CarChoice(bot.BodyIndex, bot.ColourIndex, CarChoice.OwnCar);
            Assert.False(roster.ChangeCar(bot.PlayerId, ownCar));
        }

        [Fact]
        public void ThePickerStepsThroughTheGarageOrWithTheSillyVehiclesOutThroughThemAndThenTheGarage()
        {
            var tank = new CarChoice(4, 2, 1);
            int last = LobbyRoster.BodyCount - 1;

            // Without them, only the body changes, and the silly vehicle is kept for when they are out.
            Assert.Equal(new CarChoice(5, 2, 1), tank.Step(1, silly: false));
            Assert.Equal(new CarChoice(0, 2, 1), new CarChoice((byte)last, 2, 1).Step(1, silly: false));
            Assert.Equal(new CarChoice((byte)last, 2, 1), new CarChoice(0, 2, 1).Step(-1, silly: false));

            // With them, on past the last vehicle to the first body, and past the last body back to the first vehicle.
            Assert.Equal(new CarChoice(4, 2, 2), tank.Step(1, silly: true));
            Assert.Equal(new CarChoice(4, 2, 0), tank.Step(-1, silly: true));
            Assert.Equal(new CarChoice(0, 2, CarChoice.OwnCar), new CarChoice(4, 2, 4).Step(1, silly: true));
            Assert.Equal(new CarChoice(0, 2, 4), new CarChoice(0, 2, CarChoice.OwnCar).Step(-1, silly: true));
            Assert.Equal(new CarChoice((byte)last, 2, CarChoice.OwnCar), new CarChoice(4, 2, 0).Step(-1, silly: true));
            var lastOwnCar = new CarChoice((byte)last, 2, CarChoice.OwnCar);
            Assert.Equal(new CarChoice((byte)last, 2, 0), lastOwnCar.Step(1, silly: true));

            // Once round shows every vehicle and every garage car once.
            var shown = new List<CarModel>();
            var car = tank;
            for (int i = 0; i < LobbyRoster.SillyVehicleCount + LobbyRoster.BodyCount; i++)
            {
                car = car.Step(1, silly: true);
                shown.Add(SillyVehicles.BodyFor(car.Body, car.SillyVehicle, silly: true));
            }

            Assert.Equal(SillyVehicles.All.Concat(CarModels.Bodies).OrderBy(m => m.Name), shown.OrderBy(m => m.Name));
            Assert.Same(SillyVehicles.ArmyTank, shown.Last());
        }

        [Fact]
        public void TheMessageRoundTrips()
        {
            var change = Assert.IsType<ChangeCarMessage>(MessageCodec.Decode(MessageCodec.Encode(
                new ChangeCarMessage { BodyIndex = 3, ColourIndex = 6, SillyVehicle = CarChoice.OwnCar })));
            Assert.Equal(3, change.BodyIndex);
            Assert.Equal(6, change.ColourIndex);
            Assert.Equal(CarChoice.OwnCar, change.SillyVehicle);
        }

        [Fact]
        public void AGuestsChangeReachesEveryoneInTheLobbyButNotMidEvent()
        {
            var (host, guest) = Connect();
            guest.ChangeCar(new CarChoice(5, 4, CarChoice.OwnCar));
            var mine = guest.Roster.Players.Single(p => p.PlayerId == guest.PlayerId);
            Assert.Equal(5, mine.BodyIndex);
            Assert.Equal(4, mine.ColourIndex);
            Assert.Equal(CarChoice.OwnCar, mine.SillyVehicle);

            host.EventInProgress = true;
            guest.ChangeCar(new CarChoice(2, 6));
            Assert.Equal(5, host.Roster.Find(guest.PlayerId).BodyIndex);
            Assert.False(host.ChangeHostCar(new CarChoice(2, 6)));

            host.EventInProgress = false;
            Assert.True(host.ChangeHostCar(new CarChoice(2, 6)));
            Assert.Equal(2, guest.Roster.Players.Single(p => p.IsHost).BodyIndex);
        }

        [Fact]
        public void AGuestAsksForItsLatestPickWhenItConnects()
        {
            var link = new RecordingTransport();
            var guest = new GuestSession(link, "Guest", Version, () => 0, new CarChoice(0, 0));
            guest.ChangeCar(new CarChoice(3, 2, 4));
            guest.OnConnected();
            var sent = MessageCodec.Encode(link.Sent.Last().Message);
            var request = Assert.IsType<JoinRequestMessage>(MessageCodec.Decode(sent));
            Assert.Equal(3, request.BodyIndex);
            Assert.Equal(2, request.ColourIndex);
            Assert.Equal(4, request.SillyVehicle);
        }

        [Fact]
        public void ARememberedSillyVehicleCarriesIntoTheNextSessionAndAnUnpickedOneIsDealt()
        {
            var ownCar = new CarChoice(0, 0, CarChoice.OwnCar);
            var host = new HostSession(new RecordingTransport(), "Host", Version, () => 0, ownCar);
            var tank = new JoinRequestMessage { ProtocolVersion = Version, PlayerName = "Tank", SillyVehicle = 1 };
            host.OnMessage(1, tank);
            host.OnMessage(2, new JoinRequestMessage { ProtocolVersion = Version, PlayerName = "Dealt" });

            var players = host.Roster.Players;
            Assert.Equal(CarChoice.OwnCar, players[0].SillyVehicle);
            Assert.Equal(1, players[1].SillyVehicle);
            Assert.Equal(2, players[2].SillyVehicle);

            // A change that leaves the vehicle unpicked keeps the one the player has.
            Assert.True(host.ChangeHostCar(new CarChoice(4, 0)));
            Assert.Equal(CarChoice.OwnCar, players[0].SillyVehicle);
        }

        /// <summary>A host and a joined guest wired straight to each other.</summary>
        private static (HostSession Host, GuestSession Guest) Connect()
        {
            var toGuest = new HostLink();
            var host = new HostSession(toGuest, "Host", Version, () => 0, new CarChoice(0, 0));
            var guest = new GuestSession(new GuestLink { Host = host }, "Guest", Version, () => 0, new CarChoice(1, 1));
            toGuest.Guest = guest;
            guest.OnConnected();
            Assert.Equal(GuestState.Joined, guest.State);
            return (host, guest);
        }
    }
}
