using CarRacer.Core.Arena;

namespace CarRacer.Core.Race
{
    /// <summary>
    /// The host's rules for an event (design doc §11, host controls): whether cars take damage,
    /// whether item boxes give items, whether each body keeps its handling ratings or every car
    /// drives the same and whether the pit lane is open; and the silly extras, each off unless the
    /// host turns it on: ramps and boost pads on the track, gorillas beside it and silly vehicles
    /// for cars. They go out in each countdown, so every phone plays the event by the same rules.
    /// </summary>
    public readonly struct EventRules
    {
        private const byte NoDamage = 1 << 0;
        private const byte NoItems = 1 << 1;
        private const byte NoCarStats = 1 << 2;
        private const byte HasRamps = 1 << 3;
        private const byte HasGorillas = 1 << 4;
        private const byte HasSillyVehicles = 1 << 5;
        private const byte HasPits = 1 << 6;

        public EventRules(
            bool damage,
            bool items,
            bool carStats,
            bool rampsAndBoosts = false,
            bool gorillas = false,
            bool sillyVehicles = false,
            bool pits = false)
        {
            Damage = damage;
            Items = items;
            CarStats = carStats;
            RampsAndBoosts = rampsAndBoosts;
            Gorillas = gorillas;
            SillyVehicles = sillyVehicles;
            Pits = pits;
        }

        /// <summary>The game as it plays without host controls: everything on, and nothing silly.</summary>
        public static EventRules Default => new EventRules(true, true, true);

        /// <summary>Crashes and item hits damage cars (races only; the arenas have their own rules either way).</summary>
        public bool Damage { get; }

        /// <summary>Item boxes give items. Battle is all about items, so it always has them.</summary>
        public bool Items { get; }

        /// <summary>Each body keeps its top speed, steering and acceleration ratings; off, every car drives the same.</summary>
        public bool CarStats { get; }

        /// <summary>
        /// The pit lane is open, and only the pit crew mend damage (design doc §13; races only). Off unless the host
        /// turns it on, as damage then mends by itself.
        /// </summary>
        public bool Pits { get; }

        /// <summary>
        /// The tracks have ramps to jump off and boost pads to drive over (design doc §13; races only).
        /// </summary>
        public bool RampsAndBoosts { get; }

        /// <summary>
        /// Gorillas beside the tracks slam hammers down on the road, crushing cars (design doc §13; races only).
        /// </summary>
        public bool Gorillas { get; }

        /// <summary>
        /// Every car is a golf buggy, an army tank, a semi trailer, a toilet or a bus instead of its garage body
        /// (design doc §11; not Monster Jam).
        /// </summary>
        public bool SillyVehicles { get; }

        /// <summary>
        /// Whether cars take damage in <paramref name="phase"/> of a <paramref name="mode"/> event (design doc §4,
        /// §11): only while racing in a race, and only if the host left damage on. The arenas have their own rules,
        /// and the lobby is for messing about.
        /// </summary>
        public bool DamageIn(GameMode mode, RacePhase phase) => phase == RacePhase.Racing && mode == GameMode.Race && Damage;

        /// <summary>Whether each body keeps its handling ratings in <paramref name="phase"/>: always in the lobby, as the host set otherwise.</summary>
        public bool CarStatsIn(RacePhase phase) => phase == RacePhase.Lobby || CarStats;

        /// <summary>The rules as they apply in <paramref name="mode"/>: Battle always has items.</summary>
        public EventRules For(GameMode mode) => mode == GameMode.Battle ? WithItems(true) : this;

        /// <summary>
        /// Whether <paramref name="mode"/> has items at all: races and Battle do, and Monster Jam has none whatever the
        /// Items rule says, so its lobby leaves the rule out.
        /// </summary>
        public static bool ModeHasItems(GameMode mode) => mode == GameMode.Race || mode == GameMode.Battle;

        /// <summary>Whether a <paramref name="mode"/> event under these rules has items, and so an Item button.</summary>
        public bool ItemsIn(GameMode mode) => ModeHasItems(mode) && For(mode).Items;

        public EventRules WithDamage(bool on) =>
            new EventRules(on, Items, CarStats, RampsAndBoosts, Gorillas, SillyVehicles, Pits);

        public EventRules WithItems(bool on) =>
            new EventRules(Damage, on, CarStats, RampsAndBoosts, Gorillas, SillyVehicles, Pits);

        public EventRules WithCarStats(bool on) =>
            new EventRules(Damage, Items, on, RampsAndBoosts, Gorillas, SillyVehicles, Pits);

        public EventRules WithRampsAndBoosts(bool on) =>
            new EventRules(Damage, Items, CarStats, on, Gorillas, SillyVehicles, Pits);

        public EventRules WithGorillas(bool on) =>
            new EventRules(Damage, Items, CarStats, RampsAndBoosts, on, SillyVehicles, Pits);

        public EventRules WithSillyVehicles(bool on) =>
            new EventRules(Damage, Items, CarStats, RampsAndBoosts, Gorillas, on, Pits);

        public EventRules WithPits(bool on) =>
            new EventRules(Damage, Items, CarStats, RampsAndBoosts, Gorillas, SillyVehicles, on);

        /// <summary>
        /// A byte for the wire; zero is the default rules. The rules that start on are sent as a bit for off, and those
        /// that start off, the pits and the silly extras, as a bit for on.
        /// </summary>
        public byte ToByte() =>
            (byte)((Damage ? 0 : NoDamage) | (Items ? 0 : NoItems) | (CarStats ? 0 : NoCarStats)
                | (RampsAndBoosts ? HasRamps : 0) | (Gorillas ? HasGorillas : 0)
                | (SillyVehicles ? HasSillyVehicles : 0) | (Pits ? HasPits : 0));

        public static EventRules FromByte(byte value) => new EventRules(
            (value & NoDamage) == 0, (value & NoItems) == 0, (value & NoCarStats) == 0,
            (value & HasRamps) != 0, (value & HasGorillas) != 0, (value & HasSillyVehicles) != 0,
            (value & HasPits) != 0);
    }
}
