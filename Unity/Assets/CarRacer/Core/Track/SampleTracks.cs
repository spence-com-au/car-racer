namespace CarRacer.Core.Track
{
    /// <summary>
    /// The built-in tracks (design doc §13): an easy oval, a technical track with a jump, a
    /// figure-eight, fast seaside sweepers, a hill climb with switchbacks, a desert run with two
    /// jumps, a banked carousel with infield esses, and a long ridge with a high hairpin.
    /// </summary>
    public static class SampleTracks
    {
        /// <summary>Every built-in track, in the order the lobby offers them.</summary>
        public static TrackDefinition[] All() => new[]
        {
            Oval(), Canyon(), FigureEight(), Sweepers(), Switchbacks(), Dunes(), Carousel(), Ridge(),
            Corkscrew(), Skyway(), Lagoon(),
        };

        /// <summary>A gentle rounded-rectangle circuit (about 386 m), driven clockwise when viewed from above.</summary>
        public static TrackDefinition Oval() => new TrackDefinition
        {
            Id = "oval",
            DisplayName = "Pebble Oval",
            CheckpointCount = 8,
            WallHeight = 1.2f,
            ItemBoxRows = new[] { 0.3f, 0.75f },
            PitEntry = -30f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f),
                new TrackPoint(0f, 0f, 60f),
                new TrackPoint(15f, 0f, 90f, 16f, 8f),
                new TrackPoint(45f, 0f, 100f, 16f, 8f),
                new TrackPoint(75f, 0f, 90f, 16f, 8f),
                new TrackPoint(90f, 0f, 60f),
                new TrackPoint(90f, 0f, 0f),
                new TrackPoint(75f, 0f, -30f, 16f, 8f),
                new TrackPoint(45f, 0f, -40f, 16f, 8f),
                new TrackPoint(15f, 0f, -30f, 16f, 8f),
            },
        };

        /// <summary>
        /// A technical circuit (about 590 m): a jump over a crest on the opening straight, a tight
        /// right-hand hairpin, a chicane, a fast sweeper and a second hairpin back to the line.
        /// </summary>
        public static TrackDefinition Canyon() => new TrackDefinition
        {
            Id = "canyon",
            DisplayName = "Canyon Hairpins",
            CheckpointCount = 10,
            WallHeight = 1.2f,
            ItemBoxRows = new[] { 0.35f, 0.7f },
            PitEntry = -26f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f),
                new TrackPoint(0f, 0f, 40f),
                new TrackPoint(0f, 2.6f, 62f, 12f),
                new TrackPoint(0f, 0f, 82f, 12f),
                new TrackPoint(0f, 0f, 106f),
                new TrackPoint(15f, 0f, 130f, 14f, 6f),
                new TrackPoint(45f, 0f, 138f, 14f, 8f),
                new TrackPoint(68f, 0f, 118f, 14f, 8f),
                new TrackPoint(70f, 0f, 90f),
                new TrackPoint(88f, 0f, 66f, 12f),
                new TrackPoint(90f, 0f, 40f, 12f),
                new TrackPoint(110f, 0f, 20f),
                new TrackPoint(140f, 0f, 0f, 16f, 6f),
                new TrackPoint(150f, 0f, -35f, 16f, 6f),
                new TrackPoint(130f, 0f, -65f, 14f, 8f),
                new TrackPoint(95f, 0f, -65f, 14f, 8f),
                new TrackPoint(60f, 0f, -45f),
                new TrackPoint(30f, 0f, -48f, 14f, 6f),
                new TrackPoint(6f, 0f, -32f, 14f, 6f),
            },
        };

        /// <summary>
        /// A figure-eight (about 700 m) with a crossover: the line crosses the middle on the ground,
        /// then the road climbs round the right-hand loop and crosses back over on a bridge 8 m up.
        /// </summary>
        public static TrackDefinition FigureEight() => new TrackDefinition
        {
            Id = "figure-eight",
            DisplayName = "Crossover Eight",
            CheckpointCount = 10,
            WallHeight = 1.2f,
            ItemBoxRows = new[] { 0.2f, 0.7f },
            PitEntry = -30f,
            PitExit = 40f,
            Points = new[]
            {
                new TrackPoint(-35f, 0f, -35f),
                new TrackPoint(35f, 0f, 35f),
                new TrackPoint(75f, 0f, 55f, 16f, 6f),
                new TrackPoint(120f, 2f, 20f, 16f, 6f),
                new TrackPoint(115f, 5f, -30f, 16f, 6f),
                new TrackPoint(75f, 7.5f, -55f, 16f, 6f),
                new TrackPoint(35f, 8f, -35f),
                new TrackPoint(-35f, 8f, 35f),
                new TrackPoint(-75f, 7.5f, 55f, 16f, -6f),
                new TrackPoint(-115f, 5f, 30f, 16f, -6f),
                new TrackPoint(-120f, 2f, -20f, 16f, -6f),
                new TrackPoint(-75f, 0f, -55f, 16f, -6f),
            },
        };

        /// <summary>
        /// A fast, flowing circuit (about 500 m): a long front straight into a banked right-hander,
        /// a run of left-right sweepers along the back, and a wide hairpin home. Wide and flat, so
        /// it rewards holding a drift through the bends.
        /// </summary>
        public static TrackDefinition Sweepers() => new TrackDefinition
        {
            Id = "sweepers",
            DisplayName = "Seaside Sweepers",
            CheckpointCount = 10,
            WallHeight = 1.2f,
            ItemBoxRows = new[] { 0.3f, 0.65f },
            PitEntry = -30f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f, 16f),
                new TrackPoint(0f, 0f, 70f, 16f),
                new TrackPoint(12f, 0f, 105f, 16f, 8f),
                new TrackPoint(45f, 0f, 120f, 16f, 8f),
                new TrackPoint(78f, 0f, 108f, 16f, 6f),
                new TrackPoint(95f, 0f, 80f, 15f, -4f),
                new TrackPoint(120f, 0f, 58f, 15f, 6f),
                new TrackPoint(128f, 0f, 30f, 15f, 4f),
                new TrackPoint(112f, 0f, 5f, 15f, -6f),
                new TrackPoint(118f, 0f, -22f, 15f, 4f),
                new TrackPoint(100f, 0f, -48f, 16f, 6f),
                new TrackPoint(65f, 0f, -55f, 16f, 8f),
                new TrackPoint(30f, 0f, -48f, 16f, 8f),
                new TrackPoint(6f, 0f, -28f, 16f, 6f),
            },
        };

        /// <summary>
        /// A hill climb (about 480 m): up a long ramp, round a tight switchback near the top,
        /// along the ridge 9 m up, and down the far side through a long, sweeping bend.
        /// </summary>
        public static TrackDefinition Switchbacks() => new TrackDefinition
        {
            Id = "switchbacks",
            DisplayName = "Switchback Hill",
            CheckpointCount = 10,
            WallHeight = 1.4f,
            ItemBoxRows = new[] { 0.25f, 0.7f },
            PitEntry = -26f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f, 14f),
                new TrackPoint(0f, 0f, 40f, 14f),
                new TrackPoint(0f, 3f, 70f, 13f),
                new TrackPoint(0f, 6f, 100f, 13f),
                new TrackPoint(14f, 7.5f, 124f, 13f, 6f),
                new TrackPoint(40f, 8f, 128f, 13f, 8f),
                new TrackPoint(55f, 8.5f, 108f, 13f, 6f),
                new TrackPoint(48f, 9f, 82f, 13f, -6f),
                new TrackPoint(54f, 9f, 60f, 13f, -6f),
                new TrackPoint(80f, 9f, 46f, 13f, 6f),
                new TrackPoint(100f, 7f, 30f, 13f, 6f),
                new TrackPoint(100f, 4f, 0f, 13f),
                new TrackPoint(95f, 1f, -28f, 13f, 6f),
                new TrackPoint(72f, 0f, -45f, 14f, 8f),
                new TrackPoint(40f, 0f, -48f, 14f, 8f),
                new TrackPoint(12f, 0f, -32f, 14f, 6f),
            },
        };

        /// <summary>
        /// A wide desert run (about 500 m): a crest to jump on each long straight, joined by two
        /// big, open bends that are made for drifting.
        /// </summary>
        public static TrackDefinition Dunes() => new TrackDefinition
        {
            Id = "dunes",
            DisplayName = "Dune Jumps",
            CheckpointCount = 10,
            WallHeight = 1.2f,
            ItemBoxRows = new[] { 0.3f, 0.7f },
            PitEntry = -26f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f, 16f),
                new TrackPoint(0f, 0f, 40f, 16f),
                new TrackPoint(0f, 2.6f, 62f, 14f),
                new TrackPoint(0f, 0f, 84f, 14f),
                new TrackPoint(0f, 0f, 110f, 16f),
                new TrackPoint(15f, 0f, 142f, 17f, 8f),
                new TrackPoint(50f, 0f, 156f, 17f, 8f),
                new TrackPoint(85f, 0f, 142f, 17f, 8f),
                new TrackPoint(100f, 0f, 110f, 16f),
                new TrackPoint(100f, 0f, 84f, 14f),
                new TrackPoint(100f, 2.6f, 62f, 14f),
                new TrackPoint(100f, 0f, 40f, 14f),
                new TrackPoint(100f, 0f, 10f, 16f),
                new TrackPoint(85f, 0f, -22f, 17f, 8f),
                new TrackPoint(50f, 0f, -36f, 17f, 8f),
                new TrackPoint(15f, 0f, -22f, 17f, 8f),
            },
        };

        /// <summary>
        /// A banked carousel (about 440 m): a long, steeply banked loop to hold flat out, then back
        /// through the infield on a run of tighter left-right esses.
        /// </summary>
        public static TrackDefinition Carousel() => new TrackDefinition
        {
            Id = "carousel",
            DisplayName = "Carousel Ring",
            CheckpointCount = 10,
            WallHeight = 1.2f,
            ItemBoxRows = new[] { 0.25f, 0.7f },
            PitEntry = -30f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f, 15f),
                new TrackPoint(0f, 0f, 45f, 15f),
                new TrackPoint(8f, 0f, 76f, 15f, 8f),
                new TrackPoint(30f, 0f, 97f, 16f, 12f),
                new TrackPoint(62f, 0f, 104f, 16f, 12f),
                new TrackPoint(93f, 0f, 93f, 16f, 12f),
                new TrackPoint(111f, 0f, 68f, 16f, 12f),
                new TrackPoint(113f, 0f, 38f, 15f, 8f),
                new TrackPoint(99f, 0f, 14f, 14f, -5f),
                new TrackPoint(104f, 0f, -12f, 14f, 5f),
                new TrackPoint(88f, 0f, -36f, 14f, 6f),
                new TrackPoint(56f, 0f, -47f, 15f, 8f),
                new TrackPoint(26f, 0f, -42f, 15f, 8f),
                new TrackPoint(6f, 0f, -24f, 15f, 6f),
            },
        };

        /// <summary>
        /// A long ridge (about 565 m): a steady climb to a tight hairpin 9 m up, along the top, then
        /// down a run of esses to a fast sweeping finish.
        /// </summary>
        public static TrackDefinition Ridge() => new TrackDefinition
        {
            Id = "ridge",
            DisplayName = "Ridge Run",
            CheckpointCount = 12,
            WallHeight = 1.4f,
            ItemBoxRows = new[] { 0.3f, 0.75f },
            PitEntry = -26f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f, 14f),
                new TrackPoint(0f, 0f, 40f, 14f),
                new TrackPoint(0f, 3f, 70f, 13f),
                new TrackPoint(0f, 6f, 100f, 13f),
                new TrackPoint(0f, 8f, 125f, 13f),
                new TrackPoint(12f, 9f, 150f, 13f, 6f),
                new TrackPoint(40f, 9f, 160f, 13f, 8f),
                new TrackPoint(65f, 9f, 145f, 13f, 6f),
                new TrackPoint(70f, 9f, 118f, 13f),
                new TrackPoint(70f, 8f, 90f, 13f),
                new TrackPoint(85f, 7f, 62f, 13f, -5f),
                new TrackPoint(80f, 6f, 35f, 13f, 5f),
                new TrackPoint(95f, 4f, 10f, 13f, -5f),
                new TrackPoint(110f, 2f, -15f, 14f, 6f),
                new TrackPoint(105f, 0f, -45f, 14f, 8f),
                new TrackPoint(80f, 0f, -62f, 14f, 8f),
                new TrackPoint(50f, 0f, -62f, 14f, 6f),
                new TrackPoint(25f, 0f, -48f, 14f, 6f),
                new TrackPoint(6f, 0f, -26f, 14f, 6f),
            },
        };

        /// <summary>
        /// A corkscrew in space (about 715 m): a turn and a quarter of a climbing helix that passes over its own way
        /// in, then off the top along a skybridge that crests 22 m up and dives over a second crest to the start, each
        /// crest throwing cars into a long, floating jump.
        /// </summary>
        public static TrackDefinition Corkscrew() => new TrackDefinition
        {
            Id = "corkscrew",
            DisplayName = "Comet Corkscrew",
            Setting = TrackSetting.Space,
            CheckpointCount = 12,
            WallHeight = 1.4f,
            ItemBoxRows = new[] { 0.3f, 0.75f },
            PitEntry = -26f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f, 14f),
                new TrackPoint(0f, 0f, 50f, 14f),
                new TrackPoint(6f, 0f, 85f, 14f, 6f),
                new TrackPoint(28f, 0f, 108f, 14f, 6f),
                new TrackPoint(50f, 0.5f, 110f, 13f, 6f),
                new TrackPoint(69.8f, 2.3f, 101.8f, 13f, 8f),
                new TrackPoint(78f, 4.1f, 82f, 13f, 8f),
                new TrackPoint(69.8f, 5.9f, 62.2f, 13f, 8f),
                new TrackPoint(50f, 7.7f, 54f, 13f, 8f),
                new TrackPoint(30.2f, 9.5f, 62.2f, 13f, 8f),
                new TrackPoint(22f, 11.3f, 82f, 13f, 8f),
                new TrackPoint(30.2f, 13.1f, 101.8f, 13f, 8f),
                new TrackPoint(50f, 14.9f, 110f, 13f, 8f),
                new TrackPoint(69.8f, 16.7f, 101.8f, 13f, 8f),
                new TrackPoint(78f, 18.5f, 82f, 13f, 4f),
                new TrackPoint(78f, 20.4f, 66f, 13f),
                new TrackPoint(78f, 21.3f, 57f, 13f),
                new TrackPoint(78f, 21.75f, 52f, 13f),
                new TrackPoint(78f, 21.3f, 47f, 13f),
                new TrackPoint(78f, 19f, 31f, 13f),
                new TrackPoint(78f, 16.2f, 12f, 13f),
                new TrackPoint(78f, 14.4f, -2f, 13f),
                new TrackPoint(78f, 13.8f, -10f, 13f),
                new TrackPoint(78f, 14.4f, -18f, 13f),
                new TrackPoint(78f, 14.7f, -22.5f, 13f),
                new TrackPoint(78f, 14.45f, -27f, 13f),
                new TrackPoint(78f, 12f, -44f, 13f),
                new TrackPoint(78f, 9f, -64f, 13f),
                new TrackPoint(78f, 6.2f, -83f, 13f),
                new TrackPoint(73f, 3.4f, -100f, 14f, 6f),
                new TrackPoint(60f, 1.2f, -112f, 14f, 6f),
                new TrackPoint(42f, 0f, -114f, 14f, 6f),
                new TrackPoint(22f, 0f, -108f, 14f, 6f),
                new TrackPoint(4f, 0f, -85f, 14f, 6f),
                new TrackPoint(0f, 0f, -50f, 14f),
            },
        };

        /// <summary>
        /// A double-decker in space (about 772 m): a hairpin climbs to a skybridge that runs back over the start
        /// straight, 18 to 24 m up, its crest throwing cars into a long, floating jump and a second crest a short one;
        /// then a banked hairpin and a long dive to the ground.
        /// </summary>
        public static TrackDefinition Skyway() => new TrackDefinition
        {
            Id = "skyway",
            DisplayName = "Moonhop Skyway",
            Setting = TrackSetting.Space,
            CheckpointCount = 12,
            WallHeight = 1.4f,
            ItemBoxRows = new[] { 0.3f, 0.75f },
            PitEntry = -26f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f, 14f),
                new TrackPoint(0f, 0f, 45f, 14f),
                new TrackPoint(2f, 0f, 66f, 14f),
                new TrackPoint(11f, 0.4f, 79f, 14f),
                new TrackPoint(25f, 1.2f, 85f, 14f),
                new TrackPoint(39f, 2.2f, 79f, 14f),
                new TrackPoint(48f, 3.3f, 66f, 14f),
                new TrackPoint(50f, 4.9f, 45f, 14f),
                new TrackPoint(50f, 18.5f, -31f, 14f),
                new TrackPoint(48f, 20.4f, -50f, 14f, 8f),
                new TrackPoint(38f, 21.2f, -62f, 14f, 8f),
                new TrackPoint(25f, 21.8f, -66f, 14f, 8f),
                new TrackPoint(12f, 22.4f, -62f, 14f, 8f),
                new TrackPoint(2f, 23f, -50f, 14f, 8f),
                new TrackPoint(0f, 23.6f, -38f, 13f),
                new TrackPoint(0f, 24.2f, -30f, 13f),
                new TrackPoint(0f, 24.4f, -26f, 13f),
                new TrackPoint(0f, 24.2f, -22f, 13f),
                new TrackPoint(0f, 22.6f, -10f, 13f),
                new TrackPoint(0f, 19.5f, 14f, 13f),
                new TrackPoint(0f, 19f, 18f, 13f),
                new TrackPoint(0f, 18.65f, 22f, 13f),
                new TrackPoint(0f, 18.55f, 26f, 13f),
                new TrackPoint(0f, 18.65f, 30f, 13f),
                new TrackPoint(0f, 19f, 34f, 13f),
                new TrackPoint(0f, 19.5f, 38f, 13f),
                new TrackPoint(0f, 21.2f, 52f, 13f),
                new TrackPoint(0f, 21.8f, 57f, 13f),
                new TrackPoint(0f, 22f, 61f, 13f),
                new TrackPoint(0f, 21.9f, 65f, 13f),
                new TrackPoint(-2f, 21.5f, 78f, 14f, 8f),
                new TrackPoint(-11f, 21f, 90f, 14f, 8f),
                new TrackPoint(-25f, 20.6f, 95f, 14f, 8f),
                new TrackPoint(-39f, 20.2f, 90f, 14f, 8f),
                new TrackPoint(-48f, 19.8f, 78f, 14f, 8f),
                new TrackPoint(-50f, 19.6f, 66f, 14f),
                new TrackPoint(-50f, 19.4f, 56f, 14f),
                new TrackPoint(-50f, 19.1f, 50f, 14f),
                new TrackPoint(-50f, 18.4f, 45f, 14f),
                new TrackPoint(-50f, 15.6f, 30f, 14f),
                new TrackPoint(-50f, 6.8f, -18f, 14f),
                new TrackPoint(-50f, 3f, -45f, 14f),
                new TrackPoint(-48f, 1.4f, -66f, 14f),
                new TrackPoint(-39f, 0.4f, -80f, 14f),
                new TrackPoint(-25f, 0f, -85f, 14f),
                new TrackPoint(-11f, 0f, -80f, 14f),
                new TrackPoint(-2f, 0f, -66f, 14f),
                new TrackPoint(0f, 0f, -50f, 14f),
            },
        };

        /// <summary>
        /// A lake circuit for boats (about 690 m): a long right-hand sweep round the top, a slalom down the far side,
        /// a hairpin round a buoy in the middle of the lake and back.
        /// </summary>
        public static TrackDefinition Lagoon() => new TrackDefinition
        {
            Id = "lagoon",
            DisplayName = "Lighthouse Lagoon",
            Setting = TrackSetting.Water,
            CheckpointCount = 12,
            WallHeight = 1.2f,
            ItemBoxRows = new[] { 0.3f, 0.75f },
            PitEntry = -26f,
            PitExit = 44f,
            Points = new[]
            {
                new TrackPoint(0f, 0f, 0f),
                new TrackPoint(0f, 0f, 30f),
                new TrackPoint(0f, 0f, 58f),
                new TrackPoint(7.4f, 0f, 85.5f),
                new TrackPoint(27.5f, 0f, 105.6f),
                new TrackPoint(55f, 0f, 113f),
                new TrackPoint(82.5f, 0f, 105.6f),
                new TrackPoint(102.6f, 0f, 85.5f),
                new TrackPoint(110f, 0f, 58f),
                new TrackPoint(108f, 0f, 43f),
                new TrackPoint(110f, 0f, 28f),
                new TrackPoint(115f, 0f, 13f),
                new TrackPoint(110f, 0f, -2f),
                new TrackPoint(105f, 0f, -17f),
                new TrackPoint(110f, 0f, -32f),
                new TrackPoint(115f, 0f, -47f),
                new TrackPoint(110f, 0f, -62f),
                new TrackPoint(103.8f, 0f, -76.8f),
                new TrackPoint(89f, 0f, -83f),
                new TrackPoint(74.2f, 0f, -76.8f),
                new TrackPoint(68f, 0f, -62f),
                new TrackPoint(68f, 0f, -40f),
                new TrackPoint(68f, 0f, -16f),
                new TrackPoint(63.2f, 0f, -4.3f),
                new TrackPoint(51.5f, 0f, 0.5f),
                new TrackPoint(39.8f, 0f, -4.3f),
                new TrackPoint(35f, 0f, -16f),
                new TrackPoint(35f, 0f, -45f),
                new TrackPoint(35f, 0f, -70f),
                new TrackPoint(29.9f, 0f, -82.4f),
                new TrackPoint(17.5f, 0f, -87.5f),
                new TrackPoint(5.1f, 0f, -82.4f),
                new TrackPoint(0f, 0f, -70f),
                new TrackPoint(0f, 0f, -35f),
            },
        };
    }
}
