# Car Racer: design

An arcade, bump-heavy 3D kart racer for Android. 2 to 6 friends in the same room race on their own phones over the local
Wi-Fi network. One phone hosts; there's no internet server.

This document records the decisions made during the initial design interview. Each section gives the decision and the
main reason for it. When the design changes, update this file in the same PR.

______________________________________________________________________

## 1. Players and connectivity

| Decision            | Detail                                                                                                                                                                 |
| ------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Where players are   | **Same room, same Wi-Fi network** (or the host's phone hotspot). No internet play.                                                                                     |
| Players per session | **2–6** humans, with bots filling empty slots (see §9).                                                                                                                |
| Topology            | **One phone hosts** (server + player); the others join as clients. Or a **Linux server** hosts with no player of its own, and the first guest in runs the room (§2.3). |
| Transport           | **Netcode for GameObjects (NGO) 2.x** over **Unity Transport (UDP)**.                                                                                                  |
| Host migration      | **None.** If the host leaves, the session ends for everyone.                                                                                                           |

### 1.1 LAN discovery

The game uses its own UDP announcement, not Android NsdManager/mDNS. NsdManager has a history of bugs and differs
between phone makers, and it can't be tested on desktop.

- While a session exists, the host sends a `DiscoveryAnnouncement` **once a second** to:

  - multicast group **`239.255.42.99:47777`** (TTL 1),
  - limited broadcast **`255.255.255.255:47777`**,
  - each interface's **subnet broadcast** (best effort; interface enumeration is restricted on some Android versions).

  Some access points drop multicast but pass broadcast, so the host sends both.

- Announcement payload: magic `CRCR`, **protocol version**, random **session id**, host name (≤24 chars), game port
  (default **47778**), player count, max players, state (lobby / in event).

- Guests listen on 47777 and list hosts keyed by *(address, session id)*, so duplicates from multicast and broadcast
  merge. A host disappears after **3 s** without an announcement.

- If the protocol version doesn't match, the host is listed as **"Update this app to join"** (the host is newer) or
  **"Host needs updating"** (the host is older) and can't be joined. **Bump `DiscoveryConstants.ProtocolVersion`
  whenever any network message changes.**

- Android: the app holds a **`WifiManager.MulticastLock`** only while the lobby or join screen is open, and declares
  `CHANGE_WIFI_MULTICAST_STATE` (added by `AndroidManifestPostProcessor`).

- Fallback for networks with client isolation: **join by IP**, or scan a **QR code** on the host screen that contains
  `ip:port`. Join by IP is in (`HostAddress`): the host's lobby lists its IPv4 addresses, and a guest types one as `ip`
  or `ip:port`, with the port defaulting to 47778. The QR code is in too (`QrCode`, `JoinLink`). The host's lobby shows
  a QR code of `carracer://join?host=<first address>&port=<port>` beside the addresses. A guest scans it with the
  phone's own camera app, which opens the link. The game's Android intent filter (added by
  `AndroidManifestPostProcessor`) launches or switches to the game, which joins straight away; on a first launch it asks
  for a name first. The game itself needs no QR scanner. The encoder is byte mode, versions 1–10, and is checked module
  for module against python-qrcode.

Implemented in `Core/Discovery`.

## 2. Network authority model

**Each phone controls its own car, and the host is the referee.**

- **Owner-authoritative cars.** Each phone simulates its own car locally with no input lag, and sends `CarStateMessage`
  (position, velocity, heading, flags, sequence, timestamp, how fast a bump is still turning it and how many pushes it
  has taken; 49 bytes) at **30 Hz**. Bots are owned and simulated by the host.
- **Host-authoritative race state.** The host decides countdown and start time, checkpoint and lap validation, finish
  order, results, item boxes, item rolls, item hits and championship points.
- **Remote cars are shown where they are probably *now*.** `RemoteCarPredictor` extrapolates from the last state by
  velocity × (age + one-way latency), capped at 250 ms, turns it on by the bump still turning it, and smooths out
  corrections over about 80 ms. Errors over 5 m snap. Being close to the truth matters more than smoothness here,
  because collisions are resolved against this position, and the bumps and leans this phone gives it show at once
  (§2.2).
- **Race start sync:** the host sends `RaceCountdownMessage` with a start time in its own clock; each phone converts it
  using its estimated clock offset, so "GO" lands at the same moment everywhere.

### 2.1 Session protocol

NGO and Unity Transport carry the connection, but the game's own messages (`Core/Net`, framed by `MessageCodec`) travel
as NGO custom messages rather than as NetworkVariables or RPCs. The formats stay engine-independent and testable, and
nothing needs NGO prefab registration. NGO only lets guests talk to the host, so the host relays car states between
guests. `HostSession` and `GuestSession` (`Core/Session`) implement the protocol below against a small
`ISessionTransport` interface, so it is unit tested without NGO.

1. **Join:** the guest connects and sends `JoinRequest` (protocol version, name). The host replies with `JoinReply`:
   accepted with a player id, or refused because the session is full, the version doesn't match, or an event is in
   progress. A refused guest is then disconnected.
2. **Roster:** the host keeps a `LobbyRoster` (lowest free player id and colour, and Ready flags) and sends the whole
   `Roster` to everyone whenever it changes. Guests send `SetReady`.
3. **Clock:** each guest sends `ClockPing` about once a second, and the host answers with `ClockPong`. `ClockSync` takes
   the offset from the fastest of the last 16 samples (NTP-style), which converts the host's countdown start time. Half
   that round trip is the one-way latency that `RemoteCarPredictor` uses.

### 2.2 Car-to-car contact (central to the game)

Contact must feel instant and fair for both drivers, even though no single machine sees both cars exactly.

1. Cars never meet in the physics engine. Remote cars are shown at their predicted positions **with no PhysX collider**,
   so they never act as immovable walls, and the cars a phone simulates (the host's own and its bots) are on a layer
   that doesn't collide with itself (`CarController.Layer`). Each physics step, a `BumpMonitor` per simulated car checks
   it against every other car, each a rectangle on the ground plane turned to its heading and a little larger than its
   drawn body (`CarModel.Footprint`): **2.6 × 1.4 m** for every garage car, and a silly vehicle's own size (§11). Cars
   step after the monitors, so both cars of a pair one phone simulates are judged on the velocities they met at.
2. When a monitor detects contact between **its car** and another, it calls `BumpResolver.Resolve(self, other)` and
   applies the result **only to its car**. The formula is antisymmetric on the ground plane, so the other car's monitor,
   on its own phone or the same one, computes the equal and opposite push for that car from its own view. In the common
   case no message is needed.
   - **Where they touch:** for a bump, a swept separating-axis test picks the face they met on (the axis they began
     overlapping on most recently); while they stay in touch, it is the side they overlap least on. The contact point is
     halfway into the overlap of the two cars' edges there.
   - **Push:** a rigid-body impulse at that point. Its first part just stops the cars' centres closing along the face:
     their approach speed, divided by the sum of each car's 1/m and how hard it is to turn about that point. The rest,
     the bounce, makes the whole (1 + restitution) × exaggeration times that, with restitution 0.5 and exaggeration 1
     for cars, so two garage cars part at half the speed they met at; it is kept between a minimum and a maximum ×
     reduced mass, so they part at 0.9 to 15 m/s (`BumpSettings`). However hard they meet, a bump stops them closing;
     only the bounce is limited. A small equal upward "pop" goes with it. m is each car's weight (§11), which every
     phone knows, with each car's footprint, from the roster and the event's rules, so both size the bump alike.
   - **Turn:** the push also turns each car by arm × push ÷ (mass × `BumpSettings.YawInertia` ×
     `Footprint.TurnResistance`, which is 1 for a garage car and grows with the square of a bigger footprint's size), at
     most `BumpSettings.MaxSpin` (5 rad/s), so the two turns keep angular momentum. Running into one corner of a car's
     tail slews it away from that side, shoving its tail sideways swings its nose toward the shove, and a square hit
     turns neither car. The turn goes into `CarState.KnockYawRate`, which turns the car's heading but not its momentum,
     so it slides off its line; it dies away (`CarTuning.KnockYawDecay`) and loosens the tyres toward drift grip while
     it lasts (`CarTuning.KnockLooseYawRate`), so the driver can catch it with the steering.
   - **Slide:** a bump also breaks the tyres loose (`CarModel.Shove`), so a car it sends sideways slides on at the speed
     the bump left it, slowing at `CarTuning.SlideDeceleration` (24 m/s², about three-quarters of braking) until grip
     catches up. Grip alone (`CarTuning.Grip`) slows a slide by 10 m/s² for each m/s of it, which would stop a car
     T-boned at 20 m/s within 2 m; it slides about 5 m instead. A shove too gentle to outrun the grip is gripped as
     before. Nothing but a bump breaks the tyres loose: leaning on a car leaves its grip alone, so no car can drive
     another sideways faster and faster, and slides off walls and slopes are gripped as before.
   - **Staying in touch:** a contact lasts while the cars keep touching, and until they have been apart for **250 ms**
     (`HitDeduplicator`), so a scrape or a shove that has them parting and meeting again is still one contact. Only its
     first touch is a bump, with its crunch, buzz, damage and fallback. After that they **lean** on each other
     (`BumpResolver.Lean`): each step, just enough push to stop them closing, with its turn but no bounce or pop, and at
     most `BumpSettings.MaxLeanPerMass` × reduced mass, more than an engine or a boost pushes with. So a car that keeps
     its foot down shoves the other along, and two scraping alongside each other rub instead of rattling off each other.
     Touching without closing starts no contact, so the bump comes when they do close.
   - **Separation:** every step two cars overlap, each is moved its share by weight of half the overlap
     (`BumpSettings.OverlapCorrection`), across the side they overlap least on, the shortest way out
     (`BumpResolver.Separation`; a squashed car stays put), even if they are closing along another. A step catches a
     fast head-on deep into each other, and they come apart within a few steps instead of staying inside each other. The
     move stops short of any wall (`CarController.Shift`), or cars piling into one against it would push it through.
   - **A remote car reacts at once:** another phone's car takes its share of a bump or a lean on its own phone, which
     this phone sees only in its states a latency later. Leaning on where it was until then, this phone's car would part
     from it faster than from a car it simulates, and shoving it along would hold this car back by more than it pushed
     the other on: a car one phone shoves along from 8 to 18.8 m/s in 2 s reached only 7.4 m/s with the phones 70 ms
     apart. So this phone shows the car taking the share it works out for it straight away (`RemoteCarPredictor.Push`).
     A bump shows until a state shows its phone has pushed the car, which counts its pushes (`CarStateMessage.Pushes`),
     however late the bump's fallback reaches it; a lean, which isn't counted, until a state sent after it arrives, by
     the latency estimate; either for at most 250 ms (`PredictionSettings.MaxPushMs`). How its driver has sped the
     shoving car up since its last state still shows only in its next, so that car reaches 13.4 m/s.
3. **Fallback:** if A detects contact that B might miss because of timing, A sends `HitMessage` with the push and turn
   for B (the turn since protocol 32); only a car on another phone needs one. B applies it unless it is already in
   contact with A (`HitDeduplicator`), so contacts are neither missed nor doubled. B clamps the push to
   `BumpMonitor.MaxFallbackPerMass` (25) × reduced mass, what two garage cars meeting head on at about 17 m/s give each
   other (and a matching pop), and the turn to the same `MaxSpin`, drops a non-finite one, ignores one from a car it
   last saw more than **8 m** away (`BumpMonitor.FallbackReach`), and takes at most one from the same car every **1.5
   s** (`BumpMonitor.FallbackCooldownMs`), by when the hardest bump has worn off. So a modified phone can't fling other
   cars off the map or spin them round and round, from afar or by bumping over and over. The cost is a second contact
   with the same car within 1.5 s that B also missed, which only A's car then feels.
4. Feel helpers that hide small disagreements: slightly larger contact footprints than the drawn cars, a short wobble or
   spin-out, crunch sound scaled by impact, screen shake, and haptics.

Accepted trade-off: after a hard hit the two phones may briefly disagree by a fraction of a metre, then converge within
a few frames.

### 2.3 Dedicated host on a server

The host can also run on a Linux machine on the same network instead of a phone, so no phone pays the cost of hosting.
It is the same session protocol with one difference: the host has no player of its own (`HostSession.Dedicated`,
`HostPlayerId` is `NoPlayer`).

- **Room leader.** Someone still has to pick the track and press Start. The **first guest in leads**; when they leave,
  the guest who has been there longest takes over. A leader whose app is away (a bot driving their car, §12) hands over
  until they're back. The host works this out from the order guests joined (player ids are reused, so they can't say it)
  and sends it in the roster (`RosterMessage.LeaderId`). On a phone host the leader is always the host's own player.
- **Settings live on the host.** The next event's settings (`LobbySettings`: mode, laps, track, rules, bot fill and
  difficulty, single event or cup, reverse grid) are kept by `HostSession` and sent to every phone
  (`LobbySettingsMessage`), on every change and to each guest as it joins, along with the cup saved on the host so the
  leader can resume it. Values from a phone are brought back into range first.
- **Commands.** The leader's phone shows the host's lobby and results buttons; each sends a `LobbyCommandMessage`
  (change settings, start, resume the saved cup, pause or unpause the cup, next event, leave the cup, back to the
  lobby). The host ignores commands from anyone else. A phone host's own buttons go through the same path
  (`HostSession.RunCommand`).
- **Starting.** The leader may start once everyone else is ready (`LobbyRoster.ReadyToStart`); pressing Start counts as
  the leader's own Ready, and a leader alone can start a practice race.
- **In the game.** `HostLobbyRules` (Core) is the host's side of the lobby on a phone host and a server alike: it
  carries out commands and runs the cup with its auto-save. `HostLobby` wires it to the session and keeps the settings
  and the save between sessions. The lobby and results screens read the settings from the session and send commands, so
  the leader's phone shows the same settings and buttons as a phone host's, and its row in the lobby list says "runs the
  room". Everyone else sees what's next ("Next: Race, 3 laps, Canyon. Rules: no damage").
- **Server mode.** Launched with `-server` (the Linux server build always is), the game skips the menus and hosts
  (`DedicatedServer`): the track screen is built without a car, camera, controls, HUD or overlay, but with every track,
  arena and car, which the host needs for bots, item hits and standings. It runs at 60 Hz, takes `-port` and `-name`
  (the name phones list it under), logs who joins, leaves and leads and each event's start and finish, and exits if
  hosting fails. If every player leaves mid-event, their cars carry on as bots; once the results are in, the server goes
  back to the lobby by itself (leaving a cup, which keeps its save), so new guests can join again.

### 2.4 TV viewer (Chromecast)

A Linux server (§2.3) can show the room's event live on a television through a Chromecast, so people waiting their turn,
or just watching, can follow it.

- **What it shows** (`ViewerScene`, `ViewerRenderer`, `Core/Viewer`): a 2D broadcast view, drawn on the server in
  software because it runs with `-nographics`. In the lobby: a QR code to join (the same `carracer://join` link a phone
  host shows), who's in and what's next. In an event: a top-down map of the track or arena (bridges drawn over the road
  they cross, Monster Jam's ramps) with every car as a dot numbered with its place, the standings beside it (laps, lives
  or points), the race clock or time left, and a big 3-2-1-GO. Then the results. Frames are 1280×720 with a 5×7 pixel
  font (with descenders) scaled up, in the car colours the phones use (`CarPalette`).
- **How it gets there:** frames go to `ffmpeg`, which makes a live HLS stream (H.264, 25 fps, 1 s segments, 3–5 s
  behind) served over HTTP on **47780/tcp**. The server finds Chromecasts with mDNS and speaks the Cast v2 protocol to
  them itself, launching Google's **Default Media Receiver** on the stream, so there's no Cast app to register. (A
  custom receiver drawing the scene on the TV itself, smoother and with less delay, may come later; the scene stays free
  of drawing details so it could be sent as data instead.)
- **Who casts:** the room leader, with a **Cast to TV** button in the lobby that lists the Chromecasts the server found
  and has Stop casting. A leader's tap takes over the TV even if something else is on it. `-cast <name>` gives the
  server a TV to cast to by itself; it, and a TV the leader picked, are cast to again at each countdown, but only while
  the TV is idle, so it never takes over something someone else is watching. Everyone else's lobby says "On TV: …". Only
  a server with `ffmpeg` offers it; phone hosts never do. The server tells every phone whether it can cast, the TVs it
  found (up to eight, by name) and how the cast is going and whether the TV plays the music (`TvStatusMessage`, on
  change and to each guest as it joins); the leader's pick, Stop, or TV music on or off goes back as a
  `CastCommandMessage`, which the host ignores from anyone else (protocol 26). The button reads "Cast to TV", "Casting
  to Den...", "On TV: Den", "TV busy: Den" or "Can't reach Den" (`TvText`); with one TV found and nothing cast, a tap
  casts straight to it (`TvCastPanel`).
- **Music:** optional (off by default; "TV music: on/off" in the leader's cast menu, or `-tv-music`). The TV plays the
  tune the phones would (`MusicChoice`), and while a TV is playing it every phone's own music fades out
  (`MusicDirector`). The build copies the tunes as files into a `Music` folder beside the server; `MusicFeed` decodes
  the wanted one with its own ffmpeg, looping, and crossfades into a new tune, the two overlapping for the phones' 0.6 s
  fade (the phones fade out first, then start the new one), at 80% of full scale. The sound reaches the stream's ffmpeg
  as raw PCM over a loopback TCP connection, paced by the clock like the frames; with the music off, or a tune missing,
  it is silence. No sound effects go to the TV; they would land seconds after the phones'.
- **On the server** (`TvViewer`, `ViewerStream`, `ViewerHttpServer`, `TvCastPlan`): Chromecasts are looked for all along
  (an mDNS query from a port of its own every 10 s, so it never competes with avahi for 5353), but ffmpeg and the HTTP
  server only run while a TV is wanted. Frames are drawn on a background thread and piped raw to ffmpeg (H.264 at 2.5
  Mbit/s, keyframes every second, silent AAC); a frame that can't be drawn in time is repeated, so the stream keeps
  time. The stream URL uses the address the TV was reached from. The HTTP server only serves bare file names from the
  stream's folder, with the CORS headers the TV's player needs.
- **Getting ffmpeg:** it is in the Docker image; with the tarball it is installed separately (`-ffmpeg <path>` for a
  non-standard place). Without it the server logs why and offers no casting.

## 3. Engine and tech stack

| Area       | Choice                                                                                                                                                    |
| ---------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Engine     | **Unity 6.3 LTS** (`6000.3.26f1`), the **Universal Render Pipeline** (§14), set up from code                                                              |
| Networking | `com.unity.netcode.gameobjects` 2.13.x, `com.unity.transport` 2.7.x                                                                                       |
| Input      | `com.unity.inputsystem` (touch + gamepad)                                                                                                                 |
| UI         | **UI Toolkit**, built from code (no UXML/USS assets) for every screen and the HUD; shapes (mini-map, meters, touch buttons) drawn with the vector painter |
| Language   | C# 9 (Unity's compiler)                                                                                                                                   |
| Licence    | Unity Personal (free while revenue and funding are under US$200k a year)                                                                                  |

### 3.1 Code layout

```
Unity/                         Unity project (GameCI projectPath)
  Assets/CarRacer/
    Core/      CarRacer.Core   engine-independent logic (noEngineReferences), .NET Standard 2.1
    Game/      CarRacer.Game   Unity runtime: MonoBehaviours, NGO wiring, UI, platform glue
    Editor/    CarRacer.Editor player settings, build script, Android manifest post-processing
    Tests/     Unity EditMode/PlayMode tests
dotnet/                        builds Core outside Unity for `dotnet test`
  CarRacer.Core/               compiles the .cs files under Unity/Assets/CarRacer/Core
  CarRacer.Core.Tests/         xUnit tests
tools/generate_unity_meta.py   deterministic .meta files for files written outside the editor
```

**Rule:** anything that can be plain C# goes in `Core` and gets `dotnet test` coverage. That covers protocol, rules,
scoring, track geometry, bot decisions and physics formulas. `Game` stays a thin layer of Unity glue. Core has its own
`Vec3`/`Vec2`; `UnityConversions` bridges them.

Player settings live in code (`ProjectConfigurator`), not hand-edited in `ProjectSettings/`.

**UI** (`Game/Ui`): each screen makes a `UiRoot` layer, a UI Toolkit document on one shared panel that is scaled so the
screen is 720 reference pixels tall (`UiMetrics`), with the built-in font set on the root so text renders without a
theme. Its `Safe` container keeps clear of notches; containers never take touches, so only real controls block the game.
`UiKit` makes elements in the house style (dark panels, 64-pixel buttons that darken as a finger lands, a yellow accent)
with font sizes from the large-text option; a layer raises `Restyle` when that option changes so its screen rebuilds.
The menus (`MainMenu`) build each page as an element tree, rebuilt when something on it changes; the session screens
(`SessionOverlay`, `CupPanel`) rebuild the lobby and results only when a signature of what they show changes, and update
the race status, countdown and item slot text every frame. The driving HUD (`RaceHud`) draws its shapes (touch buttons,
mini-map, drift meter, edge arrows) with the vector painter on one full-screen element repainted every frame, with
labels for its text and the top bar's buttons. Nothing uses IMGUI any more. Each new screen fades in from black
(`ScreenFader`, `ScreenFade`): covered for 0.05 s while it is built, then an eased 0.3 s fade, moved on by at most a 30
fps frame at a time so a slow first frame can't skip it. The cover never takes touches, and it sits under the
performance readout. With no theme, a `ScrollView` has none of its usual styles either, so `UiKit.Scroll` sets the two a
list needs: its content keeps its full height, which the view clips. Without them the content shrinks to fit and its
rows land on top of each other instead of scrolling.

## 4. Driving model

- **Sphere-based arcade car** (Mario Kart style). The physics body is a single rolling sphere rigidbody. The visible car
  follows it, steers by turning its heading, and tilts and leans for show. It almost never flips or snags, behaves the
  same at 30 and 60 fps, and gives simple, predictable collisions.

- **Fixed 50 Hz physics on every device.** A 30 fps phone drives identically to a 120 Hz one.

- **Drift and boost:** hold drift through a corner to charge, release for a boost (charge meter on the HUD).

- **Car stats** (`CarStats`): each garage body has a 1–5 rating for top speed, steering and acceleration, and every
  body's three add up to 9, so each trades one strength for another and none is better overall. A 3 is the base tuning;
  each step either side changes top speed by 4%, turn rate by 7% and acceleration by 10%, so the extremes are about ±8%
  top speed, ±14% turn rate and ±20% acceleration. Mass, grip, drifting and boosts are the same for every garage body;
  only the silly vehicles (§11) weigh more or less, and with car stats off they weigh the same as everyone too. The
  ratings are applied where the car is simulated (its owner's phone, or the host for a bot), including when a car
  changes body in the lobby, and shown as bars in the garage and the lobby's car picker.

- **Damage** (`CarDamage`, races and practice; off in the lobby and the arenas, which have their own rules): a 0–100%
  meter kept where the car is simulated (its owner's phone, or the host for a bot).

  - **What damages a car:** a bump with another car does 2–12% by how hard it was (the same range `BumpSettings` uses),
    as `BumpMonitor` resolved it, but none to a car in the pit lane (§13); a wall hit does 3–20% by the speed straight
    into the wall, from 6 m/s up to 26 m/s, so scraping along a wall is free; an item hit that lands does 25% (a
    Shield's soak costs nothing).
  - **What damage does:** it takes away up to 30% of top speed, acceleration and turn rate (`CarModel.Step`'s
    performance factor; boosts still add their full speed). At 100% the car is **wrecked**: it gets no input and slides
    to a stop, with "Wrecked! n" on its phone, a bang, and heavy smoke, then after 2 s it is mended where it stands, so
    a wreck costs time, not position. Nothing more lands on a wreck, and a wreck can't use its item (it keeps it for
    later).
  - **Mending:** after 3 s without a hit, damage mends at 5% a second. A race start or a respawn mends it. With **pit
    stops** on (§11, §13) only the pit crew mend it: it doesn't mend by itself, and a wreck comes back patched up to 50%
    rather than mended.
  - **Showing it:** the top bar shows "Damage n%". Every phone sees smoke from damaged cars (light from 33%, heavy from
    67% or while wrecked; how it looks is in §13 Art), carried in the car state's spare flag bits (`DamageFlags`:
    `Wrecked`, `SmokeLight`, `SmokeHeavy`), so the message keeps its size.

  | Body             | Top speed | Steering | Acceleration |
  | ---------------- | --------- | -------- | ------------ |
  | Race             | 4         | 3        | 2            |
  | Race future      | 5         | 2        | 2            |
  | Sedan sports     | 3         | 3        | 3            |
  | Hatchback sports | 2         | 5        | 2            |
  | SUV luxury       | 3         | 2        | 4            |
  | Van              | 2         | 3        | 4            |
  | Sedan            | 3         | 4        | 2            |
  | SUV              | 2         | 2        | 5            |
  | Taxi             | 4         | 2        | 3            |
  | Pickup           | 4         | 1        | 4            |
  | Delivery truck   | 1         | 3        | 5            |
  | Kart             | 2         | 4        | 3            |
  | Police car       | 4         | 4        | 1            |
  | Ambulance        | 3         | 1        | 5            |
  | Fire truck       | 5         | 1        | 3            |

## 5. Controls

- **Landscape only**, safe-area aware.
- **Left half of the screen: analog steering** (the right half, left-handed; see Accessibility). Touch anywhere and drag
  left or right; the centre is wherever the thumb first lands, and dragging past full lock drags it along. A **gauge**
  under the thumb shows the steering (`RaceHud`): a bar from full left lock to full right at the thumb's height, a tick
  at straight ahead, the steer filled in yellow once past the 6% dead zone and a knob under the thumb.
- **Steering sensitivity** (Settings, "Sensitivity" beside tilt steering; `SteeringSensitivity`): Low, Normal (the
  default) or High. For full lock the thumb drags 0.8, 0.6 or 0.45 inches and, with tilt steering, the phone turns 40°,
  30° or 22.5°; tilt's dead zone stays 3°. Every step still reaches full lock, so none limits how hard the car turns,
  and a gamepad's stick is left alone, since its full lock is the end of its travel. The choice is remembered.
- **Right half:** large **Drift** and **Brake/Reverse** buttons; item use is also on the right.
- **Auto-accelerate on by default** (settings toggle).
- **Tilt steering** is optional in settings (off by default; `TiltSteering`): turn the phone like a steering wheel, full
  lock at 30° (at Normal sensitivity), with 3° of dead zone and straight ahead while the phone lies flat. It reads
  gravity in screen axes, so either landscape way round works, and it is one more device: the strongest steer wins, so
  the left thumb can still correct it.
- **Gamepad support** through the Input System: left stick steers, A or the right trigger accelerates, B or the left
  trigger brakes, either shoulder drifts, Y or X uses the item, and clicking the left stick looks back. The keyboard
  (arrows/WASD, Space to drift, E to use the item, Q to look back) works too, for testing in the editor. All devices
  work at once; the strongest steer wins and braking overrides accelerating (`DriverInput`).
- With auto-accelerate off, a **Gas** button joins Drift and Brake on the right. A steering thumb keeps steering until
  it lifts. Any other finger presses whichever button it is over (the nearest, where reaches overlap), so a thumb can
  rock from Brake to Gas; over empty screen it keeps its last button, so slipping off doesn't let go (`TouchControls`).
- In an event with items (`EventRules.ItemsIn`: a race with the Items rule on, or Battle) an **Item** button, labelled
  with the item held, sits above Brake. Only a finger that lands on it uses the item, once per tap; a finger sliding
  across it never does. Monster Jam and a race with items off have no Item button.
- On a track a **Look back** button sits in the top-left corner, below the HUD's text. Like Item, only a finger that
  lands on it presses it, and it holds until that finger lifts.
- **How to drive:** the first time on the track, a panel of tips (`DrivingTips`) explains steering, braking (or Gas),
  drifting for a boost, items, Look back and bumping, worded for this phone's setup: which side steers, tilt and
  auto-accelerate. It stays until "Got it", sits over the lobby, and doesn't stop the car being driven underneath.
  Settings → "Driving tips" brings it back.
- **Haptics** on hits, boosts and item impacts (`HapticPatterns`): a bump's pulse grows with how hard it was (20–70 ms),
  a boost's with its tier, a gorilla's hammer squashing the car is a long, hard thump (150 ms), and pulses closer than
  80 ms are dropped so a scrape doesn't buzz. They can be turned off, and the choice is remembered.
- **Accessibility** (Settings → Accessibility, `Accessibility`; each applies at once and is remembered):
  - **Left-handed controls:** the whole layout mirrors: buttons on the left, the right half steers, and Look back in the
    top-right corner. The HUD's mini-map, position and lap move to the top left to make room.
  - **Large controls:** buttons up to 25% bigger (`TouchControlLayout.LargeButtonScale`), as far as Brake and Item still
    fit one above the other; on a phone held sideways that is about 15–20%.
  - **Large text:** menu, lobby and HUD text 20% bigger.
  - **Reduced motion:** see §6.

## 6. Camera and HUD

- **Races:** chase camera that rises and widens its field of view with speed.
  - **Edge-of-screen indicators** for nearby cars behind or beside you (`HudIndicators`): a coloured arrow at the
    screen's edge, pointing at each car within 25 m that is more than 50° off straight ahead, growing to full size at 4
    m. Hidden in arenas, whose camera shows everyone.
  - An **incoming-missile warning**: a flashing "Missile!" and a red arrow towards it while a Missile chasing you is
    within 80 m. The host's projectile updates say whom each Missile chases.
  - A **rear-view glance**: while Look back is held, the camera cuts to the chase framing turned round, in front of the
    car looking back past it (`ChaseCameraRig.RearView`), and cuts back on release. The edge arrows follow the way the
    camera faces.
- **Arenas:** high angled overhead camera following your car, so everyone is visible (`OverheadCameraRig`: 30 m up and
  20 m back, never turning, its focus pulled a third of the way towards the arena's centre). The arena HUD shows your
  lives (Battle) or your place once out, how many are left, and Battle's clock; the track's mini-map and "Wrong way!"
  are hidden.
- HUD: position (2nd/6), lap (2/3), item slot (top centre), mini-map with coloured dots, drift charge meter, countdown,
  "Wrong way!" (`WrongWayDetector`: sustained reverse for 1 s, with hysteresis).
- **Nothing is told by colour alone:** the drift meter names its tier ("DRIFT", "BOOST 1–3") as well as colouring it,
  and your mini-map dot has a white ring.
- **Reduced motion** (accessibility): the chase camera keeps its resting distance, height and field of view at every
  speed (`ChaseCameraSettings.WithReducedMotion`), the car body doesn't lean in turns (the drift swing stays, as it
  shows the slide), and the Missile warning stays up instead of flashing.

## 7. Game modes

| Mode             | Summary                                                                                                             |
| ---------------- | ------------------------------------------------------------------------------------------------------------------- |
| **Race**         | 3 laps by default. First across the line wins; the rest get a timer, then DNF in current order.                     |
| **Battle**       | Item-based arena mode.                                                                                              |
| **Monster Jam**  | Everyone drives a monster truck in a stunt stadium; most points for air time and crushes in 2 minutes wins.         |
| **Tag**          | One car is It and passes it on by bumping another, round the streets of a city; least time as It in 3 minutes wins. |
| **Reverse Tag**  | Tag the other way round: everyone chases It, and bumping It takes it; most time as It in 3 minutes wins.            |
| **Championship** | A cup of races and arena events with points (§10).                                                                  |
| **Practice**     | Offline: the host code runs alone with bots. Time trials.                                                           |
| **Demo**         | Offline: bots race each other with nobody driving, one race after another, to show the game off (§7.3).             |

### 7.0 Arena rules (host side)

Sumo (a floating platform that shrank until one car was left on it) was dropped: the kids didn't enjoy it. Its
`GameMode` value, 1, stays unused, and a saved or received 1 is read as a race.

- **Battle** (`BattleRules`): a walled bowl 35 m in radius. Everyone starts with 3 lives; each item hit that lands (a
  Shield still soaks one up) costs a life, and bumps cost nothing. The last car with lives left wins; after 3 minutes
  the most lives wins. Twelve item boxes: eight halfway out and four round the centre.
- **Monster Jam:** a walled dirt stadium 45 m in radius with four kicker ramps round a ring halfway out, each facing
  along it, and a spine (two ramps back to back) in the middle (`ArenaLayout.MonsterRamps`). Every car becomes a monster
  truck: its own body raised on wheels 2.2 times the size (`MonsterTruck`, built from the same model, so the paint still
  works), with big-air handling (gravity eased by 4 m/s² in the air) and heavy hits (bumps 2.4 times as dramatic as
  cars'). Scoring: a jump of 0.4 s or more scores 1 point per 0.1 s in the air (up to 6 s), and a crush scores 25:
  coming down on a truck from 0.6 m or more above it, or meeting it at a closing speed of 9 m/s or more while doing more
  of the closing (`MonsterRules.IsCrush`, so of the two phones that see a touch, only one counts it). The most points
  after 2 minutes wins; ties keep the order players joined. No items.
  - **Who scores:** each phone times its own truck's jumps and spots its own crushes, as it reports its own checkpoints,
    and sends them (`StuntMessage`); the host keeps the score (`StuntTracker`) and only believes what fits: no more air
    than time has passed since that player's last landing, give or take 0.5 s for reports crossing the network unevenly
    (air taken from that slack comes out of the next jump's time, so it never adds up), a crush only on a truck the host
    sees within 6 m, and not the same truck by the same attacker again within 1.5 s. Bots' stunts come from the host
    directly.
  - **Standings and results** carry each player's points (`Points`, protocol 25).
  - **Bots** (`MonsterBotDriver`) work round the ramps in turn, lining up behind each and launching off it flat out, ram
    any rival right in front of them, and turn back from the wall.
  - **In the game:** the lobby offers it as a third mode ("Monster Jam"). The stadium sits south-east of the track scene
    (`ArenaVenues`: dirt floor, a 3 m wall, wedge ramps with colliders). From the countdown to the results every car is
    drawn as a truck (`CarBodies` builds and shares a truck mesh per body) and goes back to a car in the lobby. The
    phone's own truck and the host's bots get the truck handling (`CarController.MonsterTruck`), report landings
    (`Landed`) and, through their bump monitors, the trucks they touch, and the trucks' bumps use the heavier
    exaggeration. The chase camera stays on, to see the jumps; the mini-map and wrong-way warning are hidden. The HUD
    shows place, points and the time left, a scored stunt pops up ("Big air! +12", "Crush! +25"), and the results show
    points.
- **Tag:** one car is **It**, and the first touch of any contact between It and another car (a bump, §2.2, whoever did
  the closing) makes that car It. The event lasts 3 minutes and the least time as It wins; ties keep the order players
  joined. There are no items, so no Item button (§5).
  - **Start:** the host draws who starts as It at random, bots included, and puts them on pole (`HostRace`), so every
    phone knows from the countdown's grid order and the countdown can say "Sam is It". It starts in the city's plaza and
    the runners at junctions round its edge, and It is held still for 3 s after GO while they scatter
    (`TagRules.StartHoldMs`). Time as It counts from when It is let go.
  - **After a tag** the new It can't tag anyone for 2 s (`TagRules.CooldownMs`), shown as "Tag in 2…1" on its phone (as
    the hold is at the start) and a dark light bar, so it can't tag straight back or flick It round a pile-up.
  - **Speed edge:** while It, a car's top speed and acceleration are 10% more than its own (`TagRules.ItSpeedFactor`,
    `EventCars.SpeedEdge`), so a chase between equal cars can end. Each phone gives it to its own car and the host to
    its bots, as each holds It at the start (`EventCars.HeldAtStart`).
  - **Who tags:** either phone of a touch reports it: a guest by the reliable `HitMessage` it already sends the host for
    every bump with another car (§2.2), and the host its own car's and its bots'. The host's `TagTracker` takes the
    first report it believes, judging by its own It rather than a phone's: one of the two cars is It, the host sees them
    within 6 m, and It is free to tag (let go at the start, and out of its cooldown). A second report of the same touch
    lands in the cooldown. The host tells everyone (`TaggedMessage`, reliable: the new It, who tagged it and when), and
    standings and results carry each player's time as It (standings in `Points`, to the tenth of a second; results in
    `RaceTimeMs`). Protocol 42.
  - **Too few cars:** with fewer than two cars Tag has nobody to chase, so a host alone with bots off gets bots to 4
    (`TagRules.BotFill`).
  - **The cities** (`CityCatalog`, each a `CityLayout` generated like the arenas): a grid of blocks with 14 m streets
    between and round them, some blocks plazas with a fountain to circle and some with a 6 m alley through the middle,
    along X or along Z; a layout refuses a plaza or alley off its grid, a block given both and a city with no plaza.
    **Downtown**, south of the track scene, has 3×3 blocks 30 m square, 146 m across, the middle one a plaza and an
    alley through each block either side of it, on the fountain's line. **Old Town**, north of the oval, has 4×4 blocks
    30 m square, 190 m across, for more streets to dodge down: two plazas on a diagonal and four alleys turning round
    them like a pinwheel, each leading towards a plaza. **Uptown**, north of Old Town, has 3×3 long blocks 48 m along X
    and 30 m along Z, 200 m by 146 m, so its streets along X are long and fast: a plaza in the middle, an alley along Z
    through the block either side of it and one along X through two corners. Each has its own look (`CityLook`), so a
    player knows at a glance which one they are in: tints over its asphalt, its paving and its buildings' texture, and
    over the sun, the ambient light, the haze and the sky, with a sun height of its own, which `Daylight.InCity` sets
    while the city is drawn. Downtown keeps the tracks' afternoon; Old Town is warm brick and sandstone at golden hour,
    its sun 20° up, so the sky turns to sunset and the shadows are long; and Uptown is cool blue glass and pale concrete
    under a white sun 62° up. The TV's map tints the city's streets, pavements and buildings the same way. Shops and
    offices of two to four storeys, and towers of seven to thirteen in the city's share (`CityLayout.TowerShare`: none
    in Old Town, a fifth Downtown and half Uptown), from Kenney's City Kit (Commercial) (`CityScenery`) stand in rows
    inside a 3 m pavement round each block, shopfronts to the street: on a block a row along each side, each taking the
    corner ahead of it, round a hidden courtyard; beside an alley one row facing the street. A row's buildings, scaled
    to 2.9 m storeys, stand side by side, any length left over pooled into gaps of 2.5 m or more for a car to squeeze
    through, or one gap if there's less, and they are baked a block to a mesh, so a camera in one street doesn't draw
    the far side of the city. Each building on a block collides as the box round it, so a car can squeeze through a gap
    between two wide enough for it, onto the paving behind, a courtyard's included. A gap of 2 m or more that leads
    somewhere is a dead-end way on the bots' map, from the street's middle to the courtyard or just short of the alley
    behind (`CityLayout.AddGaps`): a bot takes one only to chase a car down it, crawls in at 4 m/s straight at the car,
    and backs out straight. A car counts as down a gap only once it has turned in off the street, and bots go after a
    car they can reach before one they can't. Through-gaps into an alley are left off: the turn into it is too tight for
    a bot. The outer street is fenced with a track's barrier, and a car that still gets past it is put back at rest on
    the street just inside (`CityLayout.BackInside`), as it would be stuck out there. Beyond it stand rows of fronts
    facing in, a street's length to a mesh. Each fountain is a stone basin brimming with water round a column and a
    bowl, solid as a wall. Every city (`CityVenue`) is built in the scene, and only the one Tag is in is drawn, only
    during Tag: elsewhere it would cost frames wherever a track can see it. The ground (`CityMeshBuilder`) is flat:
    asphalt, paving and kerbs meet edge to edge, so a car mounts a pavement without a bump, and every street between
    junctions has a dashed centre line and a zebra crossing at each end. It starts south of the first plaza's fountain
    facing the street, and the runners at the junctions round the edge, the corners first, each facing clockwise along
    the outer street. Bots drive by a map of the city (`CityLayout.Nodes` and `Roads`): the junctions, the alleys'
    mouths, the middles of each plaza's sides and the gaps' mouths and ends, joined by the streets, the alleys, a way
    across each corner of a plaza and the ways into the gaps.
  - **In the game:** the lobby offers it as a fourth mode, after Monster Jam, with the hint "Bump a car to make it It.
    Least time as It after 3 minutes wins." and a City button stepping through the cities (`LobbySettings.City`,
    remembered on the host's phone). The countdown carries the city to every phone (`RaceCountdownMessage.City`,
    protocol 43), and the lobby's next event and the TV's title name it ("Tag in Old Town"). The chase camera, with Look
    back. It carries a flashing red-and-blue light bar on its roof and a tall red beam that shows over the rooftops
    (`TagBeacon`), with a siren that fades with distance; with reduced motion the lights glow steadily. The HUD shows
    place, time as It and the time left, "You're It", "Tag in 2" or "Runner" in the item slot, a city mini-map with It's
    dot ringed, the edge arrows and "You're It!" or "Tagged Sam!" for the two cars of a tag (with a thump for the one
    tagged) and "Sam is It" for everyone else. Bots route along the streets (§9): It chases the runner nearest by road,
    and a runner cruises until It is within about 40 m, then turns at each junction for the way furthest from It. A
    dropped or backgrounded player's car is driven by a bot as in any event, still It if it was, and its time as It
    counts for that player. Tag stays out of the cups, and Car stats and Vehicles apply as in any event. The TV shows
    the city from above with It ringed and each standing's time as It, and Tag has its own tune (`MusicChoice.City`).
- **Reverse Tag** (`GameMode.ReverseTag`): Tag the other way round, in the same cities by the same touches, cooldown,
  bot fill and clock, but being It is good: the others chase It, the first touch of any contact between It and another
  car makes that car It, and the **most** time as It wins (`TagTracker`'s `mostWins`). Everything Tag does that isn't
  said otherwise here, it does too (`TagRules.IsTag`).
  - **Start:** It is drawn and starts in the plaza as in Tag, but the chasers are held at their junctions for the 3 s
    instead (`EventCars.HeldAtStart`), so It gets away first. Time as It counts from when the chasers are let go.
  - **Handicap:** It's top speed and acceleration are 10% **less** than its own (`TagRules.ReverseItSpeedFactor`), so
    the pack can catch it. After a touch the new It is safe for the 2 s cooldown, so It isn't snatched straight back.
  - **In the game:** the lobby offers it as a fifth mode, after Tag, with the hint "Bump It to take it. Most time as It
    after 3 minutes wins." and the same City button; the lobby's next event and the TV's title read "Reverse Tag in Old
    Town". The HUD's item slot says "You're It", "Safe 2" while It can't be taken, or "Chaser". The pop-ups are "You're
    It!" for the car that took It, "Sam took It!" for the one it was taken from (with the thump, as it is the one that
    lost out) and "Sam is It" for everyone else. The beacon, siren, mini-map, TV view and city tune are Tag's. Bots swap
    roles: It runs from the chaser nearest by road once one is within 40 m, cruising otherwise, and a chaser drives as
    Tag's It does after its one quarry (§9). Like Tag it stays out of the cups. Protocol 44.
- **Placings** (`EliminationTracker`): survivors first (most lives first), then everyone else in reverse order of going
  out, each with the time they lasted. An event with one player lasts until they are out.
- **Start:** cars start evenly round a circle at 70% of the arena's radius, facing the centre.
- **Referee** (`HostRace` in Battle mode): the countdown carries the mode. The game reports each item hit that lands, a
  spin-out or a flat tyre (`ReportItemHit`), which costs a life, so a hit the Shield soaks up costs nothing. Standings
  reuse the race message: `LapsCompleted` carries lives and `FinishPosition` a place once out. Results carry how long
  each player lasted as the race time.
- **Venues** (`ArenaLayout`, `ArenaVenues`): the Battle bowl sits at ground level in the track scene, far enough off its
  end that nothing overlaps. The bowl's and the Monster Jam stadium's walls collide 5 m higher than they are drawn, an
  invisible fence on each as on the tracks' walls (§13). The Battle item boxes share the track's box list; each event
  only reaches its own. The host picks the mode in the lobby (remembered). Out players lose their controls. Each item
  hit that lands goes to the referee from the phone whose car it lands on, as only that phone knows whether its Shield
  was up: a guest sends `ItemHitTaken` (reliable; the host takes it only for the sender's own car), the host reports its
  own car's and its bots', which an `ArenaBotDriver` drives in arenas. Every hit counts, so a second Nails hit on a car
  still on its flat costs another life.

### 7.1 Race rules (`RaceTracker`, host side)

- Checkpoints are evenly spaced; **checkpoint 0 is the start/finish line** and the **grid sits behind it**.
- A car must cross 0, then 1…N-1, then 0 again to complete a lap. Reports must arrive **strictly in order**; anything
  else is ignored, which stops shortcuts, reversing over the line and duplicate triggers. Guests run the same rule
  locally and only report the expected next checkpoint.
- Standings = finished racers by finishing position, then checkpoints passed + fraction towards the next checkpoint
  (from track geometry).

### 7.2 Race flow (`HostRace`, `GuestRace`, `CheckpointDetector`)

1. **Start:** the host taps Start. `RaceCountdown` gives a start time 3.5 s ahead in the host's clock: 0.5 s for the
   message to arrive, then the 3-2-1. Each guest converts it with `ClockSync`. Joining closes until the lobby reopens.
2. **Racing:** each phone's `CheckpointDetector` watches its own car cross the next gate (forwards, between the road
   edges plus 2 m, and across the pit lane beside the line) and reports it. The host's `RaceTracker` validates the
   order. A guest's race time is capped at the time that has actually passed on the host. The host broadcasts standings
   (order, laps, finish positions) twice a second, and announces each finisher.
3. **End:** when everyone has finished, or **30 s after the winner**, the host places the rest by race order as DNF and
   sends `RaceResults`.
4. **Rematch:** the host returns everyone to the same lobby (`ReturnToLobby`). Ready is cleared and joining reopens.

### 7.3 Demo (`DemoReel`, `DemoDirector`, `DemoOverlay`)

The main menu's **Demo** button, beside Practice, watches bots race with nobody driving: to show the game to someone, or
to leave running on a phone on a stand.

- **Offline host.** It runs the host code with no player of its own, as a server does (§2.3), but starts no network and
  announces nothing (`NetworkSession.StartDemo`), so nobody can find or join it. The races are ordinary hosted races, so
  the bots, items, bumps, damage and results are the game's own. It has no lobby: `DemoReel` (Core) stands in for
  `HostLobbyRules`, so nothing it sets is saved over the settings this phone hosts with.
- **The races.** Each is 2 laps by the default rules, with the grid full of six Hard bots, who race closest. The first
  is on a track picked at random and each after it on the next track along, going round them all. A race starts as soon
  as the last one's results have been up for 6 s.
- **The camera** is the chase camera on one car, from the pole sitter at the start, and every 8 s cuts to the car behind
  it in the race order, back to the leader after the last.
- **On screen** (`DemoOverlay`): "Demo" and the race ("Race, 2 laps, Canyon Hairpins") in the top-left corner, the
  watched car's colour and name with its place and lap in the top right, the 3-2-1-GO and each race's results. There are
  no controls, driving HUD or tips. A tap anywhere goes back to the menu, as a line at the bottom says.

## 8. Items

Ten items: **Boost**, **Shield**, **Shockwave** (radial bump), **Homing missile**, **Oil slick / mine** (dropped
hazard), **Bouncing bomb** (lobbed projectile), **Lightning** (strikes every car ahead), **Fake box** (a hazard that
looks like an item box), **Seeker** (hunts the leader) and **Nails** (a dropped hazard that pops a tyre). How their
effects look is in §13 Art (**Item effects**).

| Who             | Responsibility                                                                                                                                                                                                            |
| --------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Host            | Item box pickups (first to arrive), rolls (with catch-up weighting so players further back get better items), spawning and moving projectiles and hazards, **every hit decision** (projectile, hazard, shockwave radius). |
| Firing phone    | Plays launch effects and sound immediately so it feels instant.                                                                                                                                                           |
| Victim phone    | Applies spin-out (or a flat tyre) and knock-back when the host's hit arrives (`HitMessage` naming its `Item`), through the same force path as bumps.                                                                      |
| Self-only items | Boost and Shield apply **locally at once**; the host is told afterwards.                                                                                                                                                  |

- **Messages** (`HostItems`, `GuestItems`): the owner sends `ItemBoxClaim` and hides the box at once; the host answers
  everyone with `ItemBoxTaken` (who, which item, respawn time in the host's clock). The owner sends `ItemUsed` and shows
  the effect at once; the host checks the player held that item, stamps the time and relays it to everyone. A claim the
  host never answers stops blocking new claims after 1 s. A new race puts every box back and empties every slot.
- **Boost** adds 12 m/s of top speed for 1.8 s, a little more than a top-tier drift boost, through the same path
  (`CarModel.Boost`). **Shield** lasts 8 s and soaks up the first item hit (`Shield`); other phones see it from the
  `Shielded` car-state flag, as a bubble, and a boost of any kind from the `Boosting` flag, as a flame.
- **Item hits** (`ItemEffects`, decided in `HostItems`): a **Shockwave** hits every other car within 9 m, pushing it
  straight away. Like every blast (`ItemEffects.Blast`), it pushes hardest right by its centre, 14 m/s, and falls off
  evenly to 40% of that at its reach, as a blast weakens spreading out, and it throws the car up: with the small pop at
  its reach, and 4 m/s faster right by its centre, about a metre into the air. An **Oil slick** lands 3 m behind its
  dropper, is harmless for 0.5 s, lasts 20 s and catches the first car on it (its dropper too), then is gone. The host
  tells everyone with `HazardGone`, and slicks that time out are removed everywhere without a message. Each relayed
  `ItemUsed` carries a host-assigned effect id for this. A hit reaches its victim as a `HitMessage` naming the item that
  hit: it does nothing to a car in the pit lane (§13), a raised Shield soaks it up, otherwise the car takes the push
  plus at least the pop and **spins out** for 1 s (no control; its slide dies away; `CarModel.SpinOut`). The spin makes
  one full turn and leaves the car facing the way it was, but one time in four (a roll on the phone that owns the car,
  as for Nails) it makes half a turn more and leaves the car the wrong way round. A hit while spinning adds its turns to
  those left and starts the 1 s again, so two wrong-way hits in one spin put the car back the right way. Oil doesn't
  spin a car out: its tyres **slip** for 1.5 s (`CarModel.Slip`). They push the car no harder than 3 m/s² any way, a
  tenth of its brakes, keep 15% of their steering, and turning the car no longer turns its momentum with it, so it
  skates on the way it was going, slewing round at 1 rad/s to a side its phone picks at random. The slew dies away only
  as fast as its steering, so it turns about 50° unless the driver steers against it. When the oil wears off, the car's
  slide wears off as a bump's does (§2.2).
- **Lightning** strikes every car ahead of its user in the latest standings at once, wherever they are, leaving alone
  any that have finished (or are out of an arena): each gets the pop and the spin-out (a Shield still blocks it, and so
  does the pit lane, §13). The leader's Lightning strikes nobody. Every phone hears it at full volume, as it reaches
  everyone ahead, and draws a bolt onto each car ahead in its own latest standings, which are at most half a second
  behind the host's.
- **Fake box** drops behind like an Oil slick (3 m back, harmless for 0.5 s, gone after 20 s or once it catches a car,
  its dropper included) but is drawn as a spinning item box, a shade more orange than the real ones, and catches a car
  at a real box's reach (1.6 m). It goes off right under the car, throwing it up as a blast does, then the spin-out, and
  every phone sees it explode, the host when it decides the catch and guests from its `HazardGone`
  (`IItemView.HazardCaught`).
- **Nails** drop behind like an Oil slick (3 m back, harmless for 0.5 s, gone after 20 s or once they catch a car, their
  dropper included, at oil's 2 m reach) and are drawn as a scatter of steel nails. They don't spin a car out: they pop a
  tyre at once (`CarModel.PopTyre`), on a side the victim's phone picks at random. For 5 s the car limps on the flat: it
  has 60% of its top speed, acceleration and turn rate on top of any damage, and it pulls towards the flat as if steered
  30% of the way there, so the driver has to steer against it. Its phone shows "Flat tyre! n", and every phone sees the
  body sag onto that side, from the car state's `FlatLeft` and `FlatRight` flags. The hit also does an item hit's
  damage, and a Shield blocks it like any other. Oil slicks, Fake boxes and Nails are all hazards in `HazardField`
  (`ItemEffects.IsDropped`).
- **Seeker** chases the leader among the cars still racing (the leader's own goes for the next car): 55 m/s, turning at
  up to 360°/s, for up to 14 s (long enough to catch a leader half a lap ahead along the road of the longest track),
  flying past every other car. On reaching its target it blows up, hitting every car within 5 m of the target but its
  owner's, away from the blast: 12 m/s right by it. Its target gets the same "Missile!" warning and arrow as for a
  Missile.
- **Missiles and Bombs** (`ProjectileRules`) are simulated only by the host, which sends their positions 20 times a
  second (`Projectiles`) and says when each is gone and where it ended (`HazardGone`), so guests show the bang even when
  it ends before any position update. A **Missile** starts 2.5 m ahead and flies at 40 m/s, turning at up to 220°/s
  towards the car one place ahead in the standings (on along the road if fired by the leader). It hits the first car it
  reaches, blowing up right by it, which pushes it 10 m/s along its flight and throws it up as a blast's centre does, or
  runs out after 5 s. A **Bomb** is lobbed forwards (14 m/s on top of the car's speed, 9 m/s up), bounces, and goes off
  when it meets a car (its thrower only after 0.5 s) or after 2.5 s, hitting everyone within 6 m, the thrower included,
  12 m/s right by it.
- **Nothing flies off the track** (`ProjectileCourse`): in a race, Missiles, Seekers and Bombs keep to the road between
  its walls, and in Battle to the bowl's floor. They ride over the ground under them as high as a car's middle (0.6 m),
  so up and down hills and banking, and never more than 1 m at a time, so none skips past a wall. A Bomb bounces off a
  wall as off the ground, keeping half its speed into it. A Missile or Seeker slides along a wall it meets, and on a
  track it follows the road rather than cut across the infield to its target: it steers for the middle of the road 12 m
  on, the shorter way round to its target, until the target is within 20 m along the road, and then straight for it. The
  road is the nearest in 3D, so under or over a bridge each keeps to its own. The pit lane isn't part of it: one fired
  from the lane starts on the road beside it.
- **One item slot.** A player holding an item drives through boxes without taking them, leaving them for others
  (`ItemSlots`).
- **Boxes** (`ItemBoxField`): rows from the track definition, four across the road. A car's owner notices it has touched
  a box (centres within 1.6 m) and claims it; the host grants the first claim on a box that is still up and tells
  everyone. A taken box comes back after 3 s.
- **Catch-up rolls** (`ItemRoll`): the odds are interpolated between a leader's table (mostly Shield, Oil slick, Nails
  and Fake box; never a Missile, Lightning or Seeker) and last place's (mostly Boost, Missile and Shockwave, with a rare
  Lightning or Seeker; never Oil, Nails or a Fake box) by how far back the player is. A lone racer rolls from the
  mid-pack odds, where every item can turn up.

## 9. Bots

- The host chooses bot fill (**off / up to 4 / up to 6**) and **difficulty** in the lobby.
- Bots run **on the host** as host-owned cars, using the same network path, bumping and items as players.
- **In the roster** (`LobbyRoster.AddBot`, `HostSession.AddBotsForEvent`): when the host starts a race, bots are added
  until there are as many cars as the bot fill (never past a full session), so a bot never takes a place a friend could
  join into. They get the next free id and colour and a name (Turbo, Sprocket, Nitro…), are always ready, and are marked
  `IsBot` in the roster so every phone shows "(bot)". They leave again when the lobby reopens. The host reports their
  checkpoints (`HostRace.ReportBotCheckpoint`) and claims and uses their items (`HostItems.*ForBot`), and an item hit
  aimed at a bot stays on the host (`HostSession.BotHitReceived`).
- **On the track** (`BotCars`, host only): each bot gets a real car, with physics and walls like anyone's (no haptics),
  driven by its `BotDriver`. The host lines it up on its grid slot and holds it through the countdown, reports its
  checkpoints, picks up and uses its items, bumps it off the other cars (other phones', the host's own and the other
  bots) with a `BumpMonitor` per bot, applies item hits through its own `Shield`, and sends its state at 30 Hz with
  `BotControlled`. Other phones see bots as ordinary remote cars. The lobby's **Bots** button cycles off / fill to 4 /
  fill to 6, with Very easy / Easy / Normal / Hard beside it; both are remembered.
- Behaviour: follow the racing line generated from track data, avoid walls, ram nearby rivals, use items
  opportunistically. In arenas, chase opponents and avoid edges.
- **Arena driving** (`ArenaBotDriver`): a bot hunts the nearest rival or, alone, circles the middle. Within 3 m plus 0.5
  s of travel of the edge it turns for the centre, lifting off if heading outwards. Its top speed is capped at 0.6 m/s
  per metre of arena radius.
- **Tag driving** (`TagBotDriver`, `CityRoutes`): a bot drives the city's map (§7.0) by the shortest ways between its
  nodes, keeping to the middle of the road and steering for a spot 0.5 s of travel ahead (5 to 12 m), carried on round
  the corner, so it lines up with an alley rather than cut a building's corner. It never turns back at a junction except
  at a dead end, so a chaser goes round the block. It slows for each turn as on the track, taking a right angle between
  streets at a 9 m radius and tighter where an alley meets it, by the square of how much narrower the alley is: about
  1.7 m into a 6 m one, as a narrow way leaves less room to swing wide going in and to straighten coming out. At a
  junction it takes only a way whose turn it can still brake for, or the gentlest when it can brake for none, as it can
  after going straight for a runner. On half its brakes it keeps slow enough to be down to 9 m/s, slow enough to turn
  away, 4 m short of anything straight ahead. As It it chases the runner nearest by road (`CityRoutes.Apart`) with its
  10% edge, and goes straight for one within 25 m and about 30° of straight ahead with 5 m clear between them, a car's
  width and room to spare as it steers round to the runner. A runner cruises at 70% of its top speed, turning at random,
  until It is within 40 m as the crow flies, then drives flat out, turning at each junction for the way furthest by road
  from It. In Reverse Tag the roles swap: It runs from the chaser nearest by road as a runner runs from It, and each
  chaser chases It as Tag's It chases a runner. A bot that has wanted to go but stayed under 1 m/s for 1.5 s backs off
  for 1 s and finds its way again. It takes the road it is on, the one most nearly along its heading within half the
  road's width of it, or of a street and its pavement. An alley ends in the middle of the street it opens onto, so a car
  in the street by its mouth, or on the pavement across it, is on the street. A bot slow enough to turn its tightest (6
  m/s, a 2.3 m radius) that has more than a radian to turn checks the way round first: at full lock until it faces the
  spot it steers for, then straight to it, half a car's width either side on open ground. If that would take it into a
  lot, or the spot is inside its turning circle, it backs round for 1 s first, as in a three-point turn.
- Difficulty scales top speed, line accuracy and item timing, with optional catch-up.
- A guest who disconnects mid-race is **taken over by a bot** (shown as "(bot)").
- **Driving** (`BotDriver`): a bot chases a point on the track 6 m plus 0.45 s of travel ahead, wandering a little
  either side of the centre line (its seed varies the wander, so bots don't share a line). It judges the bend over the
  next 10 m plus 1.2 s of travel and slows to keep its cornering under its skill's sideways acceleration. A rival within
  10 m and about 35° of straight ahead gets rammed. Bots make the same `CarInput` a player's controls do, so their cars
  use the same model and physics. With the pits open (§13), a bot with 50% damage or more pits unless it is on its last
  lap: from 40 m before the entry it slows to the lane's limit and aims 5 m ahead, close enough to follow the mouth
  round rather than cut across its wall, along a line that eases from 2 m inside the road's edge into the middle of the
  lane. In the lane it never runs into a car ahead of it there: it slows to stop 4.5 m behind it, middle to middle,
  braking at 8 m/s² as it plans. It lets the crew stop and mend it, then drives out along the lane. Once it has turned
  in it keeps going through the mouth; one that hasn't by halfway through carries on round.
- **Difficulty** (`BotSkill`): Very easy, for young children, drives at 60% of top speed, corners at up to 7 m/s²,
  wanders 2.5 m and waits 5 s before using an item; Easy 82%, 10 m/s², 2 m, 2.5 s; Normal 92%, 13 m/s², 1.2 m, 1.2 s;
  Hard 100%, 16 m/s², 0.5 m, 0.4 s. On the sample oval that is about 25.0, 18.7, 16.8 and 15.6 s a lap. `BotDifficulty`
  values are saved on hosts and sent between phones, so a new level takes the next value rather than its place in order
  (Very easy is 3) and `LobbySettings.BotDifficulties` gives the lobby's easiest-first order.
- **Items** (`BotItems`): Boost on a straight, Shield straight away, Shockwave with a rival within 7 m, Missile when
  there is a car ahead within 60 m, Oil with a rival behind within 20 m, Bomb with a rival ahead within 25 m, Fake box
  and Nails like Oil, Lightning and Seeker whenever a car still racing is ahead in the standings. Anything held for 10 s
  is used anyway.

## 10. Championship (`Championship`)

- Cups: **Grand Prix** (a race on every track: 11) and **Mixed Cup** (the same 11 races + Battle), or custom.
- Points for 1st to 6th: **10 / 8 / 6 / 4 / 2 / 1**, the same for races and arenas. Arena order is last car standing
  first, then reverse elimination order.
- **Reverse grid** (leader starts last) is on by default as a host toggle.
- **Laps** are the lobby's, 1–9 and 3 by default as for a single race, and every race of the cup runs them; the arenas
  have none. They hold for the whole cup: settings are frozen from an event's start until the lobby reopens, and the
  next event starts straight from the results. A cup that is left and resumed runs the laps the lobby shows then, so the
  save keeps none.
- Tiebreaks: most wins, then best finish in the latest event, then name.
- Between events: a standings screen and a 10 s auto-advance that the host can pause. Built (`CupPanel`): the host's
  lobby cycles **Event: single / Grand Prix / Mixed Cup**, with the laps, a reverse-grid toggle and **Resume** for a
  saved cup (all remembered; the save lives in PlayerPrefs). The results screen shows the cup table beside the results
  with the countdown; the host gets Pause/Resume, Next event and Leave cup (which keeps the save), and Back to lobby
  once the cup is won. Cars start on their grid order's slot.
- The host **auto-saves after every event**; a dead session can be **resumed**, and players reclaim their points by name
  (ignoring case and spaces at the ends). Names are unique within a lobby (`LobbyRoster` numbers a taken name, "Sam 2",
  and bots skip names people have); device ids aren't needed on a LAN of friends.
- **Flow** (`Cups`, `CupRun`, host side): Grand Prix is every track in catalog order; Mixed Cup adds Battle. After each
  event `CupRun` scores the results, sends everyone a `CupStandingsMessage` (the table and when the next event starts)
  and saves. The next event starts 10 s later straight from the results screen, unless the host pauses; the host can
  also skip the wait. The countdown carries the grid order (pole first, protocol 11) from the table, reversed with
  reverse grid, so newcomers start at the front with reverse grid and at the back without.

## 11. Lobby and identity

1. First launch: choose a display name (stored on the device; no accounts).
2. Menu: **Host Game**, **Join Game** (discovered list + join by IP/QR), **Practice**, **Demo**, **Garage**,
   **Settings**. Built (`MainMenu`): name entry on first launch, Host, Join (game cards + join by IP), Practice (a free
   drive) and Demo (bots racing, §7.3), joining from the host's QR code, Garage and Settings.
   - **Settings** gathers sound and music volume, graphics quality, the performance readout, haptics, auto-accelerate,
     tilt steering and steering sensitivity on one page, with an Accessibility page beside it (§5); each choice is
     remembered as soon as it changes. Haptics and auto-accelerate can also be switched while driving.
3. Garage: car body (15 Kenney models) and colour. Colour clashes are auto-adjusted for the later joiner, and the
   palette is colour-blind safe.
   - Built so far: fifteen Car Kit bodies (`CarModels.Bodies`: race, race future, sedan sports, hatchback sports, SUV
     luxury, van, sedan, SUV, taxi, pickup, delivery truck, a kart with its driver, a police car, an ambulance and a
     fire truck), each drawn 2.43 m long so they fill the same physics car, and each with its own handling ratings (§4,
     car stats); no two bodies share a set. New bodies go on the end of the list so remembered and sent body indices
     keep their meaning (protocols 23 and 36). The emergency vehicles keep their look in any colour: the fire truck's
     red bodywork takes the player's colour as other cars' paint does, the ambulance's red cab and stripes do on its
     white box, and the police car's white panels do under its dark body and light bar. Bots take every other body, so a
     full grid of them shows cars from across the garage. The choice (`Garage`, remembered on the phone) goes in the
     join request; the host keeps the player's colour unless someone has it, when they get the next free colour along
     (`LobbyRoster`), and the roster tells every phone each player's body. Practice uses the garage car.
   - The **Garage** page (from the main menu) shows the car turning on a turntable (`GaragePreview`: its own camera, far
     below the menu, rendering to a texture), arrows to step through the bodies, the body's top speed, steering and
     acceleration as bars (with the number beside each, so they don't rest on colour), and a swatch per colour. Choices
     are remembered at once. The arrows step on through the silly vehicles too, in the lobby picker's order
     (`CarChoice.Step`), but only to show them off: stepping onto one leaves the garage car as it was, as a silly
     vehicle is picked in the lobby. The camera stands back for one that sweeps a wider circle than any garage body as
     it turns (`Turntable`), so the tank's gun and the semi's and bus's ends stay in shot.
   - **In the lobby**, a "Your car" panel beside the lobby list has the same arrows, compact stat bars and swatches
     (colours other players have are drawn small and can't be picked). It stands over the middle of the screen, so it is
     kept short for the player's own car to show below it: the host's QR code sits in the lobby list, by the addresses.
     A guest sends `ChangeCarMessage`; the host takes any body, and the colour unless someone else has it, then sends
     the roster, and every phone swaps that car's body where it stands. Not mid-event. The body and colour are
     remembered in the garage too. While the host's Vehicles rule is on (below), the arrows step through the silly
     vehicles too.
4. Host lobby: mode, track/arena (or random), laps, bots and difficulty, and the event's **rules** (`EventRules`,
   remembered on the host's phone): **Damage**, **Pit stops**, **Items** and **Car stats**, each on or off. They go out
   in every countdown (`RaceCountdownMessage.Rules`, a byte where zero means the default rules), so each phone plays the
   event by the same rules: with damage off no car is damaged; with pit stops on (off until the host turns them on;
   races only, protocol 34) the pit lane opens and only its crew mend damage (§4, §13); with items off boxes vanish for
   the event and the host grants no claims; with car stats off every car drives like the balanced 3/3/3 and goes back to
   its body's ratings in the lobby. Battle always has items, so its Items button reads "Items: always", and Monster Jam
   has none, so its lobby leaves the Items button out. Under them, on a row of their own, are the **silly** rules, each
   off until the host turns it on: **Ramps** puts jumps and boost pads on the tracks (§13; races only, protocol 30),
   **Gorillas** puts gorillas beside them that smash hammers down on the road (§13; races only, protocol 31) and
   **Vehicles** swaps each car for a silly vehicle unless its player keeps their own (every mode but Monster Jam, whose
   cars are trucks; protocols 33 and 35). While the next event has pit stops or a silly rule on, the lobby has it out
   too, so everyone can try it before the countdown. During a race the TV's footer shows what's changed and what's silly
   ("Rules: pit stops, no damage, equal cars. Silly: ramps, gorillas"); the phones' HUD leaves it out, so it never
   covers the mini-map. **The host decides**, but guests can vote for the track: a "Vote for a track" button steps
   through the tracks and back to no vote (`VoteTrackMessage`), every lobby shows the count ("Votes: Canyon 2 · Oval 1",
   `TrackVotes`), and the host gets a "Go with it" button when the most-voted track isn't their pick. A tie never
   overrides the host's pick. Votes go in the roster (protocol 17) and are cleared when the lobby reopens after an
   event. In Tag and Reverse Tag the host picks a city rather than a track (§7.0), and guests have no vote on it.
   - **Tabs** (`SessionOverlay`): the lobby panel splits these settings over three tabs, so no one page carries them
     all. On the room leader's phone, **Players** lists who is in, then the join address, the next event in a line
     ("Next: Race, 3 laps, Canyon Hairpins") and the guests' votes with "Go with it". **Event** has single event or cup,
     mode, laps, track (or Tag's city) and bots, and **Rules** the seven rules. A guest's phone has the same tabs:
     **Players** who is in, **Event** the next event and their track vote, and **Rules** the leader's rules, as text
     rather than buttons. The tabs stay at the top of the panel and Start, or a guest's Ready, at its bottom, so
     whichever tab is open, it is in reach and only what's between them scrolls.
   - **Silly vehicles** (`SillyVehicles`): a golf buggy, an army tank, a semi trailer, a toilet and a bus, each painted
     in its player's colour. The host deals a vehicle by player id to each player who joins without having picked one
     (`LobbyRoster.Add`), so the first five get different ones (a sixth matches the first, as there are five). While the
     rule is out, the "Your car" panel's arrows step through the five vehicles and then the garage bodies
     (`CarChoice.Step`), so a player can pick another vehicle or keep their own car; the panel names the pick. It goes
     in `ChangeCarMessage` and the roster (`CarChoice.SillyVehicle`, protocol 35), so every phone draws the same. A
     picked vehicle, or keeping their own car, is remembered on the phone (`Garage.SillyVehicle`) and goes in the join
     request (protocol 44), so it carries into the next session; only a player who has never picked one is dealt one.
     Bots keep the vehicles they were dealt. Each has handling ratings adding up to 9 like a garage body's (buggy: slow,
     sharp steering; tank: quick off the line; semi: fastest, steers worst; toilet: turns well but slow off the line;
     bus: fast but steers heavily) and a weight, the mass of its physics sphere: the buggy 0.6, the toilet 1.2, the semi
     2, the bus 2.5, the tank 3. Weight divides every push a car takes, from a bump or a blast, and the damage, crunch
     and buzz a bump gives, so the tank shoves the buggy aside and barely notices. Each phone applies the weight of the
     cars it simulates (its own, and the host its bots') and sizes every bump by both cars' weights (§2.2), so two tanks
     bounce apart as hard as two garage cars. They are built in code from boxes and cylinders (`CarModel.Build`), each
     face one flat cell of the cars' palette, at their own sizes rather than the garage's common length: the semi is
     over 5 m long, but none is taller than 1.7 m, so the chase camera sees the road over it. The tank, semi and bus
     bump with footprints their own size (§2.2), the tank's round its hull but not its thin gun barrel, and a bigger
     footprint is harder to turn as well as a heavier one. The buggy and the toilet are near enough a garage car's size
     to share its footprint. Walls still meet every car's same 0.6 m physics sphere, so a long vehicle's nose or tail
     can reach into a wall on a tight bend: accepted, as it only looks wrong for a moment.
5. Guests tap **Ready**; the host taps **Start** to begin a synced countdown.
6. After an event: results, then **back to the same lobby** for a one-tap rematch.

## 12. Disconnects

| Situation                  | Behaviour                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| -------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Guest drops mid-race       | A bot takes over the car: the same id, name, colour, race progress and held item, now marked as a bot (`LobbyPlayer.IsBot`). The host's `BotCars` builds a bot for it from the roster and carries on from where the car was last seen, at its speed, with its laps (`CheckpointDetector.Resume`). Other phones just see the car carry on. The bot leaves with the others when the lobby reopens. Leaving in the lobby is still just leaving.                                                                                                                                                                                                                                                                                                                                                                            |
| Guest rejoins              | Lobby only (no joining mid-race); reclaims their championship slot.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| App goes to the background | 10 s grace with the car coasting, then a bot takes over; control returns if the race is still running. Built: the host's `HostSession` takes over any guest it hasn't heard from for 10 s during an event, marking them a bot as for a drop. The first message from them afterwards gives the car back (`PlayerReturned`): the host's `BotCars` sends a `ControlReturnedMessage` (protocol 12) with where the car got to and its checkpoint count, and the guest carries on from there. The guest echoes the message back once its car is there (protocol 28), and until then the host neither relays nor uses that guest's car states: they come from where the car stood when the app went away, which could snap the car back for everyone. A guest still away when the event ends is back in the lobby as a player. |
| Host leaves                | Session ends: "Host left". The host gets a confirmation before leaving. The screen is kept awake during sessions.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                       |
| Wi-Fi drops                | "Reconnecting…" until the NGO timeout (~5–10 s), then back to the menu. Built: a guest that hasn't heard from the host for 2.5 s (long enough to ride out one lost clock ping or reply, which may be all a lone guest on a dedicated server hears between races) shows "Reconnecting…" (`GuestSession.HostQuiet`). After 10 s it gives up (`HostLost`), shows why, and is back at the main menu 4 s later with the reason under the title. The transport's own timeout stays long so a guest can come back from the background (row above), and time in the background doesn't count as silence. The same 4 s return applies whenever a session ends ("The host left").                                                                                                                                                 |

## 13. Tracks, arenas and art

- **Tracks are data**: `TrackDefinition` holds closed-spline control points with width, banking and elevation, plus
  checkpoint count, item box rows and where the pit lane runs. Laps belong to the lobby (`LobbySettings`), for a single
  race or a cup, not the track. The built-in tracks are defined in code (`SampleTracks`) so `dotnet test` can check
  them; the fields stay `JsonUtility`-friendly for track files later.
- **Everything else is generated** from it: road, wall and pit lane meshes (`RoadMeshBuilder`), checkpoint gates, start
  grid (two staggered columns behind the line), item box positions and the bot racing line (`TrackLayout`). Arenas will
  work the same way (platform shape + edge type).
- **Nothing leaves the track.** An invisible **fence** 5 m tall (`RoadMeshBuilder.FenceHeight`) stands upright on top of
  every wall, the road's, the pit lane's and the closed pit mouths', facing the same way, so no jump, bump or blast
  throws a car over a wall, where it would be stuck. It only collides: each is the wall below it raised onto its top and
  stretched upright. The arenas' walls collide as high. Missiles, Seekers and Bombs keep to the road too (§8).
- **No road is below the ground** (`TrackSpline`), which is at height 0 with the grass just under it, so the grass never
  covers any. The road's height between two points never goes past either's, so it is level between two points at the
  same height, even where it climbs either side of them; and a banked road is raised, where it must be, so its low edge
  stays on the ground and its high one is lifted. Between two points banked opposite ways it eases from one's rise to
  the other's rather than drop to the ground and straight back up where the bank turns over.
- Content: **11 tracks**, two of them in space and one on the water, and **2 arenas** (Battle bowl, Monster Jam
  stadium):
  - **Pebble Oval** (`oval`, ~390 m): an easy rounded rectangle.
  - **Canyon Hairpins** (`canyon`, ~590 m): a jump over a crest on the opening straight, two hairpins, a chicane and a
    fast sweeper.
  - **Crossover Eight** (`figure-eight`, ~700 m): crosses the middle on the ground, climbs round the right-hand loop and
    crosses back on a bridge 8 m up.
  - **Seaside Sweepers** (`sweepers`, ~500 m): wide and flat; a long straight into a banked right-hander, a run of
    left-right sweepers, and a wide hairpin home.
  - **Switchback Hill** (`switchbacks`, ~480 m): up a long ramp, round a switchback near the top, along a ridge 9 m up,
    and down through a long, sweeping bend.
  - **Dune Jumps** (`dunes`, ~500 m): wide desert run with a crest to jump on each long straight, joined by two big,
    open bends for drifting.
  - **Carousel Ring** (`carousel`, ~440 m): a long loop banked at 12° to hold flat out, then back through the infield on
    tighter left-right esses.
  - **Ridge Run** (`ridge`, ~565 m): a steady climb to a tight hairpin 9 m up, along the top, and down a run of esses to
    a sweeping finish.
  - **Comet Corkscrew** (`corkscrew`, ~715 m, in space): a turn and a quarter of a climbing helix that passes 14 m over
    its own way in, then off the top along a skybridge that crests 22 m up and dives over a second crest to the start,
    each crest throwing cars into a long, floating jump.
  - **Moonhop Skyway** (`skyway`, ~770 m, in space): a double-decker. A hairpin climbs to a skybridge that runs back
    over the start straight 18–24 m up, its crest throwing cars into a long, floating jump and a second crest a short
    one, then a banked hairpin and a long dive to the ground.
  - **Lighthouse Lagoon** (`lagoon`, ~700 m, on the water): flat on a lake round a lighthouse, with a long sweep round
    the top, a slalom down the far side and a hairpin out into the middle of the lake and back. Every car on it is a
    boat.
  - Each track has its own tune (credits).
  - Both cups race every track, so a new track joins them (a test enforces it).
- **In the scene** (`TrackCatalog`): every track is built at once, each moved to its own patch of ground clear of the
  others and of the arenas, and one grass grid covers them all (§13 Art). The host picks the track in the lobby
  (remembered), and every phone moves to it as soon as it is picked, putting its car on its grid, so the track shows
  behind the lobby and can be tried out (`EventCars.LobbyTrack`; a cup or another mode keeps the track showing). The
  countdown carries its index (protocol 10) and everyone lines up on that track's grid. Each phone's checkpoint
  detector, its bots' drivers and the mini-map switch with it. The item box list holds every track's boxes and the
  Battle bowl's; each event only reaches its own.
- **Ramps and boosts** (`RampsAndBoosts`, the Ramps rule in §11): each track works out where its ramps and boost pads go
  from its own geometry, the same every time. A **ramp** (5 m wide, rising 1 m over 5.5 m, in the middle of the road)
  needs a flat, straight run-up and 24 m of straight-ish road to land on, clear of the grid, the item box rows and any
  other road, with at most two a track 100 m apart; a ballistic check at 26 and 38 m/s lands every jump on the road it
  left, and a car that takes it at an angle bounces back off the walls' fences rather than out. A **boost pad** (5 × 4
  m, blue with cyan chevrons) is lined up 6 m before each ramp and more go in the middle of the other flat runs, at
  least 50 m apart and up to four a track. A car on a pad gets a tier 2 drift boost, topped up while it stays on, with
  the boost's haptic pulse and whoosh as it runs on; a wrecked or spun-out car gets nothing. Each phone boosts its own
  car and the host its bots, as for every other boost. The shape and pads are generated in `Core`
  (`RampsAndBoostsMeshBuilder`); the ramps collide like the road. Four of the eight Earth tracks have room for a ramp;
  the rest get pads only, as every space track does: a car floats so far there that its crests throw it into jumps
  already, and a ramp's would come down past any landing.
- **Gorillas** (`Gorillas`, the Gorillas rule in §11): two to four a track, one for about every 150 m, spread round the
  lap on alternate sides where they can be. Each stands on the grass (on an asteroid in space) 2.2 m beyond a wall,
  where the road's edge is at ground level and no other stretch of road is within 5 m, clear of the start, the item box
  rows, the pads and each ramp's run-up and landing. It swings a hammer down onto the middle of its half of the road,
  over and over, every 4 s: it lifts the hammer (1.4 s), holds it up while the patch it will hit glows red (1.2 s), then
  slams it down (0.3 s) and leaves it there until the next swing. Neighbours start their swings 1.5 s apart. A car whose
  middle is within 2.8 m of the patch's centre when the hammer lands is **squashed**: it stops dead, flattens, and has
  no control for 1.5 s (`CarModel.Squash`), with a heavy crunch and a thump on the phone; a car in the air more than 2.5
  m above the road passes under nothing, and the far half of the road is always clear. The swings run on the **host's
  clock** (`NetworkSession.HostNowMs`, each guest's clock offset from the session's clock sync), so every phone sees
  them in step. As with every hit on a car, each phone squashes its own car and the host its bots, and the car state
  carries it to everyone else (`CarStateFlags.Squashed`; the flags grew to 16 bits for it, protocol 31). The gorillas
  are drawn from primitives (`GorillasView`) and collide with nothing. A ramp's run-up and landing are measured straight
  on from it, as a car flies, whichever way the road bends.
- **Pit lane** (`PitLane`, `PitStop`, the Pit stops rule in §11): every track has one, 6 m wide, on the right of the
  start straight, from 26–30 m before the line to 40–44 m after it (`TrackDefinition.PitEntry` and `PitExit`; at least
  70 m long). It leaves the road through a 30 m mouth in the road's wall, opening out on a smooth curve whose wall is
  never more than about 17° off the road's line, so a player can turn in and out without steering hard; it runs behind
  the wall (here the pit wall) past a 10 m yellow service box halfway along and comes back through another mouth. Its
  floor is level across, from the road's edge out, and never below the grass; it is built with the road, with its own
  outer wall and the back of the pit wall. While the pits are closed, and on every track but the current one, the mouths
  are walled off by the stretches of the road's wall they leave out. A car is in the lane once its middle is 0.6 m past
  the road's edge between the mouths, and there it is held to 12 m/s (43 km/h, shown on the HUD), braking as hard as its
  brakes would if it comes in faster. No item hit lands on a car in the lane: its phone, or the host for a bot, shrugs
  off the host's hit without spending a Shield, so a Missile, Seeker or hazard that reaches it is used up for nothing,
  and a bump does it no damage, so cars queuing for the box can't undo the crew's work. A damaged car is stopped once it
  is halfway along the box, or as soon as it stops anywhere in the box on its own, as one queued behind another does, so
  two cars can be mended at once, one behind the other: one stopped from the lane's limit halfway along still has room
  behind it in the box. Stopped, its driver loses control until it is let go, and the crew mend it over 1 s plus 3 s for
  a wreck's worth of damage, steadily as they go, with "Pit stop n" counting down on its phone. It isn't stopped again
  until it has left the lane. If the pits close with a car in the lane, or in a mouth past the road's edge (the host
  turns pit stops off in the lobby), it is put at rest on the road beside it, facing along the lap, so the mouths' walls
  don't shut it in; it keeps its damage. Each phone runs its own car's stop and the host its bots', as for every hit
  (§2). The start line's gate reaches across the lane, so a car in it still laps; scenery and gorillas keep clear of it,
  and the gantry spans it too. Bots pit as §9 says.
- **Space** (`TrackSetting`, `SpaceRules`): a space track is set out among the stars. They sit together past x = 2,500
  m, so far from the grass (over 600 m) that no camera on one sees it, and anything out there is in space, so the sky,
  the light and how cars fly are decided by where they are alone. There is no ground under the road, only the scenery
  floating round it, and the fences keep every car on the road as everywhere else. A car on the road drives as it does
  on Earth, but in the air it feels only 40% of the pull (`CarController` lifts it), so it floats off every crest: one
  at the sharpest change of slope the track checks allow throws a car at top speed (26 m/s) about 30 m through the air
  for 1.1 s rather than half a second, and a boosting one (38 m/s) about 70 m for 1.9 s.
- **Water** (`WaterRules`, `Boat`): a water track lies flat on a lake that reaches the horizon. They sit together past x
  = −2,500 m, the other way from space and as far from the grass, and anything out there is on the water. Every car
  there is a boat (`EventCars.StyleAt`, as a car in Monster Jam is a truck), so each phone swaps a car's body as it
  reaches the water or leaves it: its body, a garage car's or a silly vehicle's, loses its wheels (a silly vehicle's are
  a part of their own for this) and rides in a speedboat hull painted in its player's colour. The hull's sides rise 15%
  above where the wheels' tops were, so no empty wheel arch shows, and between them the car sits in an open cockpit
  whose white deck is at a third of its height, so even a race car, no taller than its wheels, shows from above. A
  foredeck reaches a quarter of its length ahead, and an outboard motor hangs on the transom. A boat keeps half a car's
  grip and carries only half its momentum round with it as it turns (`CarModel.Step`'s grip share), so it swings its
  tail out through a bend, up to about 8°, rather than carving it, and bots lap half a second slower. Its body rides the
  ripples, rising and falling 5 cm, rocking 2° and lifting its bow up to 4° at top speed (not with reduced motion on),
  and it leaves a white foaming wake rather than skid marks whenever it goes faster than 4 m/s, fully from 16 m/s. The
  water is glossy (`SimpleMaterials.Water`, smoothness 0.85) and rippled by a normal map of crossing wavelets
  (`SurfaceTextures.WaterRipples`), so the sun lays a path of glints across it and the sky sheens off it towards the
  horizon. A second layer of the ripples, four times finer, drifts across the first at about 25 cm/s, so the glints
  shimmer, and the lake's swells drift at about 5 cm/s, carrying the coarser ripples with them (`WaterRules.Drift`);
  both stay still with reduced motion on. The course is the lake's water with a line of orange floats on a rope near
  each edge, its walls are orange and white floating booms, wet at the foot, and one lake grid reaches the horizon round
  it as the grass does round the Earth tracks (`TrackCatalog.Lake`), with the track's own patch only a collider. Rocks
  take the trees' place (asteroids sunk so a little under half shows, 0.15–0.6× scale), a lighthouse in red and white
  bands stands on its islet in the course's most open water (`LakeModels`), and the gorillas stand on rocks out of the
  lake. The sky and light are Earth's.
- **Track checks** (`TrackCatalogTests`, `PitLaneTests`): every track keeps its roads 4 m apart (or 6 m above each
  other), has no slope over 20% or bend under an 11 m radius and bots lap it at every difficulty without leaving the
  road (with a boat's grip on the water), and its fences stay 1 m below any road over them. A car thrown off any crest
  at 26 or 38 m/s, in space or on Earth, is never higher above the road than its fences reach before it lands. Every pit
  lane is level, 10 m clear of the rest of the road and out of reach of anyone on the road. Bots at every difficulty pit
  in it, are mended and rejoin without touching a wall, and so does a player coming in flat out who steers a fifth of a
  second late and never past half lock; bots that don't want to pit drive past it. Two bots pitting one behind the other
  never touch in the lane and are mended at the same time.
- **Crossovers:** `FindNearestDistance` measures in 3D, so a car under the bridge matches its own road, and checkpoint
  gates only reach 2 m below and 5 m above the road, so a car on the bridge doesn't cross the gate below it.
- **Art:** CC0 low-poly packs (Kenney Car Kit, Racing Kit) out in the open on a clear afternoon: a real sky and sun,
  haze, shadows, textured asphalt, grass and barriers, and skid marks where cars slide.
  - **Sky and light** (`Daylight`): Unity's procedural sky with the sun in it; a warm sun 40° up that casts shadows as
    far as the quality level allows (§14); ambient light from the sky above, the horizon and the grass below; and
    exponential haze the colour of the horizon, a third of the way to opaque at 80 m and nine tenths at 460 m, so the
    far grass fades out rather than ending at its edge. The settings are global, so the menus have them too, but they
    draw nothing far enough off to show the haze. In Tag, the city's look tints them and sets the sun's height (§7.0). A
    build keeps only the haze's fog variants (`ProjectConfigurator`): automatic stripping keeps the fog the build's
    scenes use, and its one scene is empty. Out at the space tracks (whenever the camera is past `SpaceRules.StartX`)
    the sky is `SpaceSky`'s instead, on Unity's panoramic skybox: black space scattered with about 7,000 stars, evenly
    over the sky, a band of magenta and teal nebula slanting round the horizon and a banded planet 13° across, lit on
    the sun's side, its rings crossing in front of it and its shadow across them. The sun's disc is drawn where its
    light comes from. The panorama is 2048×1024, drawn in code once a launch when a track screen with a camera opens
    (about 0.5 s on a desktop), with no mipmaps, which would draw a seam where it wraps. The sun is the same, a little
    whiter; the ambient light a dim violet-blue; and there is no haze. `ProjectConfigurator` keeps both skies' shaders
    in builds.
  - **Surfaces** (`SurfaceTextures`, `Surfaces`), drawn in code so no image files ship: asphalt as wide as the road,
    repeating every road width, with fine grain over broader blotches, dustier margins and a worn white line about 0.35
    m in from each edge; grass with lush, paler and dry patches, repeating every 12 m; and walls of 2 m concrete blocks
    painted red and white, weathered, with road grime at the foot. They are mipmapped and filtered at grazing angles (4×
    anisotropic), and drawn once a launch: the tracks' the first time a track screen opens (about 0.15 s on a desktop),
    the arenas' the first time a session starts (about 0.1 s more). `RoadMeshBuilder` stretches the road's and walls'
    texture coordinates by under half a tile a lap, so a lap holds a whole number of tiles and they meet at the start
    line without a seam. The walls cast shadows from both sides, since their meshes face the road only; the road and
    grass cast none. The pit lane is asphalt and barrier too, mapped the same way, with its service box painted flat
    yellow. In space the asphalt is a bluer grey with a glowing cyan line, and the blocks are violet and ice. The arenas
    are textured too: the Battle bowl concrete in 5 m slabs and the Monster Jam stadium dirt, each floor's texture
    repeating every 5 m and centred; their walls are padded panels, orange in the bowl and blue in the stadium, scuffed
    with tyre rubber at bumper height, a panel to each wall segment. Neighbouring segments overlap, so each panel spans
    only the part of its segment's face that shows, its dark seams where the faces meet. Ramps, scenery and items keep
    flat colours, lit by the same sky, but for what items throw about (**Item effects**, below).
  - **The ground** (`TrackCatalog.WorldGround`, `GroundMeshBuilder`): one grass grid under the whole scene, reaching as
    far past every Earth track's ground and every arena's as the cameras see (600 m), with none under space's, so
    wherever the camera is the grass runs into the haze rather than ending where a track's or arena's own ground does.
    Each track's own patch is only a collider, at the grass's height, and arenas draw their own floors on top. Phones
    work the haze out at each vertex, so the grid's cells are at most 30 m across: across a bigger triangle the grass by
    the camera would take on the haze of its far corners. It is 82 by 87 cells, under 15,000 triangles.
  - **Skid marks** (`SkidMarks`, `CarSkids`): a car above 4 m/s that drifts, or slips sideways faster than 1.5 m/s as in
    a spin or after a knock, leaves a strip behind each rear wheel on whatever ground is under it, darker the harder it
    slides. Each strip starts softly, lasts 10 s and fades over the last 4. The multiply particle shader draws them,
    darkening what is under them and fading into the haze, with a streaked tread texture drawn in code. Each car's marks
    are one mesh of up to 320 quads, 0.5 m long, the oldest giving way to the newest. Every phone draws every car's:
    another phone's from the heading, velocity and drift flag it already sends, with a raycast under each wheel for the
    ground.
  - **Smoke** (`CarSmoke`, `SurfaceTextures.SmokePuff`): Unity's particle system draws a damaged car's smoke as soft
    puffs facing the camera, a lumpy billow drawn in code (64×64, grey, thinning to nothing before its edge), each
    turned at random and slowly spinning. They rise from the bonnet and are left in the world, so a moving car trails a
    plume: each puff keeps a quarter of the car's speed, which the air takes away, rises at about 0.8 m/s, wanders on
    eddies, drifts on a light breeze, swells from a quarter of its size and appears quickly then thins and pales away.
    Light smoke is a pale wisp, 8 puffs a second and 0.4 a metre driven, growing to about 1.6 m over 2 s; heavy smoke is
    dark and thick, 14 a second and 0.7 a metre, growing to about 2.4 m over 2.6 s. A car has at most 100 puffs, sorted
    far to near. The built-in pipeline's alpha-blended particle shader draws them, unlit and fading into the haze, and
    no puff is drawn bigger than about a third of the screen, so the chase camera flying through its own car's plume
    costs a phone little.
  - **Item effects** (`ItemEffectViews`, `ItemParticles`): every phone draws what items throw about with a few shared
    particle systems, each burst emitted where it happens and left in the world, so it costs no new objects. An
    **explosion**, where a Missile or Seeker ends, a Bomb goes off or a Fake box catches a car, is a flash, a billow of
    flames that burns from white through orange to dark red as it rises, sparks that streak out and arc down, clods of
    dirt and then dark smoke that climbs, swells and drifts away over 2.5–4 s; its fireball reaches about 2 m for a
    Missile, 3 m for a Seeker, 4 m for a Bomb and 1.6 m for a Fake box. It leaves a **scorch**
    (`SurfaceTextures.Scorch`) on the ground under it, tilted with it, streaked outwards from the middle, which lasts 12
    s and fades over the last 4: one more particle, laid flat, so all of them draw at once; while 24 lie about, a blast
    leaves none. A **Shockwave** throws a ring of dust out across the ground that slows to a stop at its 9 m reach. A
    **Missile** or **Seeker** (`ProjectileView`) is a red or blue finned rocket with a white nose, pointing along its
    flight and rolling slowly, with a flickering flame at its tail and a pale trail of exhaust left behind it, a puff
    every 0.7 m. A **Bomb** is a black iron ball with a steel cap that rolls as it goes, its fuse burning down over the
    2.5 s it takes to go off and spitting sparks. **Lightning** (`LightningStrikes`) brings a bolt down from 40 m above
    each car it strikes, jagged at every scale by midpoint displacement and forked (`LightningBolt`): a bright core in a
    wide blue halo that flares with each of three strokes down the same path over half a second, its fork only with the
    first, its foot staying on the car as it drives on; it flashes blue-white, throws sparks and scorches the ground. An
    **Oil slick** (`HazardModels`) is a near-black puddle spread in lobes to a ragged edge (`SurfaceTextures.OilSlick`),
    stretched and turned by its effect id, with the sky's glint and streaks of muted rainbow where its film thins
    towards the edge (`SurfaceTextures.OilSheen`) added over it; a car that finds it splashes up black drops. **Nails**
    are 24 steel nails, shank and head, lying on their points and the rims of their heads with a few propped on the
    others, one mesh for them all, from one of four scatters chosen by effect id; a car that finds them bursts a tyre in
    a puff of pale smoke and shreds of rubber. Both lie on the ground under where they were dropped. A **Shield**
    (`ShieldBubble`) is a cyan bubble over the car, 4.2 m across and 1.7 m high, sitting on the ground round it: clear
    where it faces the camera and glowing where it curves away, as a soap bubble does, so the car shows through and its
    outline stands out, brightest where it meets the ground and with faint bands rippling up it. Each vertex is lit by
    how it faces the camera every frame; it swells into place in 0.2 s and bursts outwards and fades in 0.25 s. A car
    that boosts, with a Boost, a drift or a boost pad, shoots a jet of flame out of its exhaust (`CarExhaust`), blue
    where it leaves the pipe and orange at its tip, as nitrous burns, popping a ball of flame as it lights; like a
    rocket's flame, it moves with the car. Fire, sparks, flames, flashes, bolts and the Shield are a soft glow
    (`SurfaceTextures.Glow`) or the smoke's billow drawn with the built-in pipeline's additive particle shader, so they
    light up what is behind them.
  - **Cars** are Kenney's race car (`CarModels`), read from its OBJ in `Resources/Models` by the game itself
    (`ObjModel`, mirroring x for Unity, with one vertex to a corner however many triangles share it) rather than a model
    importer, so nothing depends on import settings or the pipeline's default shader. The kit's cars share one palette
    texture; each player's copy has the bodywork's strip of it recoloured to their colour, keeping its shading
    (`PaintRecolour`), and glossier than the rest: the cars use URP's physically based Lit shader, reading how smooth
    each part is from the texture's alpha, so the paint catches the sun and the tyres and trim barely do. Everything
    else but the skid marks and smoke uses its Simple Lit shader, with no highlight. A car is one mesh and one material,
    shared by every car of that colour. If the files can't be loaded the primitive placeholder is built instead.
  - **Track scenery** (`TrackScenery`, from the Racing Kit): a gantry over the start line and the pit lane, a metre past
    each wall; red and green banner towers beside it; up to three grandstands along the start straight, facing the road;
    and trees (two sizes, 6–9× scale, random turns) tried every 14 m on each side, 6–20 m beyond the wall. Nothing goes
    within 3 m of any road edge or the pit lane (so not on an oval's infield edge or a figure-eight's crossing), near a
    raised or sunken stretch or on another piece, and the placement is the same every time. Pieces are coloured by their
    OBJ materials and baked into one mesh per colour (`SceneryMesh`), so a track's scenery is a handful of draw calls,
    with no colliders: it is all behind the walls. In space it floats: the gantry and towers as on Earth, but no
    grandstands or trees. Asteroids take the trees' place (two shapes, 0.25–1.1× scale, random turns), tried every 14 m
    on each side, their lowest points from 22 m below the road to 16 m above it and further out the bigger they are; and
    a spacecraft every 90 m or so, 12–37 m beyond a wall and 6–20 m up, flies the way the road runs. Low quality keeps
    half the asteroids, as it does the trees. They are modelled in code (`SpaceModels`), flat-shaded like the kits: an
    icosahedron split into 80 faces with its corners pushed in at random for each asteroid, and a dart, a hauler and a
    shuttle built from tapered blocks.
- **Audio:** CC0 sound effects (recordings from OpenGameArt, mostly rubberduck's and Kenney's, mono 44.1 kHz in
  `Resources/Audio`; see `docs/credits.md`), a crunch scaled by impact (light, medium or heavy, on the same range as the
  bump's haptic pulse), per-item sounds where each is used (a rocket for a Missile or Seeker, a splat for Oil,
  scattering metal for Nails, a thud for a Fake box, a thunderclap for Lightning), a bang where a Missile ends, a Bomb
  goes off or a Fake box catches a car, a blast of metal when a car is wrecked, a chime on picking up an item, a whoosh
  on each boost, and separate music and sound-effects volume (Off, Low, Medium, High; music starts at Medium).
  - **Clips are made for a phone's speaker,** which plays little below about 300 Hz. Unity peak-normalises each clip on
    import (`normalize` in its `.meta`), so how loud a clip sounds is how loud its mids are next to its peak: the
    bass-heavy ones have their sub-bass rolled off, so the mids take the headroom it took, and the Shockwave's low thump
    is layered with a whoosh a phone can play.
  - **Music** (`MusicChoice`): CC0 tunes from OpenGameArt in `Resources/Music`, streamed. The menus and a session's
    lobby play the menu tune; each track has its own tune while racing or practising on it, Battle and Monster Jam share
    one and Tag's city has its own. A change of tune fades out and in over 0.6 s, and the music carries on across
    screens.
  - **Engines** are a recording of a real engine's steady idle, firing at about 120 Hz (`engine.wav`): a 0.8 s loop
    whose start is crossfaded with what followed its end, so it wraps without a click. It stays a WAV so Unity encodes
    it from those exact samples, as a Vorbis file's length rests on how the decoder trims its last page. Every car has
    one, its pitch and loudness rising with speed (`SoundRules`) and a touch higher while boosting; other cars' fade
    with distance, and each car's note is slightly different so several don't drone in unison.
  - **Menu ticks** are made in code (`UiTone`), so there are no clips to ship: every button plays one as it is pressed,
    at the sound-effects volume. Ordinary buttons tick high, Back and leaving a screen or cup tick lower, and the main
    action on a page (a yellow button) plays two rising notes. Each is a sine note or two, under 0.2 s, faded to silence
    so it never clicks.
  - **Tag's siren** is made in code too (`SirenTone`): a one-second loop of 960 Hz then 770 Hz, each with odd harmonics
    for a horn's edge and a whole number of cycles in its half, so it clicks neither where the notes change nor where it
    wraps.

## 14. Devices and performance

- **Minimum Android 8.0 (API 26)**; target API is Unity's automatic choice (the highest installed SDK). ARM64, IL2CPP.
- **Installs to internal storage only** (`internalOnly`, not Unity's default `preferExternal`), to match what install
  sessions ask for. With `preferExternal`, installing the APK from the Files app logged the manifest attribute as
  dropped and the install was abandoned ("Cancelling"), while `adb install` worked.
- **Baseline device: Pixel 2 XL** (Snapdragon 835 / Adreno 540, 1440×2880). Low/Medium presets aim for **60 fps** and
  never drop below 30, rendering at **0.65–0.75 of native resolution**.
- **Universal Render Pipeline** (`RenderPipelineSetup`): its pipeline and renderer assets are made from code on every
  build, under the uncommitted `Assets/Rendering`, like the rest of the project settings. Builds keep only the shaders
  and variants their assets use, and every material is made in code (`SimpleMaterials`), so a template of each shader's,
  with the keywords the game turns on, goes into that folder's `Resources` for builds to keep. Only the sun lights the
  scene, and HDR is off. The sky's shader is always included in builds. The skid marks, scorches and oil keep the
  built-in pipeline's multiply particle shader, the smoke its alpha-blended one and the items' fire, bolts and oil's
  sheen its additive one, which URP draws as unlit passes; its own particle shader blends the same ways, but only once
  its blend is set up by hand.
- Vulkan by default, GLES3 as the fallback. **Not built yet:** steering Adreno 5xx to GLES3 with a Vulkan device filter
  list, so for now the Pixel 2 XL runs Vulkan.
- Frame rate capped at 60. Quality preset is picked automatically on first launch, with a manual override. Built
  (`QualityPresets`, `GraphicsQuality`): the level is the lower of what the GPU and the memory allow. Adreno 5xx, Mali
  before G72 or under 4.5 GB is **Low** (0.65 of native resolution, no MSAA, no shadows). Adreno 600–639, Mali G72–G76
  or under 7 GB is **Medium** (0.75, 2× MSAA, hard shadows to 50 m). Anything newer is **High** (full resolution, 4×
  MSAA, soft shadows to 80 m). The resolution is URP's render scale, so the UI stays at the screen's own. An
  unrecognised GPU goes by memory. The main menu's Graphics button cycles auto / Low / Medium / High (remembered).
- **Only the current track is drawn.** Every track is built at once, and the 600 m view would otherwise draw all of
  them; the others' road, walls and scenery are hidden (colliders kept) until racing moves there. The grass under them
  all stays.
- **Low quality keeps half the trees** (`QualitySettingsValues.TreeShare`): every other tree that higher levels place,
  in the same spots. Takes effect the next time a track screen is built.
- Worst-case benchmark: **Pixel 2 XL hosting 6 cars with items**, plus a 20-minute session for thermal throttling.
- Network: 30 Hz × 49 bytes × 6 cars is about 8.8 KB/s per phone, before transport overhead.
- **Performance readout** (`PerfStats`, `PerfOverlay`): small text at the top centre of every screen with the frame rate
  and slowest frame over the last 2 s, how many frames missed 30 fps, draw calls, memory in use and this phone's session
  traffic (up and down, per second). On by default in development builds, and switched in Settings ("Perf stats"). Draw
  calls and memory only report in development builds; release builds show the frame and traffic figures.

## 15. CI, builds and distribution

- **`Lint` and `Test` workflows** (no secrets): a `.meta` file check, linters (`dotnet format` against `.editorconfig`
  for C#, `ruff`, `mdformat`, `shellcheck`, `actionlint`) and `dotnet test` on every push and PR. Unity-only C# (`Game`,
  `Editor`, Unity tests) can't be compiled outside Unity, so it gets only the whitespace check; the analyser and naming
  rules cover `Core` and its tests.
- **`Build` workflow** (GameCI): Unity tests and a **development APK artifact** on every PR that changes `Unity/`,
  `server/` or the workflow; any other PR skips its jobs. Needs `UNITY_LICENSE`, `UNITY_EMAIL` and `UNITY_PASSWORD`, and
  fails without them rather than skipping, since its jobs are required checks and a skipped job would pass one.
- **`Release` workflow:** pushing a `v*` tag (or running it by hand with a version, which tags `master`) builds a
  **release-signed APK** and publishes it to **GitHub Releases** (Obtainium-friendly). Needs the Android keystore
  secrets too. Releases are immutable, so the assets go up to a draft that the workflow publishes last.
- **Linux server** (§2.3, [`server.md`](server.md)): the `Build` workflow builds the Linux player alongside the APK and
  starts it with `-server` for a few seconds to check it hosts; a release adds a tarball to the release and pushes a
  Docker image to GHCR (`server/Dockerfile`, run with host networking so discovery reaches the LAN). It's the plain
  Linux player run with `-batchmode -nographics -server`, not Unity's Dedicated Server subtarget, whose editor module
  the CI images may lack.
- Setup: [`ci-setup.md`](ci-setup.md).

## 16. Milestones

| Milestone                                     | Scope                                                                                                                                                                                                                                                                                                                 |
| --------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **PR 1: Foundations**                         | This design doc; Unity project skeleton; `Core` (discovery, messages, race rules, bump physics, prediction, spline tracks and meshes, championship) with tests; CI; discovery test screen.                                                                                                                            |
| **M1: Core loop**                             | Sphere car controller, touch and gamepad input, chase camera, generated oval track, NGO host/join wired to discovery, lobby UI, countdown, race, results, rematch.                                                                                                                                                    |
| **M2: Items**                                 | Item boxes, the first six items, host-side hit resolution, catch-up rolls.                                                                                                                                                                                                                                            |
| **M3: Arenas and bots**                       | Sumo and Battle arenas, overhead camera, bots (racing line, ramming, items), bot takeover on disconnect, practice mode.                                                                                                                                                                                               |
| **M4: Championship**                          | Cups, points, reverse grid, standings screens, auto-save and resume.                                                                                                                                                                                                                                                  |
| **M5: Robustness**                            | Background grace with bot takeover and return, "Reconnecting…" on Wi-Fi drops, join by QR code, automatic quality presets.                                                                                                                                                                                            |
| **M6: Race feel**                             | Edge-of-screen indicators, incoming-missile warning, rear-view glance, audio (engines, crunches, items, music).                                                                                                                                                                                                       |
| **M7: Art and settings**                      | Kenney Car Kit cars and Racing Kit track dressing in place of the primitive placeholders; a settings screen gathering sound and music volume, graphics, haptics, auto-accelerate and tilt steering.                                                                                                                   |
| **M8: Garage and tracks**                     | A garage of six Car Kit bodies and the colour-blind-safe colours, sent to every phone; two more tracks (Seaside Sweepers, Switchback Hill).                                                                                                                                                                           |
| **M9: Performance, accessibility and voting** | A performance readout for testing on phones, lighter scenery on Low, picking a car in the lobby; an accessibility pass (text size, bigger targets, left-handed controls, reduced motion); guests vote for the track.                                                                                                  |
| **M10: UI and tidy-up**                       | Every screen and the driving HUD on UI Toolkit instead of IMGUI (proper layout, touch feedback and text scaling); early-milestone names tidied (the driving screen is `TrackScreen`).                                                                                                                                 |
| **M11: First-run polish**                     | Menu sounds, fades between screens, and a "how to drive" overlay the first time on the track.                                                                                                                                                                                                                         |
| **M12: More items**                           | Lightning (strikes everyone ahead), Fake box (a decoy hazard) and Seeker (hunts the leader), with catch-up odds, bot use and visuals.                                                                                                                                                                                 |
| **M13: Car stats**                            | Each body trades top speed, steering and acceleration (ratings adding up to the same total), shown as bars in the garage and lobby.                                                                                                                                                                                   |
| **M14: Damage**                               | Bumps, hard wall hits and item hits damage a car, costing speed; at 100% it is wrecked for 2 s, and it mends when left alone. Smoke shows damage to everyone.                                                                                                                                                         |
| **M15: Host controls**                        | The host turns damage, items and car stats on or off for each event, carried in the countdown.                                                                                                                                                                                                                        |
| **M16: Linux host**                           | A dedicated host on a Linux server (release tarball and Docker image) with no player of its own; the first guest in runs the room from their phone. The room leader, lobby settings and commands (protocol 22), the game's server mode with host controls on the leader's phone, and the CI build, tarball and image. |
| **M17: More tracks and cars**                 | Six more Car Kit bodies (sedan, SUV, taxi, pickup, delivery truck and a kart), each with its own handling (protocol 23); three more tracks, Dune Jumps, Carousel Ring and Ridge Run, each with its own tune and in both cups (protocol 24).                                                                           |
| **M18: Monster Jam**                          | A fourth event type: monster trucks in a stunt stadium with ramps, scoring air time and crushes. Rules, scoring, messages (protocol 25), the truck model and bots; the stadium, truck handling and looks, stunt reporting, HUD and lobby.                                                                             |
| **M19: TV viewer**                            | Cast the room to a Chromecast from a Linux server: a 2D broadcast view drawn on the server and streamed with ffmpeg to the Default Media Receiver, a Cast to TV button for the room leader, and optional TV music.                                                                                                    |
| **M20: Silly settings**                       | Ramps and boost pads on the tracks (protocol 30), gorillas that smash hammers down on the road (protocol 31) and silly vehicles for cars (protocol 33), each silly setting a toggle of its own in the host's rules.                                                                                                   |
| **M21: Realistic look**                       | Asphalt, grass and painted barrier textures drawn in code in place of flat colours, under a procedural sky with haze and sun shadows by quality level. Then the arenas' clay, concrete and dirt floors and padded walls, grass out to the haze, skid marks, the move to the Universal Render Pipeline and soft smoke. |
| **M22: Pit stops**                            | A pit lane on every track, opened by a Pit stops rule: damage then mends only in the pits, where the crew stop the car and mend it, and bots pit when badly damaged (protocol 34).                                                                                                                                    |
| **M23: Steering**                             | A gauge under the steering thumb and a steering sensitivity setting for the thumb's drag and the tilt.                                                                                                                                                                                                                |
| **M24: Demo**                                 | A Demo button on the main menu: bots race offline with nobody driving, one race after another on each track in turn, with the camera cutting from car to car.                                                                                                                                                         |
| **M25: Realistic items**                      | Explosions with fire, smoke, sparks and scorches, finned rockets with flames and trails, a Bomb with a lit fuse, a Shockwave throwing up dust, forked Lightning, an oil puddle with a sheen, real nails, a Shield bubble, boost flames, blasts that fade with range and throw cars up, and oil that makes cars slip.  |
| **M26: Tag**                                  | A new event type: Tag round a city of blocks. The rules and referee (protocol 42), the city and its street meshes, street-routing bots, the city in the scene with a mini-map, the mode in the game (lobby, touches, speed edge, beacon and siren, HUD), the TV view and a city tune.                                 |
| **M27: More cities**                          | Two more cities for Tag, Old Town and Uptown, each with its own layout and share of towers, chosen in the lobby and carried in the countdown (protocol 43).                                                                                                                                                           |
| **M28: Reverse Tag**                          | A fifth event type: Tag the other way round, where the chasers take It by bumping it and the most time as It wins. The rules, a handicap for It, held chasers at the start, role-swapped bots and the lobby, HUD and pop-ups (protocol 44).                                                                           |
| Later                                         | A custom Cast receiver drawing the viewer on the TV.                                                                                                                                                                                                                                                                  |

Not planned: internet play, accounts, analytics, host migration, publishing to Google Play (releases go to GitHub
Releases and phones update through Obtainium).
