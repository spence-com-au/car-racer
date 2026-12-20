using System;
using System.Collections.Generic;
using CarRacer.Core.Arena;

namespace CarRacer.Core.Net
{
    /// <summary>
    /// One car's standing. The fields mean different things in different modes (design doc §7.0), so read them through
    /// <see cref="IsOut"/> and <see cref="Lives"/> rather than decoding them at each use.
    /// </summary>
    public struct StandingsEntry
    {
        public byte PlayerId;

        /// <summary>Laps done in a race; lives left in Battle.</summary>
        public byte LapsCompleted;

        /// <summary>
        /// In a race, the 1-based finishing position; in Battle, the place a car went out in. 0 while still racing or
        /// still in.
        /// </summary>
        public byte FinishPosition;

        /// <summary>Monster Jam points so far (design doc §7.0); in Tag, time as It in tenths of a second; else 0.</summary>
        public ushort Points;

        /// <summary>Battle lives left, which travel in <see cref="LapsCompleted"/>.</summary>
        public int Lives => LapsCompleted;

        /// <summary>Tag's time as It so far, in ms to the tenth of a second, which travels in <see cref="Points"/>.</summary>
        public long ItMs => Points * 100L;

        /// <summary>Tag's time as It as <see cref="Points"/> carries it: in tenths of a second, rounded down.</summary>
        public static ushort ItTenths(long itMs) => (ushort)Math.Min(Math.Max(0L, itMs) / 100, ushort.MaxValue);

        /// <summary>Whether this car is out of a Battle; nobody is ever out of a race or Monster Jam.</summary>
        public bool IsOut(GameMode mode) => mode == GameMode.Battle && FinishPosition > 0;
    }

    /// <summary>Host → all, a couple of times a second during a race: everyone in race order, with laps done.</summary>
    public sealed class StandingsMessage : IGameMessage
    {
        public List<StandingsEntry> Order = new List<StandingsEntry>();

        public MessageType Type => MessageType.Standings;

        /// <summary>
        /// The cars ahead of <paramref name="playerId"/> that are still racing, in race order: what Lightning strikes,
        /// and what a bot waits for before using an item that goes after the cars ahead. Cars that have finished (or
        /// are out) are left be.
        /// </summary>
        public IEnumerable<byte> RacingAhead(byte playerId)
        {
            for (int i = 0; i < Order.Count && Order[i].PlayerId != playerId; i++)
            {
                if (Order[i].FinishPosition == 0)
                {
                    yield return Order[i].PlayerId;
                }
            }
        }

        /// <summary>
        /// Whether <see cref="RacingAhead"/> would list anyone, without allocating its iterator: a bot holding an item
        /// asks on every physics tick.
        /// </summary>
        public bool HasRacingAhead(byte playerId)
        {
            for (int i = 0; i < Order.Count && Order[i].PlayerId != playerId; i++)
            {
                if (Order[i].FinishPosition == 0)
                {
                    return true;
                }
            }

            return false;
        }

        public void Write(NetWriter w)
        {
            w.WriteByte((byte)Order.Count);
            foreach (var e in Order)
            {
                w.WriteByte(e.PlayerId);
                w.WriteByte(e.LapsCompleted);
                w.WriteByte(e.FinishPosition);
                w.WriteUShort(e.Points);
            }
        }

        public static StandingsMessage Read(NetReader r)
        {
            int count = r.ReadByte();
            var message = new StandingsMessage();
            for (int i = 0; i < count; i++)
            {
                message.Order.Add(new StandingsEntry { PlayerId = r.ReadByte(), LapsCompleted = r.ReadByte(), FinishPosition = r.ReadByte(), Points = r.ReadUShort() });
            }

            return message;
        }
    }

    /// <summary>
    /// Guest → host, in Tag (design doc §7.0): this phone's own car touched <see cref="OtherId"/>'s, one of them being
    /// It as this phone sees it, for the host to judge as a tag. The other car's phone may report the same touch.
    /// </summary>
    public sealed class TagReportMessage : IGameMessage
    {
        public byte PlayerId;
        public byte OtherId;

        public MessageType Type => MessageType.TagReport;

        public void Write(NetWriter w)
        {
            w.WriteByte(PlayerId);
            w.WriteByte(OtherId);
        }

        public static TagReportMessage Read(NetReader r) => new TagReportMessage { PlayerId = r.ReadByte(), OtherId = r.ReadByte() };
    }

    /// <summary>Host → all, in Tag (design doc §7.0): <see cref="TaggerId"/> tagged <see cref="ItId"/>, who is It now.</summary>
    public sealed class TaggedMessage : IGameMessage
    {
        public byte ItId;
        public byte TaggerId;

        /// <summary>When, in the host's clock; the new It can tag from <see cref="TagRules.CooldownMs"/> later.</summary>
        public long AtHostMs;

        public MessageType Type => MessageType.Tagged;

        public void Write(NetWriter w)
        {
            w.WriteByte(ItId);
            w.WriteByte(TaggerId);
            w.WriteLong(AtHostMs);
        }

        public static TaggedMessage Read(NetReader r) => new TaggedMessage { ItId = r.ReadByte(), TaggerId = r.ReadByte(), AtHostMs = r.ReadLong() };
    }

    public struct RaceResultEntry
    {
        public byte PlayerId;

        /// <summary>The name at the start of the race, so a player who has since left still shows by name.</summary>
        public string Name;
        public byte Position;

        /// <summary>The race time; how long the car lasted in Battle; the time limit in Monster Jam; time as It in Tag.</summary>
        public long RaceTimeMs;
        public bool DidNotFinish;

        /// <summary>Monster Jam points (design doc §7.0); 0 in other modes.</summary>
        public ushort Points;
    }

    /// <summary>Host → all: the race is over. Everyone in finishing order; unfinished racers are placed by race order and marked DNF.</summary>
    public sealed class RaceResultsMessage : IGameMessage
    {
        public List<RaceResultEntry> Results = new List<RaceResultEntry>();

        public MessageType Type => MessageType.RaceResults;

        public void Write(NetWriter w)
        {
            w.WriteByte((byte)Results.Count);
            foreach (var e in Results)
            {
                w.WriteByte(e.PlayerId);
                w.WriteString(e.Name);
                w.WriteByte(e.Position);
                w.WriteLong(e.RaceTimeMs);
                w.WriteBool(e.DidNotFinish);
                w.WriteUShort(e.Points);
            }
        }

        public static RaceResultsMessage Read(NetReader r)
        {
            int count = r.ReadByte();
            var message = new RaceResultsMessage();
            for (int i = 0; i < count; i++)
            {
                message.Results.Add(new RaceResultEntry
                {
                    PlayerId = r.ReadByte(),
                    Name = r.ReadString(),
                    Position = r.ReadByte(),
                    RaceTimeMs = r.ReadLong(),
                    DidNotFinish = r.ReadBool(),
                    Points = r.ReadUShort(),
                });
            }

            return message;
        }
    }

    public enum StuntKind : byte
    {
        /// <summary>A jump landed, after <see cref="StuntMessage.AirMs"/> in the air.</summary>
        Air = 0,

        /// <summary>The truck crushed <see cref="StuntMessage.VictimId"/>'s truck.</summary>
        Crush = 1,
    }

    /// <summary>Guest → host, in Monster Jam (design doc §7.0): a stunt by this phone's own truck, for the host to score.</summary>
    public sealed class StuntMessage : IGameMessage
    {
        public byte PlayerId;
        public StuntKind Kind;
        public ushort AirMs;
        public byte VictimId;

        public MessageType Type => MessageType.Stunt;

        public void Write(NetWriter w)
        {
            w.WriteByte(PlayerId);
            w.WriteByte((byte)Kind);
            w.WriteUShort(AirMs);
            w.WriteByte(VictimId);
        }

        public static StuntMessage Read(NetReader r)
        {
            var message = new StuntMessage { PlayerId = r.ReadByte() };
            byte kind = r.ReadByte();
            if (kind > (byte)StuntKind.Crush)
            {
                throw new NetFormatException($"Unknown stunt {kind}.");
            }

            message.Kind = (StuntKind)kind;
            message.AirMs = r.ReadUShort();
            message.VictimId = r.ReadByte();
            return message;
        }
    }

    /// <summary>
    /// Guest → host, in Battle (design doc §7.0): an item hit landed on this phone's own car (a Shield didn't stop it),
    /// which costs a life. The car's phone decides that, as only it knows whether its Shield was up.
    /// </summary>
    public sealed class ItemHitTakenMessage : IGameMessage
    {
        public byte PlayerId;

        public MessageType Type => MessageType.ItemHitTaken;

        public void Write(NetWriter w) => w.WriteByte(PlayerId);
    }

    /// <summary>Host → all: results are done; everyone goes back to the same lobby for a rematch (design doc §11).</summary>
    public sealed class ReturnToLobbyMessage : IGameMessage
    {
        public MessageType Type => MessageType.ReturnToLobby;

        public void Write(NetWriter w)
        {
        }
    }
}
