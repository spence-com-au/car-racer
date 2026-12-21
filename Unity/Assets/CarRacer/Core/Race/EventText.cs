using System;
using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Bots;
using CarRacer.Core.Net;
using CarRacer.Core.Scoring;
using CarRacer.Core.Session;
using CarRacer.Core.Track;

namespace CarRacer.Core.Race
{
    /// <summary>How events and their rules read on screen, the same on the phones' lobby and the TV viewer.</summary>
    public static class EventText
    {
        /// <summary>"Race", "Battle", "Monster Jam", "Tag" or "Reverse Tag".</summary>
        public static string ModeName(GameMode mode) => mode switch
        {
            GameMode.Battle => "Battle",
            GameMode.Monster => "Monster Jam",
            GameMode.Tag => "Tag",
            GameMode.ReverseTag => "Reverse Tag",
            _ => "Race",
        };

        /// <summary>"Very easy", "Easy", "Normal" or "Hard".</summary>
        public static string DifficultyName(BotDifficulty difficulty) => difficulty == BotDifficulty.VeryEasy ? "Very easy" : difficulty.ToString();

        /// <summary>
        /// The track's name for a race ("Canyon Hairpins"), Tag's or Reverse Tag's with its city ("Tag in Old Town"),
        /// or the arena's.
        /// </summary>
        public static string EventName(GameMode mode, int trackIndex, int city) =>
            mode == GameMode.Race ? TrackCatalog.Layouts[TrackCatalog.Clamp(trackIndex)].Definition.DisplayName
            : TagRules.IsTag(mode) ? $"{ModeName(mode)} in {CityCatalog.Layouts[CityCatalog.Clamp(city)].Name}"
            : ModeName(mode);

        /// <summary>
        /// What the next event will be: "Race, 3 laps, Canyon Hairpins", "Tag in Old Town" or "Grand Prix, 3 laps a
        /// race", and any rules turned off or silly extras on.
        /// </summary>
        public static string SettingsSummary(LobbySettings settings)
        {
            settings = settings.Clean();
            string laps = $"{settings.Laps} {(settings.Laps == 1 ? "lap" : "laps")}";
            string what = settings.CupChosen
                ? $"{Cups.All[settings.Cup - 1].Name}, {laps} a race"
                : settings.Mode == GameMode.Race
                    ? $"Race, {laps}, {EventName(GameMode.Race, settings.Track, 0)}"
                    : EventName(settings.Mode, 0, settings.City);
            string rules = RulesNote(settings.Rules);
            return rules.Length == 0 ? what : what + ". " + rules;
        }

        /// <summary>
        /// The big countdown, the same on the phones and the TV: "3", "2", "1" in the last
        /// <see cref="HostRace.CountdownMs"/> before the start, then "GO!" for a second; otherwise
        /// null. <paramref name="msToGo"/> is the time until the start (negative once it has passed).
        /// </summary>
        public static string Countdown(RacePhase phase, long msToGo)
        {
            if (msToGo > 0)
            {
                return phase == RacePhase.Countdown && msToGo <= HostRace.CountdownMs
                    ? ((msToGo + 999) / 1000).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : null;
            }

            return (phase == RacePhase.Countdown || phase == RacePhase.Racing) && msToGo > -1000 ? "GO!" : null;
        }

        /// <summary>
        /// A result's time on the results screen: the race time ("1:23.45"), "DNF", Monster Jam's points ("37 pts") or
        /// Tag's and Reverse Tag's time as It ("It 0:42.30").
        /// </summary>
        public static string ResultDetail(GameMode mode, RaceResultEntry result) => mode switch
        {
            GameMode.Monster => result.Points + " pts",
            GameMode.Tag or GameMode.ReverseTag => "It " + RaceFormat.Time(result.RaceTimeMs),
            _ => result.DidNotFinish ? "DNF" : RaceFormat.Time(result.RaceTimeMs),
        };

        /// <summary>
        /// Tag's line where the item slot would be (design doc §7.0), from the countdown to the end of the event:
        /// "Runner", or for It "You're It", or "Tag in 2" until it can tag at <paramref name="nowMs"/> (this phone's
        /// clock). In Reverse Tag, "Chaser", or for It "You're It", or "Safe 2" until it can lose It. Null in any other
        /// event.
        /// </summary>
        public static string TagRole(IRaceView race, byte playerId, long nowMs)
        {
            byte it = EventCars.MarkedIt(race);
            if (it == HostSession.NoPlayer)
            {
                return null;
            }

            bool reverse = race.Mode == GameMode.ReverseTag;
            if (it != playerId)
            {
                return reverse ? "Chaser" : "Runner";
            }

            long waitMs = race.ItCanTagFromLocalMs - nowMs;
            return waitMs > 0 ? $"{(reverse ? "Safe" : "Tag in")} {(waitMs + 999) / 1000}" : "You're It";
        }

        /// <summary>
        /// What pops up on <paramref name="me"/>'s phone when It goes from <paramref name="previousIt"/> to
        /// <paramref name="it"/> in Tag (design doc §7.0): "You're It!", "Tagged Sam!" when it was theirs to pass on,
        /// or "Sam is It", and null if It is still the same or nobody. In Reverse Tag, "Sam took It!" in place of
        /// "Tagged Sam!", as there It is taken rather than passed on.
        /// </summary>
        public static string TagBanner(GameMode mode, byte previousIt, byte it, byte me, Func<byte, string> nameOf)
        {
            if (it == previousIt || it == HostSession.NoPlayer)
            {
                return null;
            }

            if (it == me)
            {
                return "You're It!";
            }

            if (previousIt == me)
            {
                return mode == GameMode.ReverseTag ? $"{nameOf(it)} took It!" : $"Tagged {nameOf(it)}!";
            }

            return $"{nameOf(it)} is It";
        }

        /// <summary>How a player reads in the phones' lobby: "host", "bot", "runs the room", "ready" or "not ready".</summary>
        public static string LobbyState(RosterEntry player, byte leaderId)
        {
            if (player.IsHost)
            {
                return "host";
            }

            if (player.IsBot)
            {
                return "bot";
            }

            return player.PlayerId == leaderId ? "runs the room" : player.Ready ? "ready" : "not ready";
        }

        /// <summary>
        /// The three lines in the corner of the phone's HUD for <paramref name="playerId"/>'s car (design doc §7.0), each
        /// empty while there is nothing to show. In a race, its place (or "Finished 2nd" once home) and its lap; the
        /// third line stays empty, as the mini-map overlaps it, and the rules are left to the lobby and the TV. In
        /// Monster Jam, its place, its points and the time left. In Tag and Reverse Tag, its place, its time as It and
        /// the time left. In Battle, its lives or the place it went out in, how many cars are left and the time left.
        /// <paramref name="lapsCompleted"/> is this car's own count, which is known before the host's standings catch up;
        /// <paramref name="sinceStartMs"/> is the time since the start, negative before it.
        /// </summary>
        public static (string Corner1, string Corner2, string Corner3) PhoneStatus(IRaceView race, byte playerId, int lapsCompleted, long sinceStartMs)
        {
            var standings = race.Standings;
            int count = standings?.Order.Count ?? 0;
            int index = -1;
            for (int i = 0; i < count; i++)
            {
                if (standings.Order[i].PlayerId == playerId)
                {
                    index = i;
                }
            }

            string place = index < 0 ? string.Empty : $"{RaceFormat.Ordinal(index + 1)} / {count}";
            string timeLeft = race.Phase == RacePhase.Racing && EventClock.TimeLimitMs(race.Mode) > 0
                ? RaceFormat.Time(EventClock.TimeLeftMs(race.Mode, sinceStartMs))
                : string.Empty;
            switch (race.Mode)
            {
                case GameMode.Race:
                    bool finished = index >= 0 && standings.Order[index].FinishPosition > 0;
                    int lap = finished ? race.LapCount : Math.Min(lapsCompleted + 1, race.LapCount);
                    string position = finished ? $"Finished {RaceFormat.Ordinal(standings.Order[index].FinishPosition)}" : place;
                    return (position, $"Lap {lap} / {race.LapCount}", string.Empty);
                case GameMode.Monster:
                    return (place, index < 0 ? string.Empty : $"{standings.Order[index].Points} pts", timeLeft);
                case GameMode.Tag:
                case GameMode.ReverseTag:
                    return (place, index < 0 ? string.Empty : "It " + RaceFormat.Clock(standings.Order[index].ItMs), timeLeft);
                default:
                    int left = 0;
                    for (int i = 0; i < count; i++)
                    {
                        if (!standings.Order[i].IsOut(race.Mode))
                        {
                            left++;
                        }
                    }

                    string status = string.Empty;
                    if (index >= 0)
                    {
                        var entry = standings.Order[index];
                        status = entry.IsOut(race.Mode) ? $"Out: {RaceFormat.Ordinal(entry.FinishPosition)}" : $"Lives {entry.Lives}";
                    }

                    return (status, count > 0 ? $"{left} / {count} left" : string.Empty, timeLeft);
            }
        }

        /// <summary>
        /// Only what differs from the default rules: the rules changed and the silly extras that are on, as "Rules: pit
        /// stops, no damage, equal cars. Silly: ramps, gorillas", or nothing.
        /// </summary>
        public static string RulesNote(EventRules rules)
        {
            var changed = new List<string>();
            if (rules.Pits)
            {
                changed.Add("pit stops");
            }

            if (!rules.Damage)
            {
                changed.Add("no damage");
            }

            if (!rules.Items)
            {
                changed.Add("no items");
            }

            if (!rules.CarStats)
            {
                changed.Add("equal cars");
            }

            var silly = new List<string>();
            if (rules.RampsAndBoosts)
            {
                silly.Add("ramps");
            }

            if (rules.Gorillas)
            {
                silly.Add("gorillas");
            }

            if (rules.SillyVehicles)
            {
                silly.Add("vehicles");
            }

            var notes = new List<string>();
            if (changed.Count > 0)
            {
                notes.Add("Rules: " + string.Join(", ", changed));
            }

            if (silly.Count > 0)
            {
                notes.Add("Silly: " + string.Join(", ", silly));
            }

            return string.Join(". ", notes);
        }
    }
}
