# Credits

## Models

From version 3.1 of Kenney's [Car Kit](https://kenney.nl/assets/car-kit) (also on
[OpenGameArt](https://opengameart.org/sites/default/files/kenney_car-kit_3.1.zip)), released under
[CC0 1.0](http://creativecommons.org/publicdomain/zero/1.0/), unchanged except for the `.bytes` extension, so Unity
treats them as plain data.

| File in `Unity/Assets/CarRacer/Resources/Models`                                                                                                                                                                                                                                                                 | Source                                             |
| ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------- |
| `race.obj.bytes`                                                                                                                                                                                                                                                                                                 | Car Kit: `Models/OBJ format/race.obj`              |
| `race-future.obj.bytes`, `sedan-sports.obj.bytes`, `hatchback-sports.obj.bytes`, `suv-luxury.obj.bytes`, `van.obj.bytes`, `sedan.obj.bytes`, `suv.obj.bytes`, `taxi.obj.bytes`, `truck.obj.bytes`, `delivery.obj.bytes`, `kart-oopi.obj.bytes`, `police.obj.bytes`, `ambulance.obj.bytes`, `firetruck.obj.bytes` | Car Kit: the same names under `Models/OBJ format`  |
| `colormap.png.bytes`                                                                                                                                                                                                                                                                                             | Car Kit: `Models/OBJ format/Textures/colormap.png` |

And from Kenney's [Racing Kit](https://kenney.nl/assets/racing-kit), also CC0, unchanged except for the extension:
`overhead`, `grandStand`, `treeLarge`, `treeSmall`, `bannerTowerRed` and `bannerTowerGreen` (each `.obj.bytes` with its
`.mtl.bytes`, from `Models/OBJ format`).

And from version 2.1 of Kenney's [City Kit (Commercial)](https://kenney.nl/assets/city-kit-commercial) (also on
[OpenGameArt](https://opengameart.org/sites/default/files/kenney_city-kit-commercial_2.1.zip)), also CC0, unchanged
except for the extension, in `Models/City`: `building-a` to `building-i`, `building-k` and `building-skyscraper-a` to
`building-skyscraper-e` (each `.obj.bytes`, from `Models/OBJ format`), and `colormap.png.bytes` (from
`Models/OBJ format/Textures/colormap.png`).

## Sound effects

All released under [CC0 1.0](http://creativecommons.org/publicdomain/zero/1.0/), from these packs on OpenGameArt:

- **Kenney:** [Sci-Fi Sounds](https://opengameart.org/content/sci-fi-sounds) and
  [Interface Sounds](https://opengameart.org/content/interface-sounds).
- **rubberduck:** [100 CC0 SFX](https://opengameart.org/content/100-cc0-sfx),
  [100 CC0 SFX #2](https://opengameart.org/content/100-cc0-sfx-2),
  [75 CC0 breaking / falling / hit sfx](https://opengameart.org/content/75-cc0-breaking-falling-hit-sfx),
  [40 CC0 water / splash / slime SFX](https://opengameart.org/content/40-cc0-water-splash-slime-sfx),
  [50 CC0 Sci-Fi SFX](https://opengameart.org/content/50-cc0-sci-fi-sfx) and
  [25 CC0 bang / firework SFX](https://opengameart.org/content/25-cc0-bang-firework-sfx).
- **qubodup:** [Crash Collision](https://opengameart.org/content/crash-collision).
- **artisticdude:** [Swishes Sound Pack](https://opengameart.org/content/swishes-sound-pack).
- **faxcorp:** [Electricity Game Sound Pack](https://opengameart.org/content/electricity-game-sound-pack).
- **spring-spring:** [Mechanical Explosion](https://opengameart.org/content/mechanical-explosion).
- **fun-gi-development:** [Drag Racing SFX](https://opengameart.org/content/drag-racing-sfx).

Each was converted to mono 44.1 kHz Ogg Vorbis (the engine loop to 16-bit WAV), trimmed to start at its first sound,
faded out where it was cut short and peak-normalised. Where a clip has two sources they were mixed, starting together
unless the table says otherwise. A high-pass, where listed, rolls off the bass a phone's speaker can't play
([design doc](design.md#13-tracks-arenas-and-art), Audio).

| File in `Unity/Assets/CarRacer/Resources/Audio` | Source                                                                                              | Edits                                                                           |
| ----------------------------------------------- | --------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------- |
| `crunch_light.ogg`                              | rubberduck, 75 breaking / falling / hit: `bfh1_metal_hit_04`                                        |                                                                                 |
| `crunch_medium.ogg`                             | rubberduck, 100 SFX: `slam_03`                                                                      |                                                                                 |
| `crunch_heavy.ogg`                              | rubberduck, 100 SFX: `metal_08`, with qubodup's Crash Collision at 60%                              | High-pass 120 Hz                                                                |
| `boost.ogg`                                     | rubberduck, 100 SFX #2: `sfx100v2_air_02`, with Kenney, Sci-Fi: `thrusterFire_000` at 80%           | Thruster: first 1 s                                                             |
| `item_box.ogg`                                  | Kenney, Interface: `confirmation_001`                                                               |                                                                                 |
| `missile.ogg`                                   | rubberduck, Sci-Fi: `rocket_01`                                                                     | From 0.25 s; high-pass 120 Hz                                                   |
| `bomb_throw.ogg`                                | artisticdude, Swishes: `swish-9`                                                                    |                                                                                 |
| `shockwave.ogg`                                 | Kenney, Sci-Fi: `lowFrequency_explosion_000`, with rubberduck, 100 SFX #2: `sfx100v2_air_01` at 70% | Both first 1.2 s; high-pass 60 Hz                                               |
| `shield.ogg`                                    | Kenney, Sci-Fi: `forceField_000`                                                                    |                                                                                 |
| `oil.ogg`                                       | rubberduck, water / splash / slime: `slime_16`                                                      |                                                                                 |
| `nails.ogg`                                     | rubberduck, 75 breaking / falling / hit: `bfh1_metal_falling_02`                                    |                                                                                 |
| `fake_box.ogg`                                  | rubberduck, 100 SFX #2: `sfx100v2_wood_hit_02`                                                      |                                                                                 |
| `lightning.ogg`                                 | faxcorp, Electricity: `hit`, with rubberduck, 100 SFX #2: `sfx100v2_thunder_01` at 60%, 50 ms later | Crack: first 1.2 s; thunder: 2 s from 0.7 s; high-pass 120 Hz                   |
| `explosion.ogg`                                 | rubberduck, bang / firework: `bang_09`                                                              |                                                                                 |
| `wreck.ogg`                                     | spring-spring, Mechanical Explosion                                                                 |                                                                                 |
| `engine.wav`                                    | fun-gi-development, Drag Racing: the steady idle from 57.2 s                                        | A 0.804 s loop, its start crossfaded with what follows its end; high-pass 50 Hz |

## Music

All [CC0 1.0](http://creativecommons.org/publicdomain/zero/1.0/) from OpenGameArt. Each was re-encoded to 32 kHz stereo
Ogg Vorbis.

| File in `Unity/Assets/CarRacer/Resources/Music` | Plays             | Track and author                                                                                                            |
| ----------------------------------------------- | ----------------- | --------------------------------------------------------------------------------------------------------------------------- |
| `menu.ogg`                                      | Menus and lobbies | [Dizzy Racing](https://opengameart.org/content/10-free-chiptune-tracks-a-bag-of-chips) by Zane Little Music                 |
| `oval.ogg`                                      | The oval          | [Pixel Sprinter](https://opengameart.org/content/pixel-sprinter) (loop version) by Zane Little Music                        |
| `canyon.ogg`                                    | The canyon        | [Fever Stadium](https://opengameart.org/content/fever-stadium) (165 bpm) by mintodog                                        |
| `figure_eight.ogg`                              | The figure-eight  | [Winning the Race](https://opengameart.org/content/winning-the-race) by Section 31                                          |
| `arena.ogg`                                     | The arenas        | [Midnight Cruiser](https://opengameart.org/content/midnight-cruiser) by Zane Little Music                                   |
| `city.ogg`                                      | Tag's city        | [Mom's Workout CD](https://opengameart.org/content/10-free-chiptune-tracks-a-bag-of-chips) by Zane Little Music             |
| `sweepers.ogg`                                  | Seaside Sweepers  | [The World Is Ours](https://opengameart.org/content/10-free-chiptune-tracks-a-bag-of-chips) by Zane Little Music            |
| `switchbacks.ogg`                               | Switchback Hill   | [100 Victories](https://opengameart.org/content/10-free-chiptune-tracks-a-bag-of-chips) by Zane Little Music                |
| `dunes.ogg`                                     | Dune Jumps        | [It Takes a Hero](https://opengameart.org/content/10-free-chiptune-tracks-a-bag-of-chips) by Zane Little Music              |
| `carousel.ogg`                                  | Carousel Ring     | [Space Cadet Training Montage](https://opengameart.org/content/10-free-chiptune-tracks-a-bag-of-chips) by Zane Little Music |
| `ridge.ogg`                                     | Ridge Run         | [Face the Facts](https://opengameart.org/content/10-free-chiptune-tracks-a-bag-of-chips) by Zane Little Music               |
| `corkscrew.ogg`                                 | Comet Corkscrew   | [Interstellar Fleet 1](https://opengameart.org/content/interstellar-fleet-1) (loop) by Zane Little Music                    |
| `skyway.ogg`                                    | Moonhop Skyway    | [Interstellar Fleet 1](https://opengameart.org/content/interstellar-fleet-1) (full version) by Zane Little Music            |
| `lagoon.ogg`                                    | Lighthouse Lagoon | [Post-Adventure Tea Party](https://opengameart.org/content/10-free-chiptune-tracks-a-bag-of-chips) by Zane Little Music     |
